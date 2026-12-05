using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WALeg.Review;
using Washington.Legislature;

namespace WALeg.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpClient http=new(){Timeout=TimeSpan.FromMinutes(3)};
    private readonly BillText texts;
    private readonly Reviewer reviewer;
    private readonly ObservableCollection<Result> rows=[];
    private Settings? settings;
    private CancellationTokenSource? active;
    private Report? report;
    private readonly string[] modes=["prefiled","archive","hearings","all"];

    public MainWindow()
    {
        InitializeComponent();
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WALeg");
        texts=new(http,Path.Combine(data,"text"));
        reviewer=new(new LegislatureClient(http),texts);
        Results.ItemsSource=rows;
        FromDate.SelectedDate=Settings.PacificNow.Date;
        Biennium.ItemsSource=Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow));
        Biennium.SelectedIndex=0;
        Load(Path.Combine(AppContext.BaseDirectory,"settings.json"));
        Closed+=(_,_)=>{active?.Cancel();http.Dispose();};
    }
    private void Load(string path)
    {
        try { settings=Settings.Parse(File.ReadAllText(path)); Prompt.Text=settings.Prompt; ProfileName.Text=Path.GetFileName(path); ProfileName.ToolTip=path; }
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private void LoadProfile(object sender,RoutedEventArgs e)
    {
        var picker=new OpenFileDialog{Filter="WALeg settings (*.json)|*.json"};
        if(picker.ShowDialog(this)==true) Load(picker.FileName);
    }
    private void ScopeChanged(object sender,SelectionChangedEventArgs e)
    {
        if(DatePanel==null || DaysPanel==null)return;
        DatePanel.Visibility=DaysPanel.Visibility=Scope.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
    }
    private async Task Work(Func<CancellationToken,Task> action)
    {
        if(active!=null)return;
        using var token=new CancellationTokenSource();active=token;
        SearchButton.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=false;StopButton.IsEnabled=true;
        try {await action(token.Token);}
        catch(OperationCanceledException) when(token.IsCancellationRequested){Status.Text="Stopped.";}
        catch(Exception ex){Status.Text=ex.Message;Log.AppendText(ex.Message+Environment.NewLine);}
        finally{active=null;SearchButton.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=true;StopButton.IsEnabled=false;}
    }
    private void Stop(object sender,RoutedEventArgs e)=>active?.Cancel();
    private async void Sync(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        Log.Clear();
        await foreach(var u in reviewer.Archive.SyncAsync(ct)) Show(u);
    });
    private async void SearchClick(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var profile=settings??throw new InvalidOperationException("Select a valid settings file.");
        string mode=modes[Scope.SelectedIndex];
        var query=new Search(mode,(string)Biennium.SelectedItem,DateOnly.FromDateTime(FromDate.SelectedDate??Settings.PacificNow),
            mode=="hearings"?int.Parse(Days.Text):14,string.IsNullOrWhiteSpace(Bill.Text)?null:Bill.Text.Trim(),Browse.IsChecked==true);
        rows.Clear();Log.Clear();Status.Text="Searching…";
        await foreach(var u in reviewer.RunAsync(query,profile,ct)){Show(u);if(u.Result!=null)rows.Add(u.Result);}
    });
    private void Show(Update u)
    {
        Status.Text=u.Message;
        if(u.Kind is "warning" or "done" or "progress"){Log.AppendText(u.Message+Environment.NewLine);Log.ScrollToEnd();}
    }
    private void Selection(object sender,SelectionChangedEventArgs e)
    {
        if(Details==null)return;
        report=null;AssessmentText.Clear();Details.Clear();
        if(Results.SelectedItem is not Result r)return;
        Details.Text=string.Join("\n\n",new[]{r.Document.BillId+" • "+r.Document.Name,r.Title}
            .Concat(r.Hearings.Select(h=>$"{h.TimePacific} PT | {h.Committee} | {h.Room}\n{h.AgendaNote}"))
            .Concat(r.Hits.Select(h=>$"{h.Term}: …{h.Excerpt}…")));
    }
    private async void ReadText(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(Results.SelectedItem is not Result r)return;
        string body=await texts.ReadAsync(r.Document,ct);
        if(ReferenceEquals(Results.SelectedItem,r)) Details.Text=body;
    });
    private void OpenArchive(object sender,RoutedEventArgs e)
    {
        try{Directory.CreateDirectory(texts.ArchiveRoot);Open(texts.ArchiveRoot);}catch(Exception ex){Status.Text=ex.Message;}
    }
    private static void Open(string path)=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    private void Official(object sender,RoutedEventArgs e)
    {
        try{if(Results.SelectedItem is Result r) Open(BillText.OfficialUri(r.Document.Url).AbsoluteUri);}catch(Exception ex){Status.Text=ex.Message;}
    }
    private async void Score(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(Results.SelectedItem is not Result r || settings==null)throw new ArgumentException("Select a bill version and settings.");
        Status.Text="Requesting concern score…";
        var scored=await new Scoring(http,texts).ScoreAsync(r.Document,settings with{Prompt=Prompt.Text},Environment.GetEnvironmentVariable("OPENAI_API_KEY"),ct);
        if(ReferenceEquals(Results.SelectedItem,r)){report=scored;AssessmentText.Text=JsonSerializer.Serialize(report,Settings.Json);}
        Status.Text=$"{r.Document.BillId}: {scored.Assessment.Score}/100";
    });
    private void SaveScore(object sender,RoutedEventArgs e)
    {
        if(report==null){Status.Text="Score a selected version first.";return;}
        var picker=new SaveFileDialog{Filter="Assessment (*.json)|*.json",FileName=report.Document.Name+"-review.json"};
        try{if(picker.ShowDialog(this)==true)File.WriteAllText(picker.FileName,JsonSerializer.Serialize(report,Settings.Json));}catch(Exception ex){Status.Text=ex.Message;}
    }
}
