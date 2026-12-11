using System.Collections.ObjectModel;
using System.Diagnostics;
using System.ComponentModel;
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
    private readonly ObservableCollection<BillRow> rows=[];
    private readonly Scoring scoring;
    private int promptGeneration;
    private const string ProfilePrompt = "Search set prompt";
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
    private readonly string[] modes=["archive","hearings","all","executive"];

    public MainWindow()
    {
        InitializeComponent();
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WALeg");
        promptStore=new(Path.Combine(data,"prompts.json"));
        texts=new(http,Path.Combine(data,"text"));
        reviewer=new(new LegislatureClient(http),texts);
        scoring=new Scoring(http,texts);
        journal=new(texts.ArchiveRoot);
        feed=new(new LegislatureClient(http));
        Results.ItemsSource=rows;
        FromDate.SelectedDate=Settings.PacificNow.Date;
        Biennium.ItemsSource=Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow));
        Biennium.SelectedIndex=0;
        Load(Path.Combine(AppContext.BaseDirectory,"settings.json"));
        InitializeMonitor();
        ContentRendered+=StartReview;
        Closed+=(_,_)=>{preview?.Cancel();active?.Cancel();http.Dispose();};
    }
    private async void StartReview(object? sender,EventArgs args)
    {
        ContentRendered-=StartReview;
        if(lists==null)return;
        var latest=int.Parse(((string)Biennium.SelectedItem)[..4]);
        var years=new ComboBox{ItemsSource=Enumerable.Range(1991,latest-1991+2).Reverse(),SelectedItem=Math.Max(latest,Settings.PacificNow.Year)};
        var sets=new ComboBox{ItemsSource=Sets.ItemsSource,SelectedItem=Sets.SelectedItem};
        var sync=new CheckBox{Content="Get latest bills before starting?"};
        if(!ReviewDialogs.Ask(this,"Start bill review",("Legislative year (searches its two-year biennium)",years),("Search set",sets),("",sync))){Close();return;}
        Biennium.SelectedItem=Settings.Biennium((int)years.SelectedItem);
        if(sets.SelectedItem is string chosen && chosen!=lists.ActiveSet && !SaveLists(lists with{ActiveSet=chosen},true))return;
        await Work(async ct=>{if(sync.IsChecked==true)await SyncSelected(ct);ct.ThrowIfCancellationRequested();await SearchSelected(ct);});
    }
    private void Load(string path)
    {
        try
        {
            string json=File.ReadAllText(path);
            var book=ListSettings.Parse(json);
            if(book.Period==null && (book.Notes.Count>0 || book.ListSets.Any(x=>x.WatchList.Length+x.IgnoreList.Length>0))){
                var target=new ComboBox{ItemsSource=Biennium.ItemsSource,SelectedItem=Biennium.SelectedItem};
                if(!ReviewDialogs.Ask(this,"Assign legacy lists",("Which biennium owns the existing watch lists, ignores and notes?",target)))return;
                book=book.At((string)target.SelectedItem);
                File.Copy(path,path+"."+Guid.NewGuid().ToString("N")+".bak");
                json=book.Save(path,json);
            }
            if(!json.Contains("\"profileId\""))book=book with{ProfileId=Civic.Digest(Path.GetFullPath(path).ToUpperInvariant())};
            settingsFile=path; originalJson=json;
            book=book.At((string)Biennium.SelectedItem);
            ApplyLists(book,true);
            RefreshPrompts(ProfilePrompt);
            ProfileName.Text=Path.GetFileName(path); ProfileName.ToolTip=path;
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private void ApplyLists(ListSettings book,bool clearResults)
    {
        lists=book; settings=book.For();Period=(string)Biennium.SelectedItem;
        ApplyGridColumns(book);
        updatingSets=true;
        try{Sets.ItemsSource=book.ListSets.Select(s=>s.Name).ToArray();Sets.SelectedItem=book.ActiveSet;}
        finally{updatingSets=false;}
        if(clearResults){ClearAdvanced();rows.Clear();Cards.Children.Clear();Health.Text="";Inbox.Clear();resultSet=book.ActiveSet;RefreshPrompts(ProfilePrompt); Prompt.Text=settings.Prompt;}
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
    private async void SetChanged(object sender,SelectionChangedEventArgs e)
    {
        if(updatingSets || lists==null || Sets.SelectedItem is not string name || name==lists.ActiveSet)return;
        if(SaveLists(lists with{ActiveSet=name},true)) await Work(SearchSelected);
        else ApplyLists(lists,false);
    }
    private void EditSet(object sender,RoutedEventArgs e)=>OpenEditor(false);
    private void NewSet(object sender,RoutedEventArgs e)=>OpenEditor(true);
    private async void OpenEditor(bool create)
    {
        if(lists==null)return;
        var edit=new ListEditor(lists,create){Owner=this};
        if(edit.ShowDialog()!=true || edit.Edited==null)return;
        var selected=Choice?.SelectionKey;
        var filter=Filter;
        if(SaveLists(edit.Edited,true)){
            await Work(SearchSelected);
            RestoreSelection(selected,filter);
        }
    }
    private async void DeleteSet(object sender,RoutedEventArgs e)
    {
        if(lists==null)return;
        if(lists.ListSets.Length==1){Status.Text="Keep at least one list set.";return;}
        if(MessageBox.Show(this,$"Delete the {lists.ActiveSet} list set?","Delete list set",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var rest=lists.ListSets.Where(s=>s.Name!=lists.ActiveSet).ToArray();
        if(SaveLists(lists with{ListSets=rest,ActiveSet=rest[0].Name},true))await Work(SearchSelected);
    }
    private void ResultRowLoaded(object sender,DataGridRowEventArgs e)
    {
        var menu=new ContextMenu();
        var copy=new MenuItem{Header="Copy rows for Excel",InputGestureText="Ctrl+C"};
        copy.Click+=(_,_)=>CopyGridRows(e.Row.Item as BillRow);
        menu.Items.Add(copy);
        menu.Items.Add(new Separator());
        var ignore=new MenuItem{Header="Add to Ignore list"};
        var watch=new MenuItem{Header="Add to Watch list"};
        ignore.Click+=IgnoreBill;
        watch.Click+=WatchBill;
        menu.Items.Add(ignore);
        menu.Items.Add(watch);
        var notes=new MenuItem{Header="View all notes…",ToolTip="Read your notes and every saved AI review for this bill and biennium."};
        notes.Click+=(_,_)=>{if(e.Row.Item is BillRow r)ShowNotes(r);};
        menu.Items.Add(notes);
        var restore=new MenuItem{Header="Restore ignored bill"};restore.Click+=Restore;menu.Items.Add(restore);
        var changes=new MenuItem{Header="View changes…"};
        changes.Click+=async (_,_)=>{if(e.Row.Item is Result item)await ViewChanges(item);};
        menu.Items.Add(changes);
        e.Row.ContextMenu=menu;
    }
    private void IgnoreBill(object sender,RoutedEventArgs e)=>Classify(sender,false);
    private void WatchBill(object sender,RoutedEventArgs e)=>Classify(sender,true);
    private async void Classify(object sender,bool watch)
    {
        if(active!=null || lists==null || sender is not MenuItem item || ItemsControl.ItemsControlFromItemContainer(item) is not ContextMenu menu ||
            menu.PlacementTarget is not DataGridRow {Item:Result row})return;
        var set=lists.Find(lists.ActiveSet);
        string num=Settings.BillNumber(row.Document.BillId);
        var duration=new ComboBox{ItemsSource=new[]{"This version","Until substantive change","Entire biennium"},SelectedIndex=0};
        var note=Field(lists.Notes.GetValueOrDefault(num,""),true);
        var effect=Pick(["Use AI assessment",..Scoring.Effects],lists.Effects.GetValueOrDefault(num)??"Use AI assessment");
        effect.ToolTip="Your effect applies across sets for this bill and biennium. The AI attention score stays unchanged.";
        if(!ReviewDialogs.Ask(this,watch?"Add to watch list":"Add to ignore list",watch?[("Shared note",note),("Reviewer effect • overrides AI",effect)]:[("Shared note",note),("Ignore for",duration)]))return;
        if(!watch && duration.SelectedIndex<2){
            await Suppress(row,duration.SelectedIndex==1,note.Text);return;
        }
        SetSuppression(num,null);
        var updated=watch?lists.WithEffect(num,effect.SelectedIndex==0?null:(string)effect.SelectedItem):lists;
        if(!SaveLists(updated.WithSet(set.Name,set.Classify(num,watch),new Dictionary<string,string>{[num]=note.Text}),false))return;
        await Work(SearchSelected);
        Status.Text=$"{row.Document.BillId} added to the {(watch?"watch":"ignore")} list in {set.Name}.";
    }
    private async void ExportHtml(object sender,RoutedEventArgs e)
    {
        if(active!=null)return;
        if(rows.Count==0){Status.Text="Search for bills before exporting.";return;}
        var picker=new OpenFolderDialog{Title="Choose where to export the bill list"};
        if(picker.ShowDialog(this)!=true)return;
        var opts=ExportOptions();if(opts==null)return;
        var visible=Results.Items.OfType<BillRow>().ToArray();
        var selected=BillRow.ExportRows(rows,visible,opts[8]);
        if(selected.Length==0){Status.Text="No visible bills. Choose all search results to export the full list.";return;}
        var snapshot=selected.Select(r=>r.PublicResult(opts)).ToArray();
        var scoringSettings=settings! with{Prompt=Prompt.Text};
        var period=Period;
        string folder=picker.FolderName;
        string name=resultSet;
        try
        {
            string index=await Task.Run(()=>BillHtmlExport.Write(folder,snapshot,name,
                opts[2]?scoring.Scores.Load(period,scoringSettings):null));
            Status.Text=$"Exported {snapshot.Length} bills to {index}";Open(index);
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }

    private async void ExportNotes(object sender,RoutedEventArgs e)
    {
        if(active!=null || settings==null || Biennium.SelectedItem is not string period)return;
        var picker=new OpenFolderDialog{Title=$"Export bills with notes from the {period} archive"};
        if(picker.ShowDialog(this)!=true)return;
        var profile=settings with{Prompt=Prompt.Text};
        var folder=picker.FolderName;
        var publicNotes=journal.Read<Assignment>(Space+"/work").Where(x=>!string.IsNullOrWhiteSpace(x.Value.Public)).ToDictionary(x=>x.Key,x=>x.Value.Public);
        await Work(async ct=>{
            Status.Text=$"Exporting {period} bills with notes…";
            string path=await Task.Run(()=>BillHtmlExport.WriteNotedAsync(folder,reviewer,period,profile,ct,publicNotes),ct);
            Status.Text=$"Exported {path}";
            Open(path);
        });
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
            if(lists==null)return;
            var current=lists.Find(lists.ActiveSet);
            if(!SaveLists(lists.WithSet(current.Name,current with{Prompt=Prompt.Text}),false))return;
            promptStore.Save(name,Prompt.Text);
            RefreshPrompts(name);
            Status.Text=$"Saved prompt: {name}";
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }

    private void LoadProfile(object sender,RoutedEventArgs e)
    {
        var picker=new OpenFileDialog{Filter="WALeg settings (*.json)|*.json"};
        if(picker.ShowDialog(this)==true){Load(picker.FileName);if(lists!=null)LoadLocal();}
    }
    private void ScopeChanged(object sender,SelectionChangedEventArgs e)
    {
        if(DatePanel==null || DaysPanel==null)return;
        if(sender==Biennium && BySponsor!=null && ByCommittee!=null){ResetDirectoryChoices(BySponsor);ResetDirectoryChoices(ByCommittee);}
        if(sender==Biennium && lists!=null && Biennium.SelectedItem is string b){ApplyLists(lists.At(b),true);Cards.Children.Clear();Health.Text="Search to load "+b;LoadLocal();}
        UpdateSyncLabel();
        DatePanel.Visibility=DaysPanel.Visibility=Scope.SelectedIndex is 1 or 3?Visibility.Visible:Visibility.Collapsed;
    }
    private async Task Work(Func<CancellationToken,Task> action)
    {
        if(active!=null)return;
        using var token=new CancellationTokenSource();active=token;
        EverySet.IsEnabled=PromptActions.IsEnabled=Prompt.IsEnabled=ScoreAllButton.IsEnabled=ExportNotesButton.IsEnabled=SetActions.IsEnabled=SearchButton.IsEnabled=Scope.IsEnabled=Biennium.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=false;StopButton.IsEnabled=true;
        try {await action(token.Token);}
        catch(OperationCanceledException) when(token.IsCancellationRequested){Status.Text="Stopped.";}
        catch(Exception ex){Status.Text=ex.Message;Log.AppendText(ex.Message+Environment.NewLine);}
        finally{active=null;EverySet.IsEnabled=PromptActions.IsEnabled=Prompt.IsEnabled=ScoreAllButton.IsEnabled=ExportNotesButton.IsEnabled=SetActions.IsEnabled=SearchButton.IsEnabled=Scope.IsEnabled=Biennium.IsEnabled=SyncButton.IsEnabled=ProfileButton.IsEnabled=ScoreButton.IsEnabled=true;StopButton.IsEnabled=false;}
    }
    private void Stop(object sender,RoutedEventArgs e)=>active?.Cancel();
    private void UpdateSyncLabel(bool syncing=false)
    {
        string target=$"all {Biennium.SelectedItem} bills";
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
    private async void Sync(object sender,RoutedEventArgs e)=>await Work(async ct=>{await SyncSelected(ct);await SearchSelected(ct);});
    private async Task SyncSelected(CancellationToken ct)
    {
        var updates=reviewer.Archive.SyncAllAsync((string)Biennium.SelectedItem,ct);
        Log.Clear();
        UpdateSyncLabel(true);
        Status.Text=SyncButton.Content.ToString();
        try {
            int failures=0;
            await foreach(var update in ReadInBackground(updates,ct)){Show(update);if(update.Kind=="warning")failures++;}
            journal.Put(Period+"/sync","last",$"{Settings.PacificNow:g} PT • {failures} retrieval issues");
            if(failures==0)journal.Put(Period+"/sync","success",Settings.PacificNow.ToString("g"));
            await PullActivity(ct);
        }
        finally { UpdateSyncLabel(); }
    }
    private async void SearchClick(object sender,RoutedEventArgs e){
        if(HasAdvanced){await Work(Refine);return;}
        if(active!=null)return;
        RestoreOriginalRows();
        await Work(SearchSelected);
    }
    private async Task SearchSelected(CancellationToken ct)
    {
        var profile=settings??throw new InvalidOperationException("Select a valid settings file.");
        string mode=modes[Scope.SelectedIndex];
        var query=new Search(mode,(string)Biennium.SelectedItem,DateOnly.FromDateTime(FromDate.SelectedDate??Settings.PacificNow),
            mode is "hearings" or "executive"?int.Parse(Days.Text):14,string.IsNullOrWhiteSpace(Bill.Text)?null:Bill.Text.Trim(),false,WatchOnly.IsChecked==true,IncludeIgnored:IncludeIgnored.IsChecked==true,AlteredOnly:AlteredOnly.IsChecked==true,ShowSponsors:true);
        await Populate(query,profile,ct);
    }
    private void Show(Update u)
    {
        Status.Text=u.Message;
        if(u.Kind is "warning" or "done" or "progress"){Log.AppendText(u.Message+Environment.NewLine);Log.ScrollToEnd();}
    }
    private async void Selection(object sender,SelectionChangedEventArgs e)
    {
        if(Details==null)return;
        // Navigate back to the matching passages when the user picks a new bill.
        if(Choice!=null && Results.IsKeyboardFocusWithin && active==null && Tabs.SelectedIndex is 1 or 3 or 4)
            Tabs.SelectedIndex=0;
        var detailsTask=RefreshDetails();
        DisplayAssessment();
        ShowAction();
        FullText.IsEnabled=Results.SelectedItem is Result;
        CopyButton.IsEnabled=FullText.IsEnabled && !copying;
        await detailsTask;
    }

    private async void ToggleText(object sender,RoutedEventArgs e)=>await RefreshDetails();

    private async Task RefreshDetails()
    {
        preview?.Cancel();
        preview=null;
        BillView.Visibility=Visibility.Collapsed;Details.Visibility=Visibility.Visible;
        Details.Clear();
        if(Results.SelectedItem is not Result r)return;
        if(FullText.IsChecked!=true)
        {
            Details.Text=string.Join("\n\n",new[]{r.Document.BillId+" • "+r.Document.Name,r.Title,r.SponsorLine}
                .Concat(r.Hearings.Select(h=>h.Summary))
                .Concat(r.Hits.Select(h=>$"{h.Term}: …{h.Excerpt}…")));
            return;
        }
        using var token=new CancellationTokenSource();
        preview=token;
        Details.Text="Loading full text…";
        try
        {
            string source=await texts.ReadHtmlAsync(r.Document,token.Token);
            string html=await Task.Run(()=>BillMarkup.BillHtml(source,r.SponsorLine),token.Token);
            if(!token.IsCancellationRequested)
            {
                BillView.NavigateToString(html);
                BillView.Visibility=Visibility.Visible;Details.Visibility=Visibility.Collapsed;
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { }
        catch(Exception ex){if(!token.IsCancellationRequested) Details.Text=ex.Message;}
        finally{if(ReferenceEquals(preview,token)) preview=null;}
    }

    private async Task ViewChanges(Result row)
    {
        try
        {
            var doc=row.Document;
            var previous=await reviewer.Archive.PreviousAsync(doc,CancellationToken.None);
            string html;
            if(previous==null)
                html=await Task.Run(async()=>BillMarkup.BillHtml(await texts.ReadHtmlAsync(doc,CancellationToken.None),row.SponsorLine));
            else
            {
                var oldText=await texts.ReadAsync(previous,CancellationToken.None);
                var newText=await texts.ReadAsync(doc,CancellationToken.None);
                html=await Task.Run(()=>BillMarkup.Changes(oldText,newText,previous.VersionLabel,doc.VersionLabel));
            }
            var browser=new WebBrowser();
            var window=new Window{Title=doc.BillId+(previous==null?" — No earlier version • official bill markup":" — Changes since previous version"),
                Width=900,Height=680,Owner=this,Content=browser,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.Show();browser.NavigateToString(html);
        }
        catch(Exception ex){Status.Text=ex.Message;}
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
    private void DisplayAssessment()
    {
        report=(Results.SelectedItem as BillRow)?.Review;
        DisplaySections();
        AssessmentText.Text=(Choice?.HumanEffect is string manual?$"Reviewer override • {manual}\n":"")+(report==null ? "" :
            $"{report.Assessment.Score}/100  •  {report.Assessment.Direction}  •  {report.Model}  •  {report.Created.ToLocalTime():g}\n\n"+
            report.Assessment.Rationale+"\n\n"+string.Join("\n\n",report.Assessment.Evidence.Select(e=>"“"+e+"”")));
    }

    private async void PromptChanged(object sender,TextChangedEventArgs e)
    {
        int generation=++promptGeneration;
        if(rows.Count==0 || settings==null)return;
        foreach(var item in rows)item.Display(null);
        DisplayAssessment();
        await Task.Delay(300);
        if(generation!=promptGeneration || active!=null || rows.Count==0)return;
        try
        {
            var profile=settings with{Prompt=Prompt.Text};
            var period=rows[0].Document.Biennium;
            var stored=await Task.Run(()=>scoring.Scores.Load(period,profile));
            if(generation==promptGeneration && active==null)ApplyScores(stored);
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }

    private void ApplyScores(Dictionary<string,Report> stored)
    {
        foreach(var item in rows)item.Display(stored.GetValueOrDefault(ScoreStore.Key(item.Document)));
        DisplayAssessment();
    }

    private Settings ScoreProfile()
    {
        if(settings==null || string.IsNullOrWhiteSpace(Prompt.Text))throw new ArgumentException("Select a scoring prompt first.");
        return settings with{Prompt=Prompt.Text};
    }

    private async Task Evaluate(BillRow row,Settings profile,CancellationToken ct)
    {
        if(Blocked(row))throw new ArgumentException("Ignored bill. Restore it before scoring.");
        var saved=await scoring.ScoreAsync(row.Document,profile,Environment.GetEnvironmentVariable("OPENAI_API_KEY"),ct);
        row.Display(saved);
        OnScored(row);
        if(ReferenceEquals(Results.SelectedItem,row))DisplayAssessment();
    }

    private async Task<bool> ConfirmCost(Document[] docs,Settings profile,string? batch,CancellationToken ct)
    {
        Status.Text="Estimating OpenAI cost…";
        // Even the output allowance alone crosses the threshold for a large batch.
        string? warning;
        if(profile.Model=="gpt-6-luna" && docs.Length*ScoringCost.LunaCost(0)>ScoringCost.Threshold)
            warning="This batch may use more compute than normal. The combined response allowance alone exceeds $0.10.\n\nAre you sure you want to continue?";
        else
        {
            decimal? estimate;
            try { estimate=await Task.Run(()=>scoring.EstimateAsync(docs,profile,ct),ct); }
            catch(Exception ex) when(batch!=null && ex is IOException or HttpRequestException) { estimate=null; }
            warning=ScoringCost.Warning(estimate);
        }
        ct.ThrowIfCancellationRequested();
        if(warning==null && batch==null)return true;
        string message=batch==null ? warning! : warning==null ? batch : batch+"\n\n"+warning;
        if(MessageBox.Show(this,message,warning==null?"Score all bills":"OpenAI cost warning",MessageBoxButton.YesNo,
            warning==null?MessageBoxImage.Question:MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)return true;
        Status.Text="Canceled. No scoring requests sent.";
        return false;
    }

    private async void Score(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(Results.SelectedItem is not BillRow row)throw new ArgumentException("Select a bill version first.");
        var profile=ScoreProfile();
        if(!await ConfirmCost([row.Document],profile,null,ct))return;
        Status.Text="Requesting attention score…";
        await Evaluate(row,profile,ct);
        Dashboard();
        Status.Text=$"{row.Document.BillId}: {row.Score}/100 • {row.Effect} saved.";
    });

    private async void ScoreAll(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(rows.Count==0){Status.Text="Search for bills first.";return;}
        var profile=ScoreProfile();
        string period=rows[0].Document.Biennium;
        var stored=await Task.Run(()=>scoring.Scores.Load(period,profile),ct);
        ApplyScores(stored);
        var pending=ScoreStore.Pending(Results.Items.OfType<BillRow>().Where(r=>!Blocked(r)),profile,stored).Cast<BillRow>().ToArray();
        if(pending.Length==0){Status.Text="All eligible bills already have saved scores for this prompt and model.";return;}
        if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
            throw new InvalidOperationException("Set OPENAI_API_KEY before starting WALeg.");
        string message=$"Send {pending.Length} of {rows.Count} listed bills to OpenAI using {profile.Model} and the current prompt?\n\n"+
            $"{resultSet} • {period}\nAPI charges apply. Ignored bills and matching saved scores are skipped. You can stop and resume.";
        if(!await ConfirmCost(pending.Select(row=>row.Document).ToArray(),profile,message,ct))return;
        int completed=0,failed=0;
        foreach(var row in pending)
        {
            ct.ThrowIfCancellationRequested();
            Status.Text=$"Scoring {completed+failed+1} of {pending.Length} • {row.Document.BillId} • {completed} saved";
            try { await Evaluate(row,profile,ct); completed++; }
            catch(Exception ex) when(!ct.IsCancellationRequested && (ex is IOException or JsonException ||
                ex is HttpRequestException {StatusCode:System.Net.HttpStatusCode.RequestEntityTooLarge}))
            {
                failed++;
                Show(new("warning",$"{row.Document.BillId}: {ex.Message}"));
            }
        }
        Dashboard();
        Show(new("done",$"Saved {completed} assessments. Skipped {rows.Count-pending.Length}. Failed {failed}."));
    });
    private void SaveScore(object sender,RoutedEventArgs e)
    {
        if(report==null){Status.Text="Score a selected version first.";return;}
        var picker=new SaveFileDialog{Filter="Assessment (*.json)|*.json",FileName=report.Document.Name+"-review.json"};
        try{if(picker.ShowDialog(this)==true)File.WriteAllText(picker.FileName,JsonSerializer.Serialize(report,Settings.Json));}catch(Exception ex){Status.Text=ex.Message;}
    }
}
