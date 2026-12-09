using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WALeg.Review;

namespace WALeg.Desktop;

public partial class MainWindow
{
    private BillRow? Choice=>Results.SelectedItem as BillRow;
    private static ComboBox Pick(string[] options,string value)=>new(){ItemsSource=options,SelectedItem=options.Contains(value)?value:options[0]};
    private static TextBox Field(string value,bool multi=false)=>new(){Text=value,TextWrapping=TextWrapping.Wrap,AcceptsReturn=multi,Height=multi?65:30,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    private static CheckBox Option(string label,bool value=true)=>new(){Content=label,IsChecked=value};
    private void ShowAction(){
        if(Meetings==null)return;
        Timeline.Clear();ActionDetails.Clear();Meetings.ItemsSource=null;Proposed.ItemsSource=null;
        if(Choice is not {} r)return;
        var a=r.TaskInfo;
        Meetings.ItemsSource=r.Hearings;Meetings.SelectedIndex=0;
        Proposed.ItemsSource=proposals.GetValueOrDefault(r.Number)??[];Proposed.SelectedIndex=0;
        Timeline.Text=$"{r.Move.Date}   {r.Move.Status}    {r.Move.History}\nPrimary sponsor {r.Move.Sponsor}   •   Introduced {r.Move.Introduced}\n"+
            string.Join("\n",(proposals.GetValueOrDefault(r.Number)??[]).Select(p=>p.Name+" "+p.Action))+
            "\nCheck committee documents for proposed substitutes and amendments that may not appear in the feed.";
        ActionDetails.Text=$"{r.Document.BillId}  •  {r.Matches}  •  {r.Change}  {r.Highlights}\n{r.Move.History}\n{a.Position} • {a.Priority} • {a.Stage} • {a.Reviewer}\nNext action  {a.Next}  {a.Due} • Testimony submitted {(a.Submitted?"Yes":"No")}\nPublic  {a.Public}\nPrivate  {a.Private}\n"+
            string.Join("\n",r.Hearings.Select(h=>h.Summary))+"\nConfirm timing, version and sign-in options with the committee. Executive sessions are not public testimony sessions.";
    }
    private void DisplaySections(){
        if(Findings==null)return;Findings.Children.Clear();
        if(report==null)return;
        var d=report.Document;var a=report.Assessment;
        Findings.Children.Add(new TextBlock{Text=$"{d.BillId} • Attention {a.Score} • {a.Direction} • Confidence {a.Confidence}",Margin=new Thickness(8)});
        foreach(var pair in a.Sections??[])Findings.Children.Add(new Expander{Header=pair.Key,IsExpanded=pair.Key=="Summary",
            Content=new TextBox{Text=pair.Value,IsReadOnly=true,TextWrapping=TextWrapping.Wrap},Margin=new Thickness(5)});
        foreach(var quote in a.Evidence){
            var b=new Button{Content=new TextBlock{Text="Find in bill  •  "+quote,TextWrapping=TextWrapping.Wrap}};
            b.Click+=async(_,_)=>{
                try{
                    string text=await texts.ReadAsync(d,default);
                    var box=new TextBox{Text=text,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                    int index=text.IndexOf(quote,StringComparison.OrdinalIgnoreCase);
                    var win=new Window{Owner=this,Title=d.BillId+(index<0?" • Exact quote not found. Verify source.":" • Evidence"),Width=840,Height=600,Content=box};
                    win.Show();box.UpdateLayout();if(index>=0){box.Focus();box.Select(index,quote.Length);box.ScrollToLine(box.GetLineIndexFromCharacterIndex(index));}
                }catch(Exception ex){Status.Text=ex.Message;}
            };Findings.Children.Add(b);
        }
    }
    private async void EditTask(object sender,RoutedEventArgs e){
        if(active!=null||Choice is not {} r)return;
        var a=r.TaskInfo;var pos=Pick(["Support","Oppose","Neutral","Undecided"],a.Position);
        var priority=Pick(["Critical","High","Normal","Low"],a.Priority);var reviewer=Field(a.Reviewer);
        var stage=Pick(["Unreviewed","Reviewing","Complete"],a.Stage);var next=Field(a.Next);
        var due=new DatePicker{SelectedDate=DateTime.TryParse(a.Due,out var date)?date:null};
        var submitted=Option("Testimony submitted",a.Submitted);var priv=Field(a.Private,true);var pub=Field(a.Public,true);
        if(!ReviewDialogs.Ask(this,r.Document.BillId+" • Review",("Position",pos),("Priority",priority),("Assigned reviewer",reviewer),("Review status",stage),("Next action",next),("Due date",due),("",submitted),("Private • stays on this computer",priv),("Public • included in shared reports",pub)))return;
        await SaveTask(r,new((string)pos.SelectedItem,(string)priority.SelectedItem,reviewer.Text,(string)stage.SelectedItem,next.Text,due.SelectedDate?.ToString("yyyy-MM-dd")??"",submitted.IsChecked==true,priv.Text,pub.Text,(string)stage.SelectedItem=="Complete"?ScoreStore.Key(r.Document):a.Version));
    }
    private async void MarkReviewed(object sender,RoutedEventArgs e){
        if(Choice is {} r)await SaveTask(r,r.TaskInfo with{Stage="Complete",Version=ScoreStore.Key(r.Document)});
    }
    private Task SaveTask(BillRow r,Assignment a)=>Work(ct=>{
        journal.Put(Space+"/work",r.Number,a);
        journal.Put(Space+"/history",r.Number+"/"+DateTime.UtcNow.Ticks,a);
        if(a.Stage=="Complete")journal.Put(ScopeKey+"/seen",r.Number,r.Snapshot);
        tasks[r.Number]=a;r.TaskInfo=a;if(a.Stage=="Complete")r.Change="";
        Results.Items.Refresh();ShowAction();Dashboard();return Task.CompletedTask;
    });
    private void Go(string url){try{Open(url);}catch(Exception ex){Status.Text=ex.Message;}}
    private void OpenCutoffs(object s,RoutedEventArgs e)=>Go("https://leg.wa.gov/bills-meetings-and-session/session/session-documents/cutoff-calendars/");
    private void ActionLink(object sender,RoutedEventArgs e){
        if(Choice is not {} r)return;
        var h=Meetings.SelectedItem as Hearing;
        var tag=(string)((Button)sender).Tag;
        if(tag is "position" or "written" or "testify"){
            if(h==null||h.Kind!="Public"){Status.Text="Select a public hearing first.";return;}
            if(Settings.PacificNow>=h.Start.AddHours(tag=="written"?24:-1)){Status.Text="The normal sign-in window has closed. Verify with committee staff.";return;}
            Status.Text=$"Select {h.Committee}, {h.Start:g} and {h.AgendaBillId}, then choose {tag}.";
        }
        Go(tag switch{"bill"=>Civic.BillUrl(r.Document),"tv"=>"https://tvw.org/?s="+Uri.EscapeDataString(h?.Committee??r.Document.BillId),
            "members"=>"https://leg.wa.gov/legislators/","agenda"=>"https://app.leg.wa.gov/committeeschedules/Home",_=>"https://app.leg.wa.gov/CSI/"+(h!.Committee.StartsWith("Senate")?"Senate":h.Committee.StartsWith("House")?"House":"Joint")});
    }
    private void Calendar(object s,RoutedEventArgs e){
        if(Choice is not {} r||Meetings.SelectedItem is not Hearing h){Status.Text="Choose a scheduled meeting.";return;}
        var picker=new SaveFileDialog{FileName=r.Document.BillId+".ics",Filter="Calendar|*.ics"};
        try{if(picker.ShowDialog(this)==true)File.WriteAllText(picker.FileName,Civic.Calendar(h,r.Document.BillId,Civic.BillUrl(r.Document)));}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private void ViewProposal(object s,RoutedEventArgs e){
        try{if(Proposed.SelectedItem is Proposal p)Go(BillText.OfficialUri(p.Url).AbsoluteUri);else Status.Text="No amendment selected. Check committee documents.";}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private async void Compare(object s,RoutedEventArgs e){if(Choice is {} r)await ViewChanges(r);}
    private async void History(object s,RoutedEventArgs e)=>await Work(async ct=>{
        if(Choice is not {} r)return;
        var log=new StringBuilder();
        try{foreach(var line in await feed.History(r.Document,ct))log.AppendLine(line);}catch(Exception ex)when(!ct.IsCancellationRequested){log.AppendLine(ex.Message);}
        try{var sponsors=await feed.Sponsors(r.Document,ct);journal.Put(Period+"/sponsors",r.Number,sponsors);
            foreach(var x in sponsors)log.AppendLine($"{x.Role} • {x.Name}  {x.Contact}");}catch(Exception ex)when(!ct.IsCancellationRequested){log.AppendLine(ex.Message);}
        try{var votes=await feed.Votes(Period,r.Number,ct);journal.Put(Period+"/votes",r.Number,votes);
            foreach(var v in votes.GroupBy(v=>(v.Date,v.Chamber,v.Motion,v.Bill))){
                log.AppendLine($"{v.Key.Date} {v.Key.Chamber} {v.Key.Bill} • {v.Key.Motion}");
                foreach(var g in v.GroupBy(v=>v.Choice))log.AppendLine(g.Key+"  "+string.Join(", ",g.Select(x=>x.Name)));
            }}catch(Exception ex)when(!ct.IsCancellationRequested){log.AppendLine(ex.Message);}
        foreach(var x in journal.Read<Assignment>(Space+"/history").Where(x=>x.Key.StartsWith(r.Number+"/")).OrderBy(x=>x.Key))
            log.AppendLine($"{new DateTime(long.Parse(x.Key.Split('/')[1]),DateTimeKind.Utc).ToLocalTime():g} • {x.Value.Reviewer} • {x.Value.Stage} • {x.Value.Position}");
        if(Choice==r)Timeline.Text=log.ToString();
    });
    private bool[]? ExportOptions(){
        var options=new[]{"Public review notes","Position","AI score and analysis","Hearing dates and deadlines","Sponsor and status","Recent changes","Participation links","Include original shared bill notes (check for sensitive text)"}.Select((x,i)=>Option(x,i!=7)).ToArray();
        return ReviewDialogs.Ask(this,"Public report",options.Select(x=>("",(Control)x)).ToArray())?options.Select(x=>x.IsChecked==true).ToArray():null;
    }
    private Result PublicResult(BillRow r,bool[] opts){
        var parts=new List<string>();
        if(opts[0])parts.Add(r.TaskInfo.Public);
        if(opts[1])parts.Add(r.TaskInfo.Position);
        if(opts[2] && r.Review?.Assessment is {} a)parts.Add($"AI • {a.Score}/100 {a.Direction} • {a.Confidence}\n{a.Rationale}\n"+string.Join("\n",(a.Sections??[]).Select(x=>x.Key+" — "+x.Value))+"\n"+string.Join("\n",a.Evidence));
        if(opts[3])parts.AddRange(r.Hearings.Select(h=>h.Summary));
        if(opts[4])parts.Add(r.Move.Sponsor+" "+r.Move.Status+" "+r.Move.History);
        if(opts[5])parts.Add(r.Change+" "+r.Highlights);
        if(opts[7])parts.Add(r.Note);
        return new Result(r.Document,r.Title,r.Hits,[],string.Join("\n",parts.Where(x=>!string.IsNullOrWhiteSpace(x)))){Participation=opts[6]};
    }
    private sealed record Packet(string Biennium,Dictionary<string,Assignment> Reviews);
    private async void Exchange(object s,RoutedEventArgs e){
        if(active!=null||lists==null)return;
        var pick=Pick(["Export team reviews","Import team reviews","Export active search set","Import search set"],"Export team reviews");
        if(!ReviewDialogs.Ask(this,"Team exchange",("Team files include assignments and public notes only. Imports replace matching shared fields.",pick)))return;
        await Work(async ct=>{
            bool set=pick.SelectedIndex>=2;
            if(pick.SelectedIndex%2==0){
                var file=new SaveFileDialog{Filter="JSON|*.json",FileName=set?"Search-set.json":Period+"-reviews.json"};
                if(file.ShowDialog(this)!=true)return;
                string json=set?JsonSerializer.Serialize(lists.Find(lists.ActiveSet) with{WatchList=[],IgnoreList=[]},Settings.Json):
                    JsonSerializer.Serialize(new Packet(Period,tasks.ToDictionary(x=>x.Key,x=>x.Value with{Private=""})),Settings.Json);
                await File.WriteAllTextAsync(file.FileName,json,ct);return;
            }
            var src=new OpenFileDialog{Filter="JSON|*.json"};if(src.ShowDialog(this)!=true)return;
            var input=await File.ReadAllTextAsync(src.FileName,ct);
            if(set){
                var x=JsonSerializer.Deserialize<ListSet>(input,Settings.Json)!.Normalize();
                var name=Field(x.Name);
                if(ReviewDialogs.Ask(this,"Import search set",("Unique name",name)))SaveLists(lists.WithSet(null,x with{Name=name.Text,WatchList=[],IgnoreList=[]}),true);
            }else{
                var data=JsonSerializer.Deserialize<Packet>(input,Settings.Json)!;
                if(data.Biennium!=Period)throw new ArgumentException("Select "+data.Biennium+" first.");
                var edits=data.Reviews.ToDictionary(x=>Settings.BillNumber(x.Key),x=>x.Value with{Private=tasks.GetValueOrDefault(x.Key)?.Private??""});
                if(MessageBox.Show(this,$"Merge {edits.Count} reviews into {Period}? {edits.Keys.Count(tasks.ContainsKey)} existing reviews will be updated.","Import",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                journal.Write(Space+"/work",edits);
            }
            await SearchSelected(ct);
        });
    }
}
