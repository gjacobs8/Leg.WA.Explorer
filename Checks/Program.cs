using System.Net;
using System.Text;
using WALeg.Review;
using Washington.Legislature;

var tmp = Path.Combine(Path.GetTempPath(),"waleg-check-"+Guid.NewGuid());
var now = new DateOnly(2025,1,20);
var s = new Settings(["Tax fee"],["HB 1234"],"Focus on municipal costs.","test-model");
using var fake = new Fixture();
using var http = new HttpClient(fake);
var text = new BillText(http,Path.Combine(tmp,"text"),Path.Combine(tmp,"Bills"));
var api = new LegislatureClient(http);
var review = new Reviewer(api,text);
async Task<List<Update>> Run(string mode, Settings profile, string biennium="2025-26")
{
    var updates = new List<Update>();
    await foreach (var e in review.RunAsync(new(mode,biennium,now,1),profile)) updates.Add(e);
    return updates;
}
try
{
    Check(Settings.Biennia(new(2026,11,30))[0]=="2025-26","before prefiling rollover");
    var periods=Settings.Biennia(new(2026,12,1));
    Check(periods[0]=="2027-28" && periods[1]=="2025-26" && periods[^1]=="1991-92","biennium choices");
    Check(Settings.Biennia(new(2027,1,1))[0]==periods[0],"biennium across January");
    Check((await Run("hearings",s,"2023-24")).All(u=>u.Result==null),"hearing biennium filter");
    foreach (var mode in new[]{"all","hearings"})
    {
        var r = await Run(mode,s);
        var match = r.Single(u=>u.Kind=="match").Result!;
        Check(match.Document.BillId=="HB 1386" && match.Hits.Single().Term=="Tax fee","body match");
        Check(match.Title=="municipal tax rates","wrapped act title");
        if(mode=="hearings") Check(match.Hearings.Single().Committee=="House Finance","public agenda");
        Check(r.Last().Message.Contains("0 retrieval issues"),"no retrieval errors");
    }
    Check((await Run("executive",s)).Any(x=>x.Result?.Hearings.Any(h=>h.Kind=="Executive")==true),"executive scope");
    Check(fake.TextCalls==1,"persistent version cache");
    Check(new TermMatcher(["tax"]).Find("syntax taxation").Count==0,"whole terms");
    Check((await Run("all",s with{Blacklist=["1386","1234"]})).All(u=>u.Kind!="match"),"exclusions");
    var doc=new Document("2025-26","HB 1386","1386","Original Bill",Fixture.Url,"1");
    var scoring=new Scoring(http,text);
    Check(ScoringCost.Warning(.10m)==null && ScoringCost.Warning(.100001m)!=null && ScoringCost.Warning(null)!=null,"strict warning boundary and unknown price");
    Check(ScoringCost.LunaCost(272000)==.029248m && ScoringCost.LunaCost(272001)==.0574722m,"short and long pricing");
    var costProfile=s with{Model="gpt-6-luna"};
    var one=await scoring.EstimateAsync([doc],costProfile,default);
    var many=await scoring.EstimateAsync(Enumerable.Repeat(doc,50),costProfile,default);
    Check(one>0 && ScoringCost.Warning(one)==null && many==50*one && ScoringCost.Warning(many)!=null && fake.ScoreCalls==0,"local cost check before sending");
    var score=await scoring.ScoreAsync(doc,s,"fixture-key",default);
    Check(score.Assessment.Score==86 && fake.ScoreCalls==1,"structured score");
    var store=new ScoreStore(text.ArchiveRoot);
    var savedScores=store.Load(doc.Biennium,s);
    var restoredScore=savedScores[ScoreStore.Key(doc)].Assessment;
    Check(restoredScore.Direction=="Beneficial" && restoredScore.Score==86 && restoredScore.Evidence.Single()=="A TAX fee applies." && restoredScore.Rationale=="Cost impact","reopen assessment");
    var topic=s with{SetName="County"};
    Check(store.Load(doc.Biennium,topic).Count==0,"same prompt cannot reuse another set's assessment");
    await scoring.ScoreAsync(doc,topic,"fixture-key",default);
    var repeatScore=await scoring.ScoreAsync(doc,topic,"fixture-key",default);
    Check(store.History(doc).Count(x=>x.SearchSet=="County")==2 && store.Load(doc.Biennium,topic).Single().Value.Created==repeatScore.Created,"append repeated reviews while displaying latest");
    Check(store.History(doc with{Biennium="2023-24"}).Count==0,"history cannot cross periods");
    var changedDoc=doc with{Modified="2"};
    Result Row(Document d)=>new(d,"",[],[]);
    Check(ScoreStore.Pending([Row(doc),Row(doc with{BillId="HB 1234"}),Row(changedDoc),Row(changedDoc)],s,savedScores).Single().Document==changedDoc,"skip ignored, saved and duplicate bills");
    Check(store.Load(doc.Biennium,s with{Prompt="other"}).Count==0 && store.Load(doc.Biennium,s with{Model="other"}).Count==0,"separate prompts and models");
    await api.GetLegislativeStatusChangesByBillIdAsync("2025-26","SHB 1386","2025-01-01","2025-02-01");
    using var defaultsStream=typeof(ListSettings).Assembly.GetManifestResourceStream("WALeg.defaults.json")!;
    var defaults=System.Text.Json.JsonSerializer.Deserialize<ListSettings>(defaultsStream,Settings.Json)!;
    Check(defaults.ListSets.Select(set=>defaults.For(set.Name).Prompt).Distinct().Count()==24,"24 distinct review prompts");
    var v6=defaults with {SchemaVersion=6,ListSets=defaults.ListSets.Take(7).ToArray(),ActiveSet="Taxes",Notes=new(){["1386"]="Keep"}};
    ListSettings Reload(ListSettings b)=>ListSettings.Parse(System.Text.Json.JsonSerializer.Serialize(b,Settings.Json));
    var v9=defaults with {SchemaVersion=9,ListSets=defaults.ListSets.Where(x=>x.Name!="School Legislation").ToArray(),HiddenGridColumns=["Sponsor","Urgency"]};
    var schoolUpgrade=Reload(v9);
    Check(schoolUpgrade.Find("School Legislation").SearchTerms.Contains("school district") && Reload(schoolUpgrade).ListSets.Count(s=>s.Name=="School Legislation")==1,"school set installed once");
    Check(Reload(schoolUpgrade.At("2027-28")).HiddenGridColumns.SequenceEqual(v9.HiddenGridColumns),"grid preferences survive profile save and period switch");
    var customSchool=v9.WithSet(null,new ListSet("school legislation",["local term"],[],[]){Prompt="My school review"});
    Check(Reload(customSchool).For("school legislation").Prompt=="My school review","preserve custom school set during upgrade");
    var education=new ListSet("Education",["school district","public schools","school board","curriculum","education","student","students","teacher","superintendent"],[],["1200"]){
        Prompt="Compare effects on learners, families, teachers, local boards, funding and accountability.\n\n"+defaults.Prompt};
    var priorSchool=defaults.Find("School Legislation") with{IgnoreList=["1300"]};
    var oldSchoolBook=defaults with{SchemaVersion=10,ActiveSet="Education",ListSets=[education,priorSchool,priorSchool],
        Period="2027-28",Periods=new(){["2025-26"]=new(new(){["1500"]="Local note"},new(){["Education"]=["1500"]},new())}};
    var consolidated=Reload(oldSchoolBook);
    Check(consolidated.ListSets.Length==1 && consolidated.ActiveSet=="School Legislation" &&
        consolidated.For().WatchList.Contains("1200") && consolidated.For().Blacklist.Contains("1300") &&
        consolidated.At("2025-26").For().WatchList.Contains("1500") && consolidated.At("2025-26").Notes["1500"]=="Local note",
        "consolidate overlapping school sets and identical copies across periods");
    Check(Reload(oldSchoolBook with{ListSets=[education with{Prompt="Independent review"},priorSchool]}).ListSets.Length==2 &&
        Reload(oldSchoolBook with{ListSets=[education with{WatchList=["1300"]},priorSchool]}).ListSets.Length==2,
        "preserve customized or conflicting school profiles");
    var migrated=Reload(v6);
    Check(migrated.ListSets.Length==24 && migrated.ActiveSet=="Taxes" && migrated.Notes["1386"]=="Keep" && Reload(migrated).ListSets.Length==24,"add two sets once");
    var customized=Reload(v6.WithSet(null,new ListSet("law offices",["mine"],["1234"],["1235"]){Prompt="My firm"}));
    Check(customized.For("Law Offices").Prompt=="My firm" && customized.ListSets.Length==24 && customized.For("law offices").WatchList.Single()=="1235","keep user set with same name");
    var firmMatcher=new TermMatcher(migrated.For("Law Offices").Whitelist);
    var rightsMatcher=new TermMatcher(migrated.For("Constitutional Review").Whitelist);
    Check(firmMatcher.Find("A law firm must maintain client funds in a trust account.").Count>=3 && firmMatcher.Find("Each employer shall post a notice.").Count>0,"firm and general duties");
    Check(rightsMatcher.Find("HOUSE JOINT RESOLUTION proposing an amendment to the Constitution").Count>=3 && rightsMatcher.Find("The agency may act without a hearing.").Count>0,"direct amendments and indirect risk");
    var previous=defaults with {SchemaVersion=4,Model="gpt-4.1-mini",Notes=new(){["1386"]="Check costs"}};
    var luna=ListSettings.Parse(System.Text.Json.JsonSerializer.Serialize(previous,Settings.Json));
    Check(defaults.Model=="gpt-6-luna" && luna.For().Model==defaults.Model && luna.Notes["1386"]=="Check costs","Luna default and existing profile migration");
    var customModel=previous with{Model="custom-model"};
    Check(ListSettings.Parse(System.Text.Json.JsonSerializer.Serialize(customModel,Settings.Json)).Model=="custom-model","keep custom model");
    await scoring.ScoreAsync(doc,luna.For() with{Prompt=s.Prompt},"fixture-key",default);
    Check(fake.LastModel=="gpt-6-luna","Responses request uses GPT-6 Luna");
    fake.ArchiveMode=true;
    var first=await Run("sync-prefiled",s);
    Check(first.Last().Message.Contains("2 new revisions, 0 retrieval issues"),"sync includes a blocked bill");
    var next=await Run("sync-prefiled",s);
    Check(next.Last().Message.Contains("0 new revisions"),"repeat sync deduplicates");
    fake.NewText=true;
    await Run("sync-prefiled",s);
    fake.Offline=true;
    var both=await Run("prefiled",s with{Whitelist=[]});
    var versions=both.Where(u=>u.Result!=null).Select(u=>u.Result!.Document).ToArray();
    Check(versions.Length==1 && versions.All(d=>d.BillId=="HB 1386"),"two offline revisions with blacklist applied");
    Check(await text.ReadAsync(versions[0],default)!=await text.ReadAsync((await review.Archive.PreviousAsync(versions[0],default))!,default),"old and new texts retained");
    Check(!(await Run("archive",s with{Whitelist=["applies"]})).Any(u=>u.Result!=null),"old-only term excluded before matching");
    Check((await Run("archive",s with{Blacklist=[],Whitelist=[]})).Count(u=>u.Result!=null)==2,"remove exclusion offline");
    Check((await Run("archive",s,"2023-24")).All(u=>u.Result==null),"archive biennium filter");
    Check((await Run("prefiled",s,"2023-24")).All(u=>u.Result==null),"prefiled biennium filter");
    var newDir=Path.Combine(text.ArchiveRoot,"2025-26","1386");
    var oldDir=Path.Combine(text.ArchiveRoot,"1386","2025-26");
    Check(File.Exists(Path.Combine(newDir,versions[0].Revision!,"metadata.json")),"biennium-first archive");
    Directory.CreateDirectory(Path.GetDirectoryName(oldDir)!);
    Directory.Move(newDir,oldDir);
    Check((await Run("archive",s with{Whitelist=[]})).Count(u=>u.Result!=null)==1,"legacy offline reads");
    fake.Offline=false;fake.PrefilingEnded=true;
    await Run("sync-prefiled",s);
    fake.Offline=true;
    Check(!Directory.Exists(oldDir) && Directory.GetDirectories(newDir).Length==2,"migrate both legacy revisions without duplicates");
    Check((await Run("prefiled",s)).All(u=>u.Result==null),"current prefiled membership");
    Check((await Run("archive",s with{Whitelist=[]})).Count(u=>u.Result!=null)==1,"history after introduction");
    fake.Offline=false;
    var full=new List<Update>();
    await foreach(var u in review.Archive.SyncAllAsync("2023-24")) full.Add(u);
    Check(full.Last().Message.Contains("3 bills checked, 3 new revisions, 0 retrieval issues"),"full biennium sync");
    full.Clear();
    await foreach(var u in review.Archive.SyncAllAsync("2023-24")) full.Add(u);
    Check(full.Last().Message.Contains("0 new revisions"),"repeat full sync");
    fake.Offline=true;
    var archive=await Run("archive",s with{Blacklist=[],Whitelist=[]},"2023-24");
    Check(archive.Single(u=>u.Result?.Document.BillId=="SR 8600").Result!.Title=="Senate organized, ready","resolution subject from official filename");
    Check(archive.Count(u=>u.Result!=null)==3 && archive.Any(u=>u.Result?.Document.BillId=="HB 1999"),"offline non-prefiled bill and blacklisted bill");
    Check((await Run("prefiled",s,"2023-24")).All(u=>u.Result==null),"full sync preserves prefiled membership");
    Check((await Run("archive",s with{Whitelist=[]})).Count(u=>u.Result!=null)==1,"other biennium retained");
    using var priorStream=typeof(ListSettings).Assembly.GetManifestResourceStream("WALeg.legacy-prompts.json")!;
    var stock=System.Text.Json.JsonSerializer.Deserialize<string[]>(priorStream)!;
    var older=defaults with {SchemaVersion=3,ListSets=defaults.ListSets.Select(set=>set with {Prompt=set.Name=="Sheriff"?"Custom county review":stock[0]}).ToArray()};
    var upgraded=ListSettings.Parse(System.Text.Json.JsonSerializer.Serialize(older,Settings.Json));
    Check(upgraded.For("Taxes").Prompt==defaults.For("Taxes").Prompt && upgraded.For("Sheriff").Prompt=="Custom county review","upgrade only the old generic rubric");
    var legacy=ListSettings.Parse("""{"whitelist":["Tax fee"],"blacklist":["HB 1234"],"prompt":"Review","model":"test"}""");
    var taxes=legacy.WithSet(null,new("Taxes",["never matches"],[],["HB 1386","1386"]));
    Check(taxes.Find("Default").IgnoreList.SequenceEqual(["1234"]) && taxes.Find("Taxes").WatchList.SequenceEqual(["1386"]),"separate sets and legacy format");
    Check(legacy.Find("Gender").SearchTerms.Contains("gender") && legacy.Find("Sheriff").SearchTerms.Contains("sheriff") && legacy.Find("Firearms / 2A").SearchTerms.Contains("firearms"),"profile topic migration");
    taxes=taxes.WithSet("Taxes",taxes.Find("Taxes").Classify("1386",true) with{Prompt="Focus on taxes"},new Dictionary<string,string>{["1386"]="Good"});
    string listFile=Path.Combine(tmp,"lists.json");
    File.WriteAllText(listFile,"original");
    taxes.Save(listFile,"original");
    var restored=ListSettings.Parse(File.ReadAllText(listFile));
    var edited=Civic.Mark("<p>They <span style='text-decoration:line-through'>may</span> <u>shall</u> act.</p><script>skip</script>");
    Check(edited=="They [DELETED: may] [ADDED: shall] act." && Civic.ChangesOnly(edited,"ADDED")=="shall","markup sent to scoring");
    Check(new ExpressionFilter("tax AND property OR regulat* NOT repeal").Matches("new regulations"),"OR wildcard");
    Check(!new ExpressionFilter("tax AND property OR regulat* NOT repeal").Matches("repeal the regulations"),"NOT");
    Check(new ExpressionFilter("parent NEAR/2 consent").Matches("consent of a parent")&&!new ExpressionFilter("parent NEAR/1 consent").Matches("consent of a parent"),"proximity");
    Check(new ExpressionFilter("\"local government\" AND 42.56").Matches("Local government under 42.56.010"),"phrase and RCW");
    var schedule=new Hearing("2025-01-20T10:00:00","Finance","Room","Test","HB 1386");
    Check(schedule.Deadline(schedule.Start.AddHours(-2))==schedule.Start.AddHours(-1) && schedule.Deadline(schedule.Start)==schedule.Start.AddHours(24) && schedule.Deadline(schedule.Start.AddHours(24))==null,"deadline windows");
    Check(Civic.Calendar(schedule,doc.BillId,Civic.BillUrl(doc)).Contains("DTSTART:20250120T180000Z"),"calendar Pacific to UTC");
    Check(Civic.Urgency([schedule],schedule.Start.AddHours(-2))==100 && Civic.Urgency([],schedule.Start)==0,"urgency without AI");
    var isolated=Reload(restored.At("2025-26").At("2027-28"));
    Check(isolated.Notes.Count==0 && isolated.For().WatchList.Length==0 && isolated.For("Default").Blacklist.Length==0,"period isolation");
    Check(isolated.At("2025-26").For().Notes["1386"]=="Good"&&isolated.At("2025-26").For().WatchList.Contains("1386"),"period round trip");
    var journal=new Journal(tmp);
    using var directoryFixture=new Fixture();
    using var directoryHttp=new HttpClient(directoryFixture);
    var directory=new ActivityFeed(new LegislatureClient(directoryHttp));
    Check((await directory.FilterOptions("2025-26","sponsor",journal,default)).SequenceEqual(new[]{"Abbarno, Peter (R)","Berry, Liz (D)"}),"complete sponsor choices sorted by name");
    Check((await directory.FilterOptions("2025-26","committee",journal,default)).SequenceEqual(new[]{"Finance","House Finance"}),"committee choices include hearing names");
    directoryFixture.DirectoryUnavailable=true;
    Check((await directory.FilterOptions("2025-26","committee",journal,default)).Length==2 &&
        (await directory.FilterOptions("2023-24","committee",journal,default)).Length==0,"offline choices stay in their biennium");
    journal.Put("a","1386",new Assignment(Private:"secret",Public:"share"));
    Check(new Journal(tmp).Read<Assignment>("a")["1386"].Private=="secret"&&journal.Read<Assignment>("b").Count==0,"SQLite isolation and persistence");
    var roll=System.Xml.Linq.XDocument.Parse("<R><RollCall><BillId>HB 1386</BillId><Votes><Vote><MemberId>7</MemberId><VOte>Yea</VOte></Vote></Votes></RollCall></R>");
    Check(ActivityFeed.ParseVotes(roll).Single().Choice=="Yea","roll call wire spelling");
    if(Environment.GetEnvironmentVariable("WALEG_TEST_XML") is string fixture){
        var live=ActivityFeed.ParseActivity(System.Xml.Linq.XDocument.Load(Path.Combine(fixture,"q5")),"2025-26");
        var votes=ActivityFeed.ParseVotes(System.Xml.Linq.XDocument.Load(Path.Combine(fixture,"q0")));
        Check(live["1217"].Sponsor!=""&&live["1217"].Status!=""&&votes.Length>90&&votes.Any(v=>v.Choice=="Yea"),"legislature response samples");
        Console.WriteLine($"Parsed {live.Count} bills and {votes.Length} individual vote records from WA samples.");
    }
    Check(restored.For().Prompt=="Focus on taxes" && restored.For("Default").Prompt=="Review","independent prompts");
    Check(restored.ActiveSet=="Taxes" && restored.For().WatchList.SequenceEqual(["1386"]),"set persistence");
    Check(restored.For("Sheriff").Notes["1386"]=="Good" && !restored.For("Sheriff").WatchList.Contains("1386"),"shared note with independent membership");
    var other=await Run("archive",restored.For("Sheriff") with{Whitelist=[]},"2023-24");
    Check(other.Single(u=>u.Result?.Document.BillId=="HB 1386").Result!.Note=="Good","note follows bill into another set's search");
    var conflicting=ListSettings.Parse("""{"activeSet":"A","model":"m","prompt":"p","listSets":[{"name":"A","searchTerms":[],"ignoreList":[],"watchList":["1386"],"notes":{"1386":"Good"}},{"name":"B","searchTerms":[],"ignoreList":["1386"],"watchList":[],"notes":{"1386":"Bad"}}]}""");
    Check(conflicting.For("A").Notes["1386"]=="A: Good / B: Bad","conflicting legacy notes preserved");
    var cleared=restored.WithSet("Taxes",restored.Find("Taxes"),new Dictionary<string,string>{["1386"]=""});
    Check(!cleared.For("Sheriff").Notes.ContainsKey("1386"),"clearing a note applies across sets");
    var watched=await Run("archive",restored.For(),"2023-24");
    Check(watched.Single(u=>u.Result!=null).Result!.Note=="Good","stored note in search");
    Check(watched.Count(u=>u.Result!=null)==1 && watched.Single(u=>u.Result!=null).Result!.Document.BillId=="HB 1386","watched bills bypass search terms");
    var moved=taxes.Find("Taxes").Classify("SHB 1386",false);
    Check(moved.WatchList.Length==0 && moved.IgnoreList.SequenceEqual(["1386"]),"quick classification moves across lists");
    await foreach(var u in review.RunAsync(new("archive","2023-24",now,Browse:true,WatchOnly:true),restored.For()))
        if(u.Result!=null) Check(u.Result.Document.BillId=="HB 1386","watch-only browsing");
    var exportRows=both.Where(u=>u.Result!=null).Select(u=>u.Result! with{Title="A < B & C"}).ToArray();
    string page=BillHtmlExport.Write(tmp,exportRows,"Taxes");
    string indexHtml=File.ReadAllText(page);
    string detail=File.ReadAllText(Path.Combine(Path.GetDirectoryName(page)!,"2025-26-1386.html"));
    Check(indexHtml.Contains("BillNumber=1386&amp;Year=2025") && indexHtml.Contains("2025-26-1386.html") &&
        detail.Contains("A &lt; B &amp; C") && versions.All(v=>!detail.Contains(v.Revision!)),"HTML index, official link, encoded text and grouped revisions");
    var notedProfile=restored.For("Sheriff") with {Blacklist=["1386"],Whitelist=["never matches"],Notes=new(){["1386"]="Good <proposal> & costs"}};
    string notedPage=await BillHtmlExport.WriteNotedAsync(tmp,review,"2023-24",notedProfile,default);
    var notedList=File.ReadAllText(notedPage);
    Check(notedList.Contains("Good &lt;proposal&gt; &amp; costs") && notedList.Contains("2023-24-1386.html") && !notedList.Contains("1999.html"),"annotated export includes ignored bill across sets and escapes notes");
    var notedDetail=File.ReadAllText(Path.Combine(Path.GetDirectoryName(notedPage)!,"2023-24-1386.html"));
    Check(notedDetail.Contains("Good &lt;proposal&gt; &amp; costs"),"notes on exported detail page");
    Check((doc with{BillId="2SHB 1217",Name="1217-S2",Version="Second Substitute"}).VersionLabel=="2SHB 1217 — Second Substitute (1217-S2)","legislative version identifier and label");
    var annotatedDoc=archive.Single(x=>x.Result?.Document.BillId=="HB 1386").Result!.Document;
    fake.Offline=false;
    await scoring.ScoreAsync(annotatedDoc,s,"fixture-key",default);
    fake.Offline=true;
    var beforeExport=fake.ScoreCalls;
    var reviewedIndex=await BillHtmlExport.WriteNotedAsync(tmp,review,"2023-24",s with{Notes=notedProfile.Notes},default,new Dictionary<string,string>{{"1999","Published feedback"}});
    var reviewedList=File.ReadAllText(reviewedIndex);
    Check(reviewedList.Contains("Published feedback") && reviewedList.Contains("86/100") && reviewedList.Contains("Cost impact") && !reviewedList.Contains("8600.html"),"public and shared notes plus saved review in notes-only index");
    var reviewedDetail=File.ReadAllText(Path.Combine(Path.GetDirectoryName(reviewedIndex)!,"2023-24-1386.html"));
    Check(reviewedDetail.Contains("A TAX fee applies.") && reviewedDetail.Contains("Beneficial") && fake.ScoreCalls==beforeExport,"notes-only saved evidence without API requests");
    var cold=await Run("archive",s with{Whitelist=["Revised tax"]},"2023-24");
    var warm=await Run("archive",s with{Whitelist=["Revised tax"]},"2023-24");
    string Matches(List<Update> events)=>System.Text.Json.JsonSerializer.Serialize(events.Where(u=>u.Result!=null).Select(u=>u.Result));
    Check(cold.Any(u=>u.Result!=null) && Matches(cold)==Matches(warm),"identical cached excerpts");
    var changed=await Run("archive",s with{Whitelist=["Revised tax","absent keyword"],Blacklist=["1386"]},"2023-24");
    Check(changed.All(u=>u.Result?.Document.BillId!="HB 1386"),"cache respects updated filters");
    var dbFile=Path.Combine(text.ArchiveRoot,"search-sqlite","2023-24.sqlite3");
    Check(File.Exists(dbFile),"SQLite archive created");
    File.Move(dbFile,dbFile+".bak");
    Check(Matches(await Run("archive",s with{Whitelist=["Revised tax"]},"2023-24"))==Matches(cold),"offline SQLite migration from the previous archive");
    Check(Matches(await Run("archive",s with{Whitelist=["REVISED TAX"]},"2023-24")).Contains("HB 1386"),"new terms across existing SQLite index");
    fake.Offline=false;
    fake.DenyBillDownloads=true;
    var refreshed=await Run("all",s with{Whitelist=[],Blacklist=[]},"2023-24");
    Check(refreshed.Count(u=>u.Result!=null)==3 && !refreshed.Any(u=>u.Kind=="warning") && fake.DeniedDownloads==0,"online catalog uses archived documents");
    fake.DenyBillDownloads=false;
    var savedDoc=archive.Single(u=>u.Result?.Document.BillId=="HB 1386").Result!.Document;
    string savedText=text.SnapshotFile(savedDoc,"bill.txt");
    string savedHtml=text.SnapshotFile(savedDoc,"bill.html");
    string savedMeta=text.SnapshotFile(savedDoc,"metadata.json");
    string originalText=File.ReadAllText(savedText);
    fake.Offline=true;
    File.Delete(savedText);
    File.Delete(dbFile);
    var healed=await Run("archive",s with{Whitelist=[]},"2023-24");
    Check(!healed.Any(u=>u.Kind=="warning") && File.ReadAllText(savedText)==originalText,"offline index repair from surviving HTML");
    Directory.Delete(Path.GetDirectoryName(savedText)!,true);
    Check(await text.ReadAsync(savedDoc,default)==originalText && File.Exists(savedMeta),"restore text and metadata from SQLite offline");
    fake.Offline=false;
    Check((await text.ReadHtmlAsync(savedDoc,default)).Contains("Revised tax"),"recover official HTML on demand");
    Directory.Delete(Path.GetDirectoryName(savedText)!,true);
    File.Delete(dbFile);
    var downloaded=await Run("archive",s with{Whitelist=[]},"2023-24");
    Check(!downloaded.Any(u=>u.Kind=="warning") && File.ReadAllText(savedText)==originalText && File.Exists(savedHtml) && File.Exists(savedMeta),"restore missing revision folder when indexing");
    File.Delete(savedText);
    var repeat=new List<Update>();
    await foreach(var u in review.Archive.SyncAllAsync("2023-24"))repeat.Add(u);
    Check(repeat.Last().Message.Contains("0 new revisions") && File.Exists(savedText),"sync repairs in place");
    Directory.Delete(Path.GetDirectoryName(savedText)!,true);
    File.Delete(dbFile);
    fake.NewText=false;
    var drift=await Run("archive",s with{Whitelist=[]},"2023-24");
    Check(drift.Any(u=>u.Kind=="warning" && u.Message.Contains("differs")) && !File.Exists(savedText),"reject changed content for historical revision");
    fake.Offline=true;
    var pending=await Run("archive",s with{Whitelist=[]},"2023-24");
    Check(pending.Any(u=>u.Kind=="warning" && u.Message.Contains("retry")),"back off unavailable revision");
    fake.Offline=false;
    fake.NewText=true;
    string promptPath=Path.Combine(tmp,"preferences","prompts.json");
    var prompts=new PromptStore(promptPath);
    prompts.Save("City costs","Check municipal costs.");
    prompts.Save("Local authority","Review local control.");
    prompts.Save("city costs","Check municipal costs and fees.");
    var reopened=new PromptStore(promptPath).Read();
    Check(reopened.Count==2 && reopened["City costs"].EndsWith("and fees."),"saved prompt creation, edit and reload");
    Console.WriteLine("Passed all workflow checks.");
}
finally{if(Directory.Exists(tmp)) Directory.Delete(tmp,true);}
static void Check(bool ok,string label){if(!ok)throw new Exception("Failed "+label);}

