using System.IO;
using WALeg.Review;
using WALeg.Desktop;
using Xunit;

namespace WALeg.Tests;

public class BillReadingTests
{
    [Theory]
    [InlineData("",false,"",true,true)]
    [InlineData("   ",true,"",true,true)]
    [InlineData("tax",true,"",false,false)]
    [InlineData("",true,"Berry",true,false)]
    [InlineData("",false,"Berry",false,false)]
    public void ClearingExpressionRestoresBeforeApplyingRemainingFilters(string text,bool previous,string sponsor,bool restore,bool empty){
        var search=new DisplayedSearch(text,0,sponsor,"");
        Assert.Equal(restore,search.RestoresOriginal(previous));
        Assert.Equal(empty,search.IsEmpty);
    }
    [Theory]
    [InlineData("Ana De La Cruz","De La Cruz","Democrat","De La Cruz, Ana (D)")]
    [InlineData("Peter Abbarno","Abbarno","R","Abbarno, Peter (R)")]
    [InlineData("Jean Smith-Jones","Smith-Jones","Independent","Smith-Jones, Jean (i)")]
    public void DirectoryLabelMatchesStoredSponsorName(string name,string last,string party,string label){
        var member=new Person("1",name,"House",party,"1","",LastName:last);
        Assert.Equal(label,DirectoryFilter.SponsorLabel(member));
        Assert.Equal(name,DirectoryFilter.Term(label,true));
        Assert.Equal("",DirectoryFilter.Term(" ALL ",true));
        Assert.Equal("",DirectoryFilter.Term("ALL",false));
        Assert.Equal("Health (Joint)",DirectoryFilter.Term("Health (Joint)",false));
    }
    static readonly Person[] Members=[
        new("1","Peter Abbarno","House","R","20",""),
        new("2","Liz Berry","House","D","36",""),
        new("3","Alex Berry","Senate","R","17","")];
    [Theory]
    [InlineData("ByRepresentatives Berry and Abbarno","DR","Berry (D) LD 36, Abbarno (R) LD 20")]
    [InlineData("By Representative Abbarno","R","Abbarno (R) LD 20")]
    [InlineData("By Senator Berry","R","Berry (R) LD 17")]
    [InlineData("By House Committee (originally sponsored by Representatives Berry)","D","Berry (D) LD 36")]
    [InlineData("By Representatives Berry and Unknown","D—","Unknown")]
    [InlineData("By House Committee","—","")]
    public void SponsorParty(string header,string party,string name){
        var info=new SponsorIndex(Members).Describe(header+"\nRead first time","1001");
        Assert.Equal(party,info.Party);
        Assert.Contains(name,info.Line);
        Assert.Equal("Harvest berry crops",SponsorIndex.Annotate("Harvest berry crops",info.Line));
    }
    [Theory]
    [InlineData("Scott, S and Scott, J","DD","Scott, S (D) LD 43, Scott, J (D) LD 37")]
    [InlineData("Scott, S., Scott, J., and Abbarno","DDR","Scott, S (D) LD 43, Scott, J (D) LD 37, Abbarno (R) LD 20")]
    [InlineData("Scott, J","D","Scott, J (D) LD 37")]
    [InlineData("Scott, X and Scott, J","—D","Scott, X, Scott, J (D) LD 37")]
    public void HouseBill1000SponsorInitials(string byline,string party,string labels){
        Person[] roster=[..Members,
            new("35430","Shaun Scott","House","D","43",""),
            new("36553","Jaelynn Scott","House","D","37","")];
        var info=new SponsorIndex(roster).Describe("ByRepresentatives "+byline+"\nPrefiled 12/07/26.","1000");
        Assert.Equal(party,info.Party);
        Assert.Equal("Representatives "+labels,info.Line);
    }
    [Fact]
    public void ShortSponsorNamesTrackBylineOrderAndPreserveRepeatedSurnames(){
        Person[] roster=[new("4","Shaun Scott","House","D","43",""),
            new("5","Jaelynn Scott","House","D","37",""),new("6","Les Smith-Jones","House","Independent","1",""),Members[0]];
        var index=new SponsorIndex(roster,new(){["1000"]=roster.Reverse().ToArray()});
        var listed=index.Describe("By Representatives Scott, S, Smith-Jones, Abbarno, and Scott, J","1000");
        Assert.Equal(new[]{"Shaun Scott","Les Smith-Jones","Peter Abbarno","Jaelynn Scott"},listed.FullNames);
        Assert.Equal("DiRD",listed.Party);
        Assert.Equal("Scott (D), Smith-Jones (i), Abbarno (R), Scott (D)",listed.ShortLine);
        var cached=index.Describe("Committee bill","1000");
        Assert.Equal("RiDD",cached.Party);
        Assert.Equal("Abbarno (R), Smith-Jones (i), Scott (D), Scott (D)",cached.ShortLine);
    }
    [Fact]
    public void ConflictingNamesRequireOfficialIds(){
        Person[] roster=[..Members,new("4","Lee Berry","House","R","6","")];
        Assert.Equal("—",new SponsorIndex(roster).Describe("By Representative Berry","1001").Party);
        var index=new SponsorIndex(roster,new(){["1001"]=[Members[1] with{Party="",District=""}]});
        var info=index.Describe("By Representative Berry","1001");
        Assert.Equal("D",info.Party);
        Assert.Equal("Representative Berry (D) LD 36",SponsorIndex.Annotate("Representative Berry",info.Line));
    }
    const string Html="""
        <div>Title ignored</div>
        <div><!-- field: BeginningSection --><span style="text-decoration:underline;">NEW SECTION.</span> Sec. 1. First clause</div>
        <div>Entirely new paragraph</div>
        <div><!-- field: BeginningSection -->Sec. 2. Existing law with <u>higher rate</u> and <del>lower rate</del></div>
        """;
    [Fact]
    public void SectionsStopAtNextAmendment(){
        var all=BillReading.Changes(Html);
        Assert.Contains("Entirely new paragraph",all);Assert.Contains("First clause",all);
        Assert.Contains("higher rate",all);Assert.Contains("lower rate",all);
        Assert.DoesNotContain("Title ignored",all);Assert.DoesNotContain("Existing law",all);
        Assert.DoesNotContain("lower rate",BillReading.Changes(Html,1));
        Assert.Equal("lower rate",BillReading.Changes(Html,2));
        Assert.Empty(BillReading.Changes("<div>Unchanged</div>"));
    }
    [Fact]
    public async Task DisplayedSearchReadsOnlyTheProvidedDocument(){
        string dir=Directory.CreateTempSubdirectory().FullName;
        try{
            using var http=new System.Net.Http.HttpClient();
            var texts=new BillText(http,dir,dir);
            var doc=new Document("2025-26","HB 1001","1001","Original Bill","","","123T456Z-12345678");
            Directory.CreateDirectory(Path.GetDirectoryName(texts.SnapshotFile(doc,"bill.html"))!);
            File.WriteAllText(texts.SnapshotFile(doc,"bill.html"),Html);
            File.WriteAllText(texts.SnapshotFile(doc,"bill.txt"),BillText.Extract(Html));
            Task<bool> Match(string term,bool changed)=>new DisplayedSearch(term,0,"Berry","budget",changed)
                .MatchesAsync(texts,doc,"Rep. Berry","Budget",default);
            Assert.True(await Match("Existing",false));Assert.False(await Match("Existing",true));
            Assert.True(await Match("paragraph AND higher",true));
        }finally{Directory.Delete(dir,true);}
    }
    [Fact]
    public void OverrideIsSharedWithinPeriodAndCanRevert(){
        var profile=new ListSettings("A",[new("A",[],[],[]),new("B",[],[],[])],"review","test")
            .At("2025-26").WithEffect("HB 1001","Mixed");
        Assert.Equal("Mixed",profile.For("B").Effects["1001"]);
        var next=profile.At("2027-28");
        Assert.Empty(next.Effects);Assert.Equal("Mixed",next.At("2025-26").Effects["1001"]);
        Assert.Empty(profile.WithEffect("1001",null).Effects);
        Assert.Throws<ArgumentException>(()=>profile.WithEffect("1001","Other"));
        var doc=new Document("2025-26","HB 1001","1001","Original Bill","","");
        var row=new BillRow(new Result(doc,"",[],[]){HumanEffect="Mixed"});
        row.Display(new(doc,"","",DateTimeOffset.Now,new(68,"Beneficial","Reason",[])));
        Assert.Equal("Mixed",row.Effect);Assert.Equal(68,row.Score);Assert.Equal("Beneficial",row.Review!.Assessment.Direction);
    }
}
