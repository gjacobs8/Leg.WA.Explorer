using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WALeg.Review;

namespace WALeg.Desktop;
public partial class MainWindow
{
    private readonly Journal journal;
    private readonly ActivityFeed feed;
    private string Period= "";
    private string Space=>lists!.ProfileId+"/"+Period;
    private string Topic=>Space+"/"+(EverySet.IsChecked==true?"*":lists!.ActiveSet);
    private Dictionary<string,Movement> moves=[];
    private Dictionary<string,Hearing[]> agenda=[];
    private Dictionary<string,Proposal[]> proposals=[];
    private Dictionary<string,Assignment> tasks=[];
    private Dictionary<string,Observation> seen=[];
    private Dictionary<string,Suppression> muted=[];
    private MonitorPrefs prefs=new();
    private string Filter="";
    private string ScopeKey="";
    private void LoadLocal(){
        if(lists==null)return;
        Period=(string)Biennium.SelectedItem;
        moves=journal.Read<Movement>(Period+"/moves");
        agenda=journal.Read<Hearing[]>(Period+"/agenda");
        proposals=journal.Read<Proposal[]>(Period+"/proposals");
        tasks=journal.Read<Assignment>(Space+"/work");
        seen=journal.Read<Observation>(Topic+"/seen");
        muted=journal.Read<Suppression>(Space+"/mute");
        prefs=journal.Read<MonitorPrefs>(Space+"/settings").GetValueOrDefault("prefs")??new();
        Inbox.Text=string.Join("\n",journal.Read<string>(Space+"/alerts").OrderByDescending(x=>x.Key).Take(250).Select(x=>x.Value));
    }
    private async Task PullActivity(CancellationToken ct){
        LoadLocal();
        async Task Pull<T>(string key,Func<string,CancellationToken,Task<Dictionary<string,T>>> read){
            Show(new("progress","Updating "+key+"…"));
            try{
                var data=await Task.Run(()=>read(Period,ct),ct);
                if(key=="moves" && data.Count==0)throw new InvalidDataException("No status records returned.");
                journal.Write(Period+"/"+key,data,true);
                journal.Put(Period+"/sync",key,Settings.PacificNow.ToString("g"));
            }catch(Exception e) when(!ct.IsCancellationRequested){
                Show(new("warning",key+" not refreshed. "+e.Message));journal.Put(Period+"/sync",key,"stale");
            }
        }
        await Pull("moves",feed.Activity);await Pull("agenda",feed.Agenda);await Pull("proposals",feed.Proposals);
    }
    private async void RefreshFeed(object sender,RoutedEventArgs e)=>await Work(async ct=>{await PullActivity(ct);await SearchSelected(ct);});
    private string MuteKey(string n)=>lists!.ActiveSet+"/"+n;
    private void SetSuppression(string num,Suppression? value){
        if(value==null)muted.Remove(MuteKey(num));else muted[MuteKey(num)]=value;
        journal.Write(Space+"/mute",muted,true);
    }
    private async Task Suppress(Result r,bool substantive,string note)=>await Work(async ct=>{
        var set=lists!.Find(lists.ActiveSet);var n=Settings.BillNumber(r.Document.BillId);
        var digest=substantive?Civic.Fingerprint(Civic.Mark(await texts.ReadHtmlAsync(r.Document,ct))):null;
        var clean=set with{IgnoreList=set.IgnoreList.Except([n]).ToArray(),WatchList=set.WatchList.Except([n]).ToArray()};
        if(SaveLists(lists.WithSet(set.Name,clean,new Dictionary<string,string>{{n,note}}),false)){
            SetSuppression(n,new(ScoreStore.Key(r.Document),digest));await SearchSelected(ct);
        }
    });
    private bool Blocked(BillRow r)=>r.Hidden || settings!.Blacklist.Contains(r.Number);
    private async void Restore(object sender,RoutedEventArgs e){
        if(active!=null||Results.SelectedItem is not BillRow row)return;
        var set=lists!.Find(lists.ActiveSet);SetSuppression(row.Number,null);
        if(SaveLists(lists.WithSet(set.Name,set with{IgnoreList=set.IgnoreList.Except([row.Number]).ToArray()}),false))await Work(SearchSelected);
    }
    private void ClearFilters(object sender,RoutedEventArgs e){
        Expr.Clear();BySponsor.Clear();ByCommittee.Clear();Bill.Clear();Part.SelectedIndex=0;
        Browse.IsChecked=WatchOnly.IsChecked=IncludeIgnored.IsChecked=EverySet.IsChecked=false;SetFilter("");
    }
    private async Task Populate(Search query,Settings profile,CancellationToken ct){
        var previousSelection=Choice?.SelectionKey;
        var previousFilter=Filter;
        LoadLocal();Filter="";SetFilter("");rows.Clear();Cards.Children.Clear();resultSet=lists!.ActiveSet;
        bool all=EverySet.IsChecked==true;
        var sets=all?lists.ListSets:[lists.Find(resultSet)];
        if(all)resultSet="All sets • scoring with "+resultSet;
        var terms=sets.SelectMany(s=>s.SearchTerms).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var scope=Part.SelectedIndex;string expression=Expr.Text.Trim(),sponsor=BySponsor.Text.Trim(),committee=ByCommittee.Text.Trim();
        bool advanced=scope!=0||expression!="";
        var test=new ExpressionFilter(expression);
        var watch=sets.SelectMany(s=>s.WatchList).Distinct().ToArray();
        var search=profile with{Whitelist=advanced?[]:terms,WatchList=watch,Blacklist=all?[]:profile.Blacklist};
        var matchers=sets.ToDictionary(x=>x.Name,x=>new TermMatcher(x.SearchTerms));
        // Capture WPF control values on the dispatcher before scheduling SQLite work.
        var scoringProfile=profile with{Prompt=Prompt.Text};
        var period=query.Biennium;
        var originalInclude=query.IncludeIgnored;
        var stored=await Task.Run(()=>scoring.Scores.Load(period,scoringProfile),ct);
        ScopeKey=Topic;
        var now=Settings.PacificNow;
        var output=new List<BillRow>();var notes=new List<Update>();
        var prior=journal.Read<Observation>(Topic+"/recent");
        var current=new Dictionary<string,Observation>();var alerts=new List<string>();
        var ignored=journal.Read<string>(Space+"/ignoredVersions");
        var ignoreNumbers=sets.SelectMany(s=>s.IgnoreList).ToHashSet();
        if(ignoreNumbers.Count>0 && query.Mode=="archive" && !query.WatchOnly){query=query with{IncludeIgnored=true};search=search with{WatchList=watch.Union(ignoreNumbers).ToArray()};}
        var previousScores=journal.Read<int>(Topic+"/lastScore");
        var directory=journal.Read<Person>(Period+"/people");
        var cosponsors=journal.Read<Person[]>(Period+"/sponsors");
        await Task.Run(async ()=>{
            await foreach(var u in reviewer.RunAsync(query,search,ct)){
                if(u.Result is not {} r){notes.Add(u);continue;}
                var d=r.Document;var n=Settings.BillNumber(d.BillId);var key=ScoreStore.Key(d);
                var move=moves.GetValueOrDefault(n)??new();
                var events=r.Hearings.Count>0?r.Hearings:agenda.GetValueOrDefault(n)??[];
                if(sponsor!="" && !(move.Sponsor+" "+directory.GetValueOrDefault(move.SponsorId)?.Name+" "+string.Join(" ",(cosponsors.GetValueOrDefault(n)??[]).Select(x=>x.Name))).Contains(sponsor,StringComparison.OrdinalIgnoreCase))continue;
                if(committee!="" && !(move.Status+" "+move.History+" "+string.Join(" ",events.Select(h=>h.Committee))).Contains(committee,StringComparison.OrdinalIgnoreCase))continue;
                string? marked=null;
                if(advanced || sets.Any(x=>muted.TryGetValue(x.Name+"/"+n,out var m)&&m.Fingerprint!=null&&m.Revision!=key)){
                    try{marked=Civic.Mark(await texts.ReadHtmlAsync(d,ct));}
                    catch(Exception ex) when(!ct.IsCancellationRequested){notes.Add(new("warning",d.BillId+" "+ex.Message));if(advanced)continue;}
                }
                var hits=r.Hits;
                if(advanced){
                    string body=scope==0?await texts.ReadAsync(d,ct):Civic.ChangesOnly(marked!,scope==1?"ADDED":"DELETED");
                    if(body.Length==0||!test.Matches(body))continue;
                    hits=matchers.Values.SelectMany(m=>m.Find(body)).DistinctBy(x=>x.Term).ToList();
                    if(expression!="")hits.Insert(0,new("Advanced match",body[..Math.Min(260,body.Length)]));
                }
                var found=hits.Select(x=>x.Term).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var eligible=sets.Where(x=>!query.WatchOnly||x.WatchList.Contains(n)).Where(x=>query.Browse||expression!=""||x.SearchTerms.Length==0||x.WatchList.Contains(n)||x.SearchTerms.Any(found.Contains)).ToArray();
                if(ignoreNumbers.Contains(n)&&!originalInclude){
                    if(ignored.TryGetValue(n,out var oldIgnored)&&oldIgnored!=key)alerts.Add("Ignored revision • "+d.BillId+" changed");
                    ignored[n]=key;
                }
                if(eligible.Length==0)continue;
                bool Muted(ListSet x)=>x.IgnoreList.Contains(n)||muted.TryGetValue(x.Name+"/"+n,out var m)&&(m.Revision==key||m.Fingerprint!=null&&marked!=null&&m.Fingerprint==Civic.Fingerprint(marked));
                var visible=eligible.Where(x=>!Muted(x)).ToArray();
                if(visible.Length==0 && !originalInclude){
                    if(ignored.TryGetValue(n,out var prev)&&prev!=key)alerts.Add("Ignored revision • "+d.BillId+" changed");
                    ignored[n]=key;continue;
                }
                var item=new BillRow(r with{Hearings=events,Hits=hits}){Move=move,TaskInfo=tasks.GetValueOrDefault(n)??new(),
                    Matches=string.Join(", ",(originalInclude?eligible:visible).Select(x=>x.Name)),Hidden=visible.Length==0,Watched=watch.Contains(n)};
                item.Display(stored.GetValueOrDefault(key));
                var obs=new Observation(key,move.Status+move.Date+move.History,JsonSerializer.Serialize(events),JsonSerializer.Serialize(proposals.GetValueOrDefault(n)??[]),item.Score);
                current[n]=obs;
                string Delta(Observation? last){
                    if(last==null)return "New";
                    var parts=new List<string>();
                    if(last.Version!=key)parts.Add("Revision");
                    if(last.Amendments!=obs.Amendments)parts.Add("Amendment");
                    if(last.Agenda!=obs.Agenda)parts.Add(events.Count==0?"Agenda removed":"Agenda");
                    if(last.Status!=obs.Status)parts.Add("Status");
                    return string.Join(", ",parts);
                }
                item.Change=Delta(seen.GetValueOrDefault(n));item.Snapshot=obs;
                item.Stale=item.Score==null && previousScores.ContainsKey(n);
                if(item.Stale)item.Change+=" • Rescore";
                var change=Delta(prior.GetValueOrDefault(n));
                if(change.Contains("Revision") && d.Revision!=null && prior.TryGetValue(n,out var before)){
                    try{
                        var old=JsonSerializer.Deserialize<string[]>(before.Version)!;
                        if(old[5]!=null){
                            var oldDoc=d with{Revision=old[5],Url=old[3],Name=old[2],Modified=old[4],BillId=old[1]};
                            string details=BillMarkup.Summary(Civic.Mark(await texts.ReadHtmlAsync(oldDoc,ct)),marked??Civic.Mark(await texts.ReadHtmlAsync(d,ct)));
                            change+=" • "+details;item.Highlights=details;
                        }
                    }catch(Exception ex)when(!ct.IsCancellationRequested){notes.Add(new("warning",d.BillId+" change comparison unavailable. "+ex.Message));}
                }
                if(change!="" && (prior.Count>0 || seen.Count>0))alerts.Add(change+" • "+d.BillId+" "+move.Status+" "+item.Next);
                output.Add(item);
            }
        },ct);
        foreach(var u in notes)Show(u);
        foreach(var item in output)rows.Add(item);
        journal.Write(Space+"/ignoredVersions",ignored);
        if(query.Mode=="archive")journal.Write(Topic+"/recent",current);
        if(query.Mode=="archive")Notify(alerts);
        Dashboard();
        Status.Text=$"{rows.Count} results • {notes.Count(x=>x.Kind=="warning")} retrieval issues • {resultSet}";
        RestoreSelection(previousSelection,previousFilter);
    }
    private void RestoreSelection(string? key,string filter){
        if(filter!="" && filters.ContainsKey(filter))SetFilter(filter);
        var selected=BillRow.Restore(Results.Items.OfType<BillRow>(),key);
        Results.SelectedItem=selected;
        if(selected!=null)Results.ScrollIntoView(selected);
    }
    private void RefreshView(){
        var key=Choice?.SelectionKey;
        Results.Items.Refresh();
        Dashboard();
        RestoreSelection(key,Filter);
    }
    private Dictionary<string,Func<BillRow,bool>> filters=[];
    private void SetFilter(string key){
        Filter=key;
        Results.Items.Filter=filters.TryGetValue(key,out var f)?obj=>obj is BillRow r&&f(r):null;
        Status.Text=$"{Results.Items.Count} displayed • {key}";
    }
    private void Dashboard(){
        var now=Settings.PacificNow;var yesterday=now.Date.AddDays(-1).ToString("yyyy-MM-dd");
        filters=new(){
            ["All"]=r=>true,["Due today"]=r=>r.Hearings.Any(h=>h.Deadline(now)?.Date==now.Date)||DateTime.TryParse(r.TaskInfo.Due,out var date)&&date.Date<=now.Date&&r.TaskInfo.Stage!="Complete",
            ["Hearings 48h"]=r=>r.Hearings.Any(h=>h.Kind=="Public"&&h.Start>=now&&h.Start<=now.AddHours(48)),
            ["Written open"]=r=>r.Hearings.Any(h=>h.Kind=="Public"&&h.Start<=now&&h.Deadline(now)!=null),
            ["Watched"]=r=>r.Watched,["Watch changes"]=r=>r.Watched&&r.Change!="",["New"]=r=>r.Change=="New",
            ["Introduced 7d"]=r=>DateTime.TryParse(r.Move.Introduced,out var when)&&when.Date<=now.Date&&when.Date>=now.Date.AddDays(-6),
            ["Changed"]=r=>r.Change!=""&&r.Change!="New",["Unreviewed"]=r=>r.TaskInfo.Stage!="Complete"||r.TaskInfo.Version!=ScoreStore.Key(r.Document),
            ["Executive"]=r=>r.Hearings.Any(h=>h.Kind=="Executive"&&h.Start>=now),
            ["Passed yesterday"]=r=>r.Move.Date==yesterday&&r.Move.History.Contains("passed",StringComparison.OrdinalIgnoreCase),
            ["Signed"]=r=>r.Move.History.Contains("Governor signed",StringComparison.OrdinalIgnoreCase)||r.Move.Status.Contains("C ",StringComparison.Ordinal)&&r.Move.Status.Contains("L "),
            ["Rescore"]=r=>r.Stale&&r.Score==null,["Amendments"]=r=>proposals.ContainsKey(r.Number)
        };
        Cards.Children.Clear();
        foreach(var pair in filters){
            var button=new Button{Content=pair.Key+"  "+rows.Count(pair.Value),Padding=new Thickness(9,6,9,6)};
            button.Click+=(_,_)=>SetFilter(pair.Key);Cards.Children.Add(button);
        }
        var sync=journal.Read<string>(Period+"/sync");
        var session=DateTime.TryParse(prefs.SessionStart,out var start)&&start<=now?$"Day {(now.Date-start.Date).Days+1} • ":"";
        decimal spent=journal.Read<decimal>(Space+"/spend").Values.Sum();
        Health.Text=$"{session}{Period} • Last successful sync {sync.GetValueOrDefault("success","never")} • Latest {sync.GetValueOrDefault("last","—")} • Status {sync.GetValueOrDefault("moves","—")} • Agenda {sync.GetValueOrDefault("agenda","—")} • Amendments {sync.GetValueOrDefault("proposals","—")} • Desktop API estimate ${spent:F4} • {prefs.Frequency} alerts   {prefs.Cutoffs}";
    }
    private void Acknowledge(object sender,RoutedEventArgs e){
        if(active!=null||ScopeKey!=Topic)return;
        var updates=Results.Items.OfType<BillRow>().ToDictionary(r=>r.Number,r=>r.Snapshot);
        journal.Write(Topic+"/seen",updates);
        foreach(var r in Results.Items.OfType<BillRow>())r.Change="";
        RefreshView();
    }
}