sealed class Fixture : HttpMessageHandler
{
    public const string Url="https://lawfilesext.leg.wa.gov/1386.htm";
    public string? LastModel;
    public int TextCalls,ScoreCalls,DeniedDownloads;
    public bool DirectoryUnavailable;
    public bool DenyBillDownloads;
    public bool ArchiveMode,NewText,Offline,PrefilingEnded;
    private bool hearingQuery;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
    {
        if(Offline) throw new Exception("Offline search attempted network access.");
        var url=req.RequestUri!;
        if(url.Host=="lawfilesext.leg.wa.gov"){
            if(DenyBillDownloads){DeniedDownloads++;throw new Exception("Unexpected bill download.");}
            if(url.AbsolutePath.StartsWith("/8600-"))return Ok("<div>SENATE RESOLUTION 8600</div><div>BE IT RESOLVED, That a committee be appointed.</div>");
            if(ArchiveMode && url.AbsolutePath=="/1234.htm")return Ok("<div>Tax fee for archived bill.</div>");
            if(ArchiveMode && NewText)return Ok("<div>Revised tax fee.</div>");
            if(url.ToString()!=Url)throw new Exception("Blacklisted bill was fetched.");
            TextCalls++;return Ok("<div>AN ACT Relating to municipal</div><div>tax rates; amending RCW.</div><div>A TAX <em>fee</em> applies.</div>");
        }
        if(url.Host=="api.openai.com"){
            string input=await req.Content!.ReadAsStringAsync(ct);
            using var payload=System.Text.Json.JsonDocument.Parse(input);
            if(payload.RootElement.GetProperty("max_output_tokens").GetInt32()!=ScoringCost.OutputLimit)throw new Exception("Response budget mismatch");
            LastModel=payload.RootElement.GetProperty("model").GetString();
            if(!(input.Contains("A TAX fee applies.") || input.Contains("Revised tax fee."))||!input.Contains("municipal costs"))throw new Exception("Missing prompt or text");
            ScoreCalls++;return Ok("""{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"{\"score\":86,\"direction\":\"Beneficial\",\"rationale\":\"Cost impact\",\"evidence\":[\"A TAX fee applies.\"]}"}]}]}""");
        }
        string bill="<Legislation><Biennium>2025-26</Biennium><BillNumber>1386</BillNumber></Legislation>";
        string doc=$"<Document><BillId>HB 1386</BillId><Name>1386</Name><HtmUrl>{Url}</HtmUrl><HtmLastModifiedDate>1</HtmLastModifiedDate></Document>";
        string meeting="<Meeting><AgendaId>1</AgendaId><Date>2025-01-20T10:00:00</Date><Committees><Committee><LongName>House Finance</LongName></Committee></Committees></Meeting>";
        string item="<Item><BillId>HB 1386</BillId><Biennium>2025-26</Biennium><HearingType>Public</HearingType></Item>";
        if (url.Segments.Last()=="GetCommitteeMeetings") hearingQuery=true;
        string laterDocument=doc.Replace("<Name>1386</Name>","<Name>1386.PL</Name><HtmCreateDate>2025-02-01T09:00:00</HtmCreateDate>");
        string rows=url.Segments.Last() switch{
            "GetSponsors" or "GetCommittees" when DirectoryUnavailable=>throw new HttpRequestException("Offline"),
            "GetSponsors"=>"<Member><Id>1</Id><FirstName>Peter</FirstName><LastName>Abbarno</LastName><Party>Republican</Party></Member><Member><Id>2</Id><FirstName>Liz</FirstName><LastName>Berry</LastName><Party>D</Party></Member>",
            "GetCommittees"=>"<Committee><Name>Finance</Name><LongName>House Finance</LongName></Committee>",
            "GetPrefiledLegislation" when PrefilingEnded=>"",
            "GetPrefiledLegislation"=>bill+bill.Replace("1386","1234"),
            "GetCommitteeMeetings"=>meeting+meeting.Replace("<AgendaId>1","<Cancelled>true</Cancelled><AgendaId>2"),
            "GetCommitteeMeetingItems" when url.Query=="?agendaId=1"=>item+item.Replace("Public","Executive"),
            "GetAllDocumentsByClass" when ArchiveMode && url.Query.Contains("2023-24")=>doc+doc.Replace("HB 1386","SR 8600").Replace("1386.htm","8600-Senate%20organized,%20ready.htm").Replace(">1386<",">8600<")+doc.Replace("1386","1999"),
            "GetAllDocumentsByClass"=>doc+doc.Replace("1386","1234"),
            "GetDocumentsByClass"=>doc+doc.Replace("1386","1234")+(hearingQuery && !ArchiveMode ? laterDocument : ""),
            "GetLegislativeStatusChangesByBillId" when url.Query.Contains("SHB%201386")=>"",
            _=>throw new Exception("Unexpected "+url)
        };
        return Ok($"<Rows xmlns=\"{LegislatureClient.Namespace}\">{rows}</Rows>");
    }
    private static HttpResponseMessage Ok(string body)=>new(HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8)};
}
