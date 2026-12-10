using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WALeg.Review;
using Forms=System.Windows.Forms;

namespace WALeg.Desktop;
public partial class MainWindow
{
    private Forms.NotifyIcon? tray;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMinutes(30)};
    private readonly string[] categories=["New","Revision","Agenda","Status","Amendment","Ignored revision","High score"];
    private void InitializeMonitor(){
        if(lists!=null)LoadLocal();
        using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/WALeg.ico")).Stream;
        using var source=new System.Drawing.Icon(stream,32,32);
        var icon=(System.Drawing.Icon)source.Clone();
        tray=new Forms.NotifyIcon{Icon=icon,Text="WALeg • Double-click to restore"};
        void RestoreWindow(){Show();WindowState=WindowState.Normal;Activate();tray.Visible=false;}
        tray.DoubleClick+=(_,_)=>RestoreWindow();tray.BalloonTipClicked+=(_,_)=>{RestoreWindow();Tabs.SelectedIndex=5;};
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized&&prefs.Frequency!="Off"){tray.Visible=true;Hide();}};
        Closed+=(_,_)=>{timer.Stop();tray.Dispose();icon.Dispose();};
        timer.Tick+=async(_,_)=>{
            if(prefs.Frequency=="Off"||active!=null||lists==null||!IsEnabled)return;
            await Work(async ct=>{
                await SyncSelected(ct);
                if(Scope.SelectedIndex==0 && Bill.Text=="" && Expr.Text=="" && Part.SelectedIndex==0 && ByCommittee.Text=="" && BySponsor.Text=="" && WatchOnly.IsChecked!=true)
                    await SearchSelected(ct);
                else await ScanWatch(ct);
                Digest();
            });
        };
        timer.Start();
    }
    private async Task ScanWatch(CancellationToken ct){
        LoadLocal();
        var key=Space+"/monitor/"+lists!.ActiveSet;
        var last=journal.Read<Observation>(key);
        var current=new Dictionary<string,Observation>();var messages=new List<string>();
        var profile=lists.For();
        await foreach(var u in ReadInBackground(reviewer.RunAsync(new("archive",Period,default,IncludeIgnored:true),profile,ct),ct)){
            if(u.Result is not {} row)continue;
            var n=Settings.BillNumber(row.Document.BillId);var d=ScoreStore.Key(row.Document);
            var obs=new Observation(d,moves.GetValueOrDefault(n)?.ToString()??"",string.Join("|",(agenda.GetValueOrDefault(n)??[]).Select(h=>h.Summary)),string.Join("|",(proposals.GetValueOrDefault(n)??[]).Select(p=>p.Name+p.Action)),null);
            current[n]=obs;
            if(!last.TryGetValue(n,out var prev)){if(last.Count>0&&!profile.Blacklist.Contains(n))messages.Add("New • "+row.Document.BillId);continue;}
            if(prev.Version!=d)messages.Add((profile.Blacklist.Contains(n)?"Ignored revision":"Revision")+" • "+row.Document.BillId);
            if(profile.Blacklist.Contains(n))continue;
            if(prev.Agenda!=obs.Agenda)messages.Add("Agenda • "+row.Document.BillId+" "+(obs.Agenda==""?"removed or expired":obs.Agenda));
            if(prev.Status!=obs.Status)messages.Add("Status • "+row.Document.BillId+" "+moves.GetValueOrDefault(n)?.History);
            if(prev.Amendments!=obs.Amendments)messages.Add("Amendment • "+row.Document.BillId);
        }
        journal.Write(key,current);Notify(messages);
    }
    private void Monitor(object sender,RoutedEventArgs e){
        if(active!=null||lists==null)return;
        var when=Pick(["Off","Immediate","Daily","Weekly"],prefs.Frequency);
        var threshold=Field(prefs.Threshold.ToString());var district=Field(prefs.District);
        var start=new DatePicker{SelectedDate=DateTime.TryParse(prefs.SessionStart,out var dt)?dt:null};
        var dates=Field(prefs.Cutoffs,true);
        var boxes=categories.Select(c=>Option(c,prefs.Events?.Contains(c)??true)).ToArray();
        var inputs=new List<(string,Control)>{("Check every 30 minutes while running. Minimize to tray. Closing stops checks.",when),("Attention alert threshold (0–100)",threshold),("Legislative district",district),("Session start (Pacific calendar days)",start),("Cutoff dates and labels from official calendar",dates)};
        inputs.AddRange(boxes.Select(x=>("",(Control)x)));
        if(!ReviewDialogs.Ask(this,"Alerts & calendar",inputs.ToArray()))return;
        if(!int.TryParse(threshold.Text,out var t)||t<0||t>100){Status.Text="Enter a threshold from 0 to 100.";return;}
        prefs=new((string)when.SelectedItem,t,district.Text.Trim(),boxes.Where(x=>x.IsChecked==true).Select(x=>(string)x.Content).ToArray(),start.SelectedDate?.ToString("yyyy-MM-dd")??"",dates.Text);
        journal.Put(Space+"/settings","prefs",prefs);Dashboard();
    }
    private void Balloon(string message){
        if(tray==null)return;
        tray.Visible=true;tray.ShowBalloonTip(10000,"WALeg • "+Period,message[..Math.Min(230,message.Length)],Forms.ToolTipIcon.Info);
    }
    private void Notify(List<string> messages){
        var items=messages.Where(m=>prefs.Events==null||prefs.Events.Any(x=>m.StartsWith(x,StringComparison.Ordinal))).Distinct().ToArray();
        if(items.Length==0)return;
        var now=Settings.PacificNow;
        var text=$"{now:g} PT • {items.Length} updates\n"+string.Join("\n",items);
        journal.Put(Space+"/alerts",DateTime.UtcNow.Ticks.ToString(),text);Inbox.Text=text+"\n"+Inbox.Text;
        if(prefs.Frequency=="Immediate")Balloon(text);
        else if(prefs.Frequency is "Daily" or "Weekly")journal.Put(Space+"/queue",DateTime.UtcNow.Ticks.ToString(),text);
    }
    private void Digest(){
        if(prefs.Frequency is not ("Daily" or "Weekly"))return;
        var now=Settings.PacificNow;var last=journal.Read<DateTime>(Space+"/digest").GetValueOrDefault("sent");
        if(now.Date<last.Date.AddDays(prefs.Frequency=="Daily"?1:7))return;
        var data=journal.Read<string>(Space+"/queue");if(data.Count==0)return;
        Balloon(prefs.Frequency+" digest • "+string.Join("\n",data.Values));
        journal.Write<string>(Space+"/queue",[],true);journal.Put(Space+"/digest","sent",now);
    }
    private void OnScored(BillRow row){
        if(row.Review is not {} report)return;
        var last=journal.Read<int>(Topic+"/lastScore");
        if(row.Score>=prefs.Threshold && (!last.TryGetValue(row.Number,out var prior)||prior<prefs.Threshold))
            Notify(["High score • "+row.Document.BillId+" "+row.Score+"/100 "+row.Effect]);
        journal.Put(Topic+"/lastScore",row.Number,row.Score!.Value);
        if(report.EstimatedUsd is decimal cost)journal.Put(Space+"/spend",Guid.NewGuid().ToString(),cost);
        row.Stale=false;
    }
}
