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
    private bool HasAdvanced=>Part.SelectedIndex>0 || new[]{Expr.Text,BySponsor.Text,ByCommittee.Text}.Any(x=>!string.IsNullOrWhiteSpace(x));
    private readonly HashSet<(string Period,string Field)> loadingOptions=[];
    private async void FilterOpened(object sender,EventArgs e)
    {
        var box=(ComboBox)sender;
        if(Biennium.SelectedItem is not string period || box.Items.Count>0)return;
        string field=box==BySponsor?"sponsor":"committee";
        if(!loadingOptions.Add((period,field)))return;
        try
        {
            var options=await feed.FilterOptions(period,field,journal,CancellationToken.None);
            if(Equals(Biennium.SelectedItem,period))
            {
                var typed=box.Text;
                box.ItemsSource=options;
                box.Text=typed;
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
        var search=new DisplayedSearch(Expr.Text,Part.SelectedIndex,BySponsor.Text,ByCommittee.Text,AlteredOnly.IsChecked==true);
        // Reset before the zero-row guard. An empty grid may itself be the result of a refinement.
        if(search.RestoresOriginal(expressionApplied))RestoreOriginalRows();
        if(search.IsEmpty)return;
        var visible=Results.Items.OfType<BillRow>().ToArray();
        if(visible.Length==0){Status.Text="No displayed bills. Clear Advanced or load a search set first.";return;}
        var key=Choice?.SelectionKey;
        var filter=Filter;
        var directory=journal.Read<Person>(Period+"/people");
        var co=journal.Read<Person[]>(Period+"/sponsors");
        Status.Text=$"Searching {visible.Length} displayed bills…";
        var matches=await Task.Run(async ()=>{
            var ids=new HashSet<string>();
            foreach(var r in visible){
                ct.ThrowIfCancellationRequested();
                var sponsors=string.Join(" ",r.SponsorNames)+" "+r.SponsorLine+" "+r.Move.Sponsor+" "+directory.GetValueOrDefault(r.Move.SponsorId)?.Name+" "+string.Join(" ",(co.GetValueOrDefault(r.Number)??[]).Select(x=>x.Name));
                var committees=r.Move.Status+" "+r.Move.History+" "+string.Join(" ",r.Hearings.Select(h=>h.Committee));
                if(await search.MatchesAsync(texts,r.Document,sponsors,committees,ct))ids.Add(ScoreStore.Key(r.Document));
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
        Expr.Clear();BySponsor.SelectedIndex=ByCommittee.SelectedIndex=-1;BySponsor.Text=ByCommittee.Text="";Part.SelectedIndex=0;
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
