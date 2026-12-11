using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WALeg.Review;

namespace WALeg.Desktop;
public partial class MainWindow
{
    private HashSet<string>? narrowed;
    private string initialFilter="",initialSelection="";
    private Search? lastQuery;
    private bool expressionApplied;
    private bool HasAdvanced=>Part.SelectedIndex>0 || !string.IsNullOrWhiteSpace(Expr.Text) || DirectoryActive;
    private string sponsorTerm="",committeeTerm="";
    private bool DirectoryActive=>sponsorTerm!="" || committeeTerm!="";
    private bool settingChoices;
    private string[] sponsorOptions=[];
    private void ResetDirectoryChoices(ComboBox box){
        if(box==BySponsor)sponsorOptions=[];
        box.ItemsSource=new[]{DirectoryFilter.All};
        box.SelectedIndex=0;
    }
    private void DirectorySelectionChanged(object sender,SelectionChangedEventArgs e){
        if(!settingChoices && IsLoaded && sender is ComboBox box && box.SelectedItem is string choice)
            ApplyDirectory(box,choice);
    }
    private void DirectoryKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter && sender is ComboBox box)ApplyDirectory(box,box.Text);
    }
    private void DirectoryFocusLost(object sender,KeyboardFocusChangedEventArgs e){
        if(IsLoaded && sender is ComboBox box && !box.IsKeyboardFocusWithin)ApplyDirectory(box,box.Text);
    }
    private void ApplyDirectory(ComboBox box,string value){
        bool sponsor=box==BySponsor;
        var term=DirectoryFilter.Term(value,sponsor);
        if((sponsor?sponsorTerm:committeeTerm)==term)return;
        if(sponsor)sponsorTerm=term;else committeeTerm=term;
        if(lists==null)return;
        var key=Choice?.SelectionKey;
        Dashboard();SetFilter(Filter);RestoreSelection(key,Filter);
    }
    private bool DirectoryMatches(BillRow row)=>
        row.FilterSponsors.Contains(sponsorTerm,StringComparison.OrdinalIgnoreCase) &&
        row.FilterCommittees.Contains(committeeTerm,StringComparison.OrdinalIgnoreCase);
    internal static string[] SponsorSuggestions(string[] options,string text)
    {
        var words=text.Split([' ', ','],StringSplitOptions.RemoveEmptyEntries);
        if(words.Length==0 || text.Trim().Equals(DirectoryFilter.All,StringComparison.OrdinalIgnoreCase))
            return [DirectoryFilter.All,..options];
        return options.Where(label=>words.All(word=>label.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    private void SponsorTextChanged(object sender,TextChangedEventArgs e)
    {
        if(settingChoices || e.OriginalSource is not TextBox editor || !editor.IsKeyboardFocused)return;
        var text=editor.Text;
        // Let ComboBox finish updating its selection before changing its item source.
        Dispatcher.BeginInvoke(new Action(()=>{
            if(!editor.IsKeyboardFocused || editor.Text!=text || Equals(BySponsor.SelectedItem,text))return;
            var start=editor.SelectionStart;
            var length=editor.SelectionLength;
            BySponsor.IsDropDownOpen=true;
            ShowSponsorSuggestions(text,start,length);
        }));
    }

    private void ShowSponsorSuggestions(string text,int start,int length)
    {
        settingChoices=true;
        try{
            var choices=SponsorSuggestions(sponsorOptions,text);
            if(!BySponsor.Items.Cast<string>().SequenceEqual(choices))BySponsor.ItemsSource=choices;
            BySponsor.Text=text;
            if(BySponsor.Template.FindName("PART_EditableTextBox",BySponsor) is TextBox editor)
                editor.Select(start,length);
        }finally{settingChoices=false;}
    }

    private readonly HashSet<(string Period,string Field)> loadingOptions=[];
    private async void FilterOpened(object sender,EventArgs e)
    {
        var box=(ComboBox)sender;
        if(Biennium.SelectedItem is not string period)return;
        bool sponsor=box==BySponsor;
        if(sponsor && sponsorOptions.Length>0)
        {
            // Reopening after committing a sponsor should offer the whole roster.
            var selected=box.Text;
            if(selected==DirectoryFilter.All || Equals(box.SelectedItem,selected)){
                settingChoices=true;
                try{box.ItemsSource=new[]{DirectoryFilter.All}.Concat(sponsorOptions).ToArray();box.SelectedItem=selected;}
                finally{settingChoices=false;}
            }
            return;
        }
        if(!sponsor && box.Items.Count>1)return;
        if(!sponsor && box.Items.Count==0){var text=box.Text;box.ItemsSource=new[]{DirectoryFilter.All};box.Text=text;}
        string field=box==BySponsor?"sponsor":"committee";
        if(!loadingOptions.Add((period,field)))return;
        try
        {
            var options=await feed.FilterOptions(period,field,journal,CancellationToken.None);
            if(Equals(Biennium.SelectedItem,period))
            {
                var typed=box.Text;
                if(sponsor){
                    sponsorOptions=options;
                    var editor=box.Template.FindName("PART_EditableTextBox",box) as TextBox;
                    ShowSponsorSuggestions(typed,editor?.SelectionStart??typed.Length,editor?.SelectionLength??0);
                }else{
                    settingChoices=true;
                    try{
                        box.ItemsSource=new[]{DirectoryFilter.All}.Concat(options).ToArray();
                        box.Text=typed;
                    }finally{settingChoices=false;}
                }
                if(options.Length==0)Status.Text="No "+field+" options available. You can still type a filter.";
            }
        }
        catch(Exception ex){if(IsVisible)Status.Text=ex.Message;}
        finally{loadingOptions.Remove((period,field));}
    }
    private async void RefineClick(object sender,RoutedEventArgs e)=>await Work(Refine);
    private async void ExpressionKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter){e.Handled=true;await Work(Refine);}
    }
    private async Task Refine(CancellationToken ct){
        var search=new DisplayedSearch(Expr.Text,Part.SelectedIndex,"","",AlteredOnly.IsChecked==true);
        // Reset before the zero-row guard. An empty grid may itself be the result of a refinement.
        if(search.RestoresOriginal(expressionApplied))RestoreOriginalRows();
        if(search.IsEmpty)return;
        var visible=Results.Items.OfType<BillRow>().ToArray();
        if(visible.Length==0){Status.Text="No displayed bills. Clear Advanced or load a search set first.";return;}
        var key=Choice?.SelectionKey;
        var filter=Filter;
        Status.Text=$"Searching {visible.Length} displayed bills…";
        var matches=await Task.Run(async ()=>{
            var ids=new HashSet<string>();
            foreach(var r in visible){
                ct.ThrowIfCancellationRequested();
                if(await search.MatchesAsync(texts,r.Document,"","",ct))ids.Add(ScoreStore.Key(r.Document));
            }
            return ids;
        },ct);
        ct.ThrowIfCancellationRequested();
        if(narrowed==null){initialFilter=filter;initialSelection=key??"";}
        expressionApplied=search.HasExpression;
        narrowed=matches;Dashboard();RestoreSelection(key,filter);
        Status.Text=$"{Results.Items.Count} of {visible.Length} displayed bills • Clear Advanced to restore the original list.";
    }
    private void ClearAdvancedClick(object sender,RoutedEventArgs e){if(active==null)ClearAdvanced();}
    private void ClearAdvanced(){
        bool hadDirectory=DirectoryActive;
        sponsorTerm=committeeTerm="";
        Expr.Clear();BySponsor.Text=ByCommittee.Text=DirectoryFilter.All;Part.SelectedIndex=0;
        if(hadDirectory && lists!=null){Dashboard();SetFilter(Filter);}
        RestoreOriginalRows();
    }
    private void RestoreOriginalRows(){
        expressionApplied=false;
        if(narrowed==null){Status.Text=$"{Results.Items.Count} displayed bills";return;}
        narrowed=null;Dashboard();SetFilter(initialFilter);RestoreSelection(initialSelection,initialFilter);
        Status.Text=$"{Results.Items.Count} displayed bills • Advanced search cleared.";
    }
    private void BillDoubleClick(object sender,MouseButtonEventArgs e){
        if(e.ChangedButton!=MouseButton.Left || e.OriginalSource is not DependencyObject source)return;
        if(ItemsControl.ContainerFromElement(Results,source) is DataGridRow{Item:BillRow r}){
            e.Handled=true;Go(Civic.BillUrl(r.Document));
        }
    }
    private async void ShowNotes(BillRow row){
        var doc=row.Document;
        var box=new TextBox{Text="Loading saved reviews…",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(16)};
        var win=new Window{Owner=this,Title=$"{doc.BillId} • {doc.Biennium} • All notes",Content=box,Width=780,Height=650,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        win.Show();
        try{
            var notes=new StringBuilder().AppendLine($"Shared note    {row.Note}").AppendLine($"Reviewer effect    {row.HumanEffect??"Use AI assessment"}")
                .AppendLine($"Public review    {row.TaskInfo.Public}").AppendLine($"Private review    {row.TaskInfo.Private}");
            var history=await Task.Run(()=>scoring.Scores.History(doc));
            notes.AppendLine().AppendLine($"{history.Count} AI assessments across versions and sets");
            foreach(var report in history){
                var a=report.Assessment;
                notes.AppendLine().AppendLine(new string('─',55))
                    .AppendLine($"{report.SearchSet??"Earlier review • set unknown"}  •  {report.Created.ToLocalTime():g}  •  {report.Model}")
                    .AppendLine($"{report.Document.VersionLabel}  •  {report.Document.Modified}")
                    .AppendLine($"AI   {a.Score}/100  •  {a.Direction}  •  {a.Confidence}").AppendLine(a.Rationale);
                foreach(var section in a.Sections??[])notes.AppendLine(section.Key+" — "+section.Value);
                foreach(var quote in a.Evidence??[])notes.AppendLine("“"+quote+"”");
            }
            box.Text=notes.ToString();
        }catch(Exception ex){box.Text=ex.Message;}
    }
}
