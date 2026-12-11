using System.IO;
using WALeg.Desktop;
using WALeg.Review;
using Xunit;

namespace WALeg.Tests;

public sealed class DeskTests : IDisposable
{
    readonly string folder=Directory.CreateTempSubdirectory("wal-test-").FullName;
    public void Dispose()=>Directory.Delete(folder,true);
    static BillRow Row(string number="1001",string period="2027-28",string note="")=>
        new(new Result(new(period,"HB "+number,number,"Original Bill","https://lawfilesext.leg.wa.gov/"+number+".htm","1"),
            "Review "+number,[new Hit("tax","matching paragraph "+number)],[],note));
    static Report Score(BillRow row)=>new(row.Document,"PRIVATE PROMPT","fixture",DateTimeOffset.UnixEpoch,
        new Assessment(94,"Beneficial","Reason <test>",["Quote & quote"],"High",new(){{"Impact","Section <4>"}}));

    [Fact]
    public void SelectionSurvivesSubscriptionsScoringNotesAndClearing(){
        var row=Row();var other=Row("1002");
        var selected=new HashSet<BillRow>{row};
        var changed=new List<string?>();
        row.PropertyChanged+=(_,e)=>changed.Add(e.PropertyName);
        Assert.Contains(row,selected);
        row.Display(Score(row));
        Assert.Contains(row,selected);
        Assert.Equal(94,row.Score);Assert.Equal("Beneficial",row.Effect);
        row.TaskInfo=new(Private:"internal",Public:"shared",Stage:"Complete");
        row.Change="Updated";row.Stale=true;row.Highlights="alert";row.Watched=true;row.Hidden=true;
        Assert.True(selected.Remove(row));
        selected.Add(other);row.Display(null);
        Assert.True(selected.Remove(other));Assert.Null(row.Score);
        Assert.Equal("matching paragraph 1001",row.Hits.Single().Excerpt);
        foreach(var property in new[]{"Score","Confidence","Effect","Change","TaskInfo","Urgency","Next"})Assert.Contains(property,changed);
    }

    [Fact]
    public void NoteRefreshReselectsBillEvenAfterSorting(){
        var old=Row("1480");var updated=Row("1480",note:"Important");
        var restored=BillRow.Restore([Row(),Row("1480","2025-26"),updated],old.SelectionKey);
        Assert.Same(updated,restored);Assert.Equal("Important",restored!.Note);
        Assert.Contains("1480",restored.Hits.Single().Excerpt);
    }
    [Fact]
    public void RemovedBillFallsBackToFirstVisibleOrNone(){
        var next=Row("1999");Assert.Same(next,BillRow.Restore([next],Row().SelectionKey));
        Assert.Null(BillRow.Restore([],Row().SelectionKey));
    }
    [Theory]
    [InlineData(true,3)]
    [InlineData(false,1)]
    public void ExportScopePreservesVisibleOrderAndIncludesUnannotatedBills(bool all,int expected){
        var rows=new[]{Row(),Row("1002",note:"My note"),Row("1003")};
        var result=BillRow.ExportRows(rows,[rows[1]],all);
        Assert.Equal(expected,result.Length);Assert.Same(rows[1],result[0]);
        var index=File.ReadAllText(BillHtmlExport.Write(folder,result,"test"));
        Assert.Contains("My note",index);Assert.Equal(all,index.Contains("1003.html"));
    }
    [Fact]
    public void EmptyDashboardStillAllowsAllSearchResults(){
        Assert.Single(BillRow.ExportRows([Row()],[],true));
        Assert.Empty(BillRow.ExportRows([Row()],[],false));
    }
    [Fact]
    public void ExportMatchesRevisionAndEscapesAIOutput(){
        var a=Row();var b=Row("1002");var score=Score(a);
        var indexPath=BillHtmlExport.Write(folder,[a,b],"set",new Dictionary<string,Report>{{ScoreStore.Key(a.Document),score}});
        var index=File.ReadAllText(indexPath);
        var details=File.ReadAllText(Path.Combine(Path.GetDirectoryName(indexPath)!,"2027-28-1001.html"));
        foreach(var html in new[]{index,details}){
            Assert.Contains("94/100",html);Assert.Contains("Beneficial",html);Assert.Contains("High",html);
            Assert.Contains("Reason &lt;test&gt;",html);Assert.DoesNotContain(score.Prompt,html);
        }
        Assert.Contains("Section &lt;4&gt;",details);Assert.Contains("Quote &amp; quote",details);
        Assert.Contains("matching paragraph 1001",details);
        Assert.DoesNotContain("94/100",File.ReadAllText(Path.Combine(Path.GetDirectoryName(indexPath)!,"2027-28-1002.html")));
        Assert.Contains("1002.html",index);
    }
    [Theory]
    [InlineData("2025-26","1")]
    [InlineData("2027-28","2")]
    public void NoStaleReview(string period,string modified){
        var a=Row();var report=Score(a);
        var key=ScoreStore.Key(a.Document with{Biennium=period,Modified=modified});
        var path=BillHtmlExport.Write(folder,[a],"test",new Dictionary<string,Report>{{key,report}});
        Assert.DoesNotContain("94/100",File.ReadAllText(path));
    }
    [Fact]
    public void NoReviewDoesNotRemoveRows(){
        var page=BillHtmlExport.Write(folder,[Row(),Row("1002")],"Test");
        var html=File.ReadAllText(page);
        Assert.Contains("1001.html",html);Assert.Contains("1002.html",html);Assert.DoesNotContain("AI review",html);
    }
    [Theory]
    [InlineData("law AND tax","a law on tax",true)]
    [InlineData("regulat* NOT fee","regulations on fee",false)]
    [InlineData("a NEAR/2 b","b x y a",true)]
    [InlineData("tax","taxation",false)]
    public void AdvancedSearch(string expression,string body,bool found)=>Assert.Equal(found,new ExpressionFilter(expression).Matches(body));
    [Theory]
    [InlineData(0.1,false)]
    [InlineData(0.10001,true)]
    [InlineData(0.09,false)]
    public void CostThreshold(double estimate,bool warning)=>Assert.Equal(warning,ScoringCost.Warning((decimal)estimate)!=null);
    [Theory]
    [InlineData(true,true)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(false,false)]
    public void ShareOnlyApprovedNotes(bool shared,bool published){
        var row=Row(note:"original annotation");
        row.TaskInfo=new(Private:"secret",Public:"published opinion");
        var result=row.PublicResult([published,true,true,true,true,true,true,shared]);
        Assert.Equal(shared,result.Note.Contains("original annotation"));
        Assert.Equal(published,result.Note.Contains("published opinion"));
        Assert.DoesNotContain("secret",result.Note);
        Assert.Single(result.Hits);
    }
#if WINDOWS
    [Fact]
    public void SponsorSuggestionsNarrowAndExpandFromTheEntireDirectory(){
        string[] options=["Abbarno, Peter (R)","Berry, Liz (D)","De La Cruz, Ana (D)"];
        Assert.Equal(new[]{options[1]},MainWindow.SponsorSuggestions(options,"err"));
        Assert.Equal(new[]{options[2]},MainWindow.SponsorSuggestions(options,"ANA cruz"));
        Assert.Equal(new[]{options[0],options[1],options[2]},MainWindow.SponsorSuggestions(options,"r"));
        Assert.Empty(MainWindow.SponsorSuggestions(options,"missing"));
        Assert.Equal(new[]{"ALL"}.Concat(options).ToArray(),MainWindow.SponsorSuggestions(options,""));
        Assert.Equal(MainWindow.SponsorSuggestions(options,""),MainWindow.SponsorSuggestions(options,"ALL"));
    }

