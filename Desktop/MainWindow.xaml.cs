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
    private const string ProfilePrompt = "Settings profile default";
    private readonly PromptStore promptStore;
    private SortedDictionary<string,string> savedPrompts = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? preview;
    private bool copying;
    private Settings? settings;
    private ListSettings? lists;
    private string settingsFile="", originalJson="";
    private bool updatingSets;
    private string resultSet="";
    private CancellationTokenSource? active;
    private Report? report;
    private readonly string[] modes=["prefiled","archive","hearings","all"];

    public MainWindow()
    {
        InitializeComponent();
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WALeg");
        promptStore=new(Path.Combine(data,"prompts.json"));
        texts=new(http,Path.Combine(data,"text"));
        reviewer=new(new LegislatureClient(http),texts);
        Results.ItemsSource=rows;
        FromDate.SelectedDate=Settings.PacificNow.Date;
        Biennium.ItemsSource=Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow));
        Biennium.SelectedIndex=0;
        Load(Path.Combine(AppContext.BaseDirectory,"settings.json"));
        Closed+=(_,_)=>{preview?.Cancel();active?.Cancel();http.Dispose();};
    }
    private void Load(string path)
    {
        try
        {
            string json=File.ReadAllText(path);
            var book=ListSettings.Parse(json);
            settingsFile=path; originalJson=json;
            ApplyLists(book,true);
            RefreshPrompts(ProfilePrompt);
            ProfileName.Text=Path.GetFileName(path); ProfileName.ToolTip=path;
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private void ApplyLists(ListSettings book,bool clearResults)
    {
        lists=book; settings=book.For();
        updatingSets=true;
        try{Sets.ItemsSource=book.ListSets.Select(s=>s.Name).ToArray();Sets.SelectedItem=book.ActiveSet;}
        finally{updatingSets=false;}
        if(clearResults){rows.Clear();resultSet=book.ActiveSet;}
    }

    private bool SaveLists(ListSettings book,bool clearResults)
    {
        try
        {
            originalJson=book.Save(settingsFile,originalJson);
            ApplyLists(book,clearResults);
            Status.Text=$"Saved list set: {book.ActiveSet}";
            return true;
        }
        catch(Exception ex){Status.Text=ex.Message;return false;}
    }
    private void SetChanged(object sender,SelectionChangedEventArgs e)
    {
        if(updatingSets || lists==null || Sets.SelectedItem is not string name || name==lists.ActiveSet)return;
        if(!SaveLists(lists with{ActiveSet=name},true)) ApplyLists(lists,false);
    }
    private void EditSet(object sender,RoutedEventArgs e)=>OpenEditor(false);
    private void NewSet(object sender,RoutedEventArgs e)=>OpenEditor(true);
    private void OpenEditor(bool create)
    {
        if(lists==null)return;
        var edit=new ListEditor(lists,create){Owner=this};
        if(edit.ShowDialog()==true && edit.Edited!=null)SaveLists(edit.Edited,true);
    }
    private void DeleteSet(object sender,RoutedEventArgs e)
    {
        if(lists==null)return;
        if(lists.ListSets.Length==1){Status.Text="Keep at least one list set.";return;}
        if(MessageBox.Show(this,$"Delete the {lists.ActiveSet} list set?","Delete list set",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var rest=lists.ListSets.Where(s=>s.Name!=lists.ActiveSet).ToArray();
        SaveLists(lists with{ListSets=rest,ActiveSet=rest[0].Name},true);
    }
    private void ResultRowLoaded(object sender,DataGridRowEventArgs e)
    {
        var menu=new ContextMenu();
        var ignore=new MenuItem{Header="Add to Ignore list"};
        var watch=new MenuItem{Header="Add to Watch list"};
        ignore.Click+=IgnoreBill;
        watch.Click+=WatchBill;
        menu.Items.Add(ignore);
        menu.Items.Add(watch);
        e.Row.ContextMenu=menu;
    }
    private void IgnoreBill(object sender,RoutedEventArgs e)=>Classify(sender,false);
    private void WatchBill(object sender,RoutedEventArgs e)=>Classify(sender,true);
    private void Classify(object sender,bool watch)
    {
        if(lists==null || sender is not MenuItem item || ItemsControl.ItemsControlFromItemContainer(item) is not ContextMenu menu ||
            menu.PlacementTarget is not DataGridRow {Item:Result row})return;
        var set=lists.Find(lists.ActiveSet);
        string num=Settings.BillNumber(row.Document.BillId);
        if(!SaveLists(lists.WithSet(set.Name,set.Classify(num,watch)),false))return;
        if(!watch)foreach(var r in rows.Where(r=>Settings.BillNumber(r.Document.BillId)==num).ToArray())rows.Remove(r);
        Status.Text=$"{row.Document.BillId} added to the {(watch?"watch":"ignore")} list in {set.Name}.";
    }
    private async void ExportHtml(object sender,RoutedEventArgs e)
    {
        if(rows.Count==0){Status.Text="Search for bills before exporting.";return;}
        var picker=new OpenFolderDialog{Title="Choose where to export the bill list"};
        if(picker.ShowDialog(this)!=true)return;
        var snapshot=Results.Items.OfType<Result>().ToArray();
        string name=resultSet;
        try
        {
            string index=await Task.Run(()=>BillHtmlExport.Write(picker.FolderName,snapshot,name));
            Status.Text=$"Exported {index}";Open(index);
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }

    private void RefreshPrompts(string selected)
    {
        savedPrompts=promptStore.Read();
        Preset.ItemsSource=new[]{ProfilePrompt}.Concat(savedPrompts.Keys).ToArray();
        Preset.SelectedItem=Preset.Items.Cast<string>().First(k=>k.Equals(selected,StringComparison.OrdinalIgnoreCase));
    }

    private void ChoosePrompt(object sender,SelectionChangedEventArgs e)
    {
        if(Preset.SelectedItem is not string name) return;
        bool fromProfile=name==ProfilePrompt;
        Prompt.Text=fromProfile ? settings?.Prompt ?? "" : savedPrompts[name];
        PromptName.Text=fromProfile ? "My scoring prompt" : name;
    }

    private void NewPrompt(object sender,RoutedEventArgs e)
    {
        Preset.SelectedIndex=-1;
        PromptName.Clear();
        Prompt.Clear();
        PromptName.Focus();
    }

    private void SavePrompt(object sender,RoutedEventArgs e)
    {
        try
        {
            string name=PromptName.Text.Trim();
            if(name.Equals(ProfilePrompt,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a name for your saved copy of the profile prompt.");
            promptStore.Save(name,Prompt.Text);
            RefreshPrompts(name);
            Status.Text=$"Saved prompt: {name}";
        }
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
        UpdateSyncLabel();
        DatePanel.Visibility=DaysPanel.Visibility=Scope.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
    }
    private async Task Work(Func<CancellationToken,Task> action)
    {
        if(active!=null)return;
        using var token=new CancellationTokenSource();active=token;
        SetActions.IsEnabled=SearchButton.IsEnabled=Scope.IsEnabled=Biennium.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=false;StopButton.IsEnabled=true;
        try {await action(token.Token);}
        catch(OperationCanceledException) when(token.IsCancellationRequested){Status.Text="Stopped.";}
        catch(Exception ex){Status.Text=ex.Message;Log.AppendText(ex.Message+Environment.NewLine);}
        finally{active=null;SetActions.IsEnabled=SearchButton.IsEnabled=Scope.IsEnabled=Biennium.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=true;StopButton.IsEnabled=false;}
    }
    private void Stop(object sender,RoutedEventArgs e)=>active?.Cancel();
    private void UpdateSyncLabel(bool syncing=false)
    {
        string target=Scope.SelectedIndex==0 ? "prefiled bills" : $"all {Biennium.SelectedItem} bills";
        SyncButton.Content=syncing ? $"Syncing {target}…" : $"Sync {target}";
    }

    // SQLite queries and archive parsing can run synchronously between progress events.
    private static async IAsyncEnumerable<Update> ReadInBackground(IAsyncEnumerable<Update> source,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = System.Threading.Channels.Channel.CreateBounded<Update>(128);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var producer = Task.Run(async () =>
        {
            try
            {
                await foreach (var item in source.WithCancellation(stop.Token))
                    await channel.Writer.WriteAsync(item,stop.Token);
                channel.Writer.TryComplete();
            }
            catch (Exception ex) { channel.Writer.TryComplete(ex); }
        });
        try
        {
            await foreach (var update in channel.Reader.ReadAllAsync(ct)) yield return update;
        }
        finally { stop.Cancel(); await producer; }
    }
    private async void Sync(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var updates=Scope.SelectedIndex==0 ? reviewer.Archive.SyncAsync(ct)
            : reviewer.Archive.SyncAllAsync((string)Biennium.SelectedItem,ct);
        Log.Clear();
        UpdateSyncLabel(true);
        Status.Text=SyncButton.Content.ToString();
        try { await foreach(var update in ReadInBackground(updates,ct)) Show(update); }
        finally { UpdateSyncLabel(); }
    });
    private async void SearchClick(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var profile=settings??throw new InvalidOperationException("Select a valid settings file.");
        string mode=modes[Scope.SelectedIndex];
        var query=new Search(mode,(string)Biennium.SelectedItem,DateOnly.FromDateTime(FromDate.SelectedDate??Settings.PacificNow),
            mode=="hearings"?int.Parse(Days.Text):14,string.IsNullOrWhiteSpace(Bill.Text)?null:Bill.Text.Trim(),Browse.IsChecked==true,WatchOnly.IsChecked==true);
        rows.Clear();resultSet=lists!.ActiveSet;Log.Clear();Status.Text="Searching…";
        var refresh=Stopwatch.StartNew();
        await foreach(var u in ReadInBackground(reviewer.RunAsync(query,profile,ct),ct))
        {
            Show(u);
            if(u.Result is {} row && !settings!.Blacklist.Contains(Settings.BillNumber(row.Document.BillId)))
                rows.Add(row);
            if(refresh.ElapsedMilliseconds>=60)
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                refresh.Restart();
            }
        }
    });
    private void Show(Update u)
    {
        Status.Text=u.Message;
        if(u.Kind is "warning" or "done" or "progress"){Log.AppendText(u.Message+Environment.NewLine);Log.ScrollToEnd();}
    }
    private async void Selection(object sender,SelectionChangedEventArgs e)
    {
        if(Details==null)return;
        report=null;
        AssessmentText.Clear();
        FullText.IsEnabled=Results.SelectedItem is Result;
        CopyButton.IsEnabled=FullText.IsEnabled && !copying;
        await RefreshDetails();
    }

    private async void ToggleText(object sender,RoutedEventArgs e)=>await RefreshDetails();

    private async Task RefreshDetails()
    {
        preview?.Cancel();
        preview=null;
        Details.Clear();
        if(Results.SelectedItem is not Result r)return;
        if(FullText.IsChecked!=true)
        {
            Details.Text=string.Join("\n\n",new[]{r.Document.BillId+" • "+r.Document.Name,r.Title}
                .Concat(r.Hearings.Select(h=>$"{h.TimePacific} PT | {h.Committee} | {h.Room}\n{h.AgendaNote}"))
                .Concat(r.Hits.Select(h=>$"{h.Term}: …{h.Excerpt}…")));
            return;
        }
        using var token=new CancellationTokenSource();
        preview=token;
        Details.Text="Loading full text…";
        try
        {
            string body=await texts.ReadAsync(r.Document,token.Token);
            if(!token.IsCancellationRequested) Details.Text=body;
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { }
        catch(Exception ex){if(!token.IsCancellationRequested) Details.Text=ex.Message;}
        finally{if(ReferenceEquals(preview,token)) preview=null;}
    }

    private async void CopyBill(object sender,RoutedEventArgs e)
    {
        if(copying || Results.SelectedItem is not Result r)return;
        copying=true;
        CopyButton.IsEnabled=false;
        try
        {
            string body=await texts.ReadAsync(r.Document,CancellationToken.None);
            if(!IsVisible || !ReferenceEquals(r,Results.SelectedItem)) return;
            Clipboard.SetDataObject(body,true);
            Status.Text=$"Copied full text of {r.Document.BillId} ({r.Document.Name}).";
        }
        catch(Exception ex){Status.Text=$"Could not copy bill: {ex.Message}";}
        finally{copying=false;CopyButton.IsEnabled=Results.SelectedItem is Result;}
    }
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
        if(string.IsNullOrWhiteSpace(Prompt.Text))throw new ArgumentException("Enter or select a scoring prompt.");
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