    [Fact]
    public void GridOrderSurvivesRestartWithHiddenAndNewColumns(){
        Exception? failure=null;
        var thread=new Thread(()=>{
            try{
                System.Windows.Controls.DataGrid Grid(params string[] headers){
                    var grid=new System.Windows.Controls.DataGrid();
                    foreach(var h in headers)grid.Columns.Add(new System.Windows.Controls.DataGridTextColumn{Header=h});
                    return grid;
                }
                var grid=Grid("Bill","Score","Sponsor");
                grid.Columns[2].DisplayIndex=0;
                var book=new ListSettings("Test",[new("Test",[],[],[])],"Prompt","Model"){
                    SchemaVersion=11, HiddenGridColumns=["Score"], GridColumnOrder=MainWindow.ColumnOrder(grid)};
                var file=Path.Combine(folder,"profile.json");
                File.WriteAllText(file,"{}");
                book.Save(file,"{}");
                var saved=ListSettings.Parse(File.ReadAllText(file));
                var reopened=Grid("Bill","Score","Sponsor","New");
                MainWindow.ApplyGridLayout(reopened,saved with{GridColumnOrder=[..saved.GridColumnOrder,"Missing","Sponsor"]});
                Assert.Equal(new[]{"Sponsor","Bill","Score","New"},MainWindow.ColumnOrder(reopened));
                Assert.Equal(System.Windows.Visibility.Collapsed,reopened.Columns[1].Visibility);
                MainWindow.ApplyGridLayout(reopened,saved with{GridColumnOrder=[]});
                Assert.Equal(new[]{"Bill","Score","Sponsor","New"},MainWindow.ColumnOrder(reopened));
            }catch(Exception ex){failure=ex;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void CopyReadsNestedAndEmptyGridCellsOutsideViewport(){
        Exception? failure=null;
        var thread=new Thread(()=>{
            try{
                System.Windows.Controls.DataGridTextColumn Column(string path)=>new(){Binding=new System.Windows.Data.Binding(path)};
                var text=MainWindow.FormatGridRows([Row("1020"),Row(note:"Review\nsoon")],
                    [Column("Document.BillId"),Column("Score"),Column("Note")]);
                Assert.Equal("HB 1020\t\t\r\nHB 1001\t\tReview soon",text);
            }catch(Exception ex){failure=ex;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void DataGridCanSelectOtherBillAfterReview(){
        Exception? failure=null;
        var thread=new Thread(()=>{
            try{
                var first=Row();var second=Row("1020");
                var grid=new System.Windows.Controls.DataGrid{ItemsSource=new[]{first,second},IsReadOnly=true,
                    SelectionMode=System.Windows.Controls.DataGridSelectionMode.Single};
                var details=new System.Windows.Controls.TextBox();
                grid.SelectionChanged+=(_,_)=>details.Text=(grid.SelectedItem as BillRow)?.Hits.Single().Excerpt??"";
                grid.SelectedItem=first;
                first.Display(Score(first));first.TaskInfo=new(Public:"note");
                grid.Items.Refresh();grid.SelectedItem=second;
                Assert.Equal("matching paragraph 1020",details.Text);
                grid.SelectedItem=first;Assert.Equal("matching paragraph 1001",details.Text);
            }catch(Exception ex){failure=ex;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
#endif
}
