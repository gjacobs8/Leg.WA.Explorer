using System.Xml.Linq;
using Washington.Legislature;
using System.Text.RegularExpressions;

namespace WALeg.Review;
public record Movement(string Status="",string History="",string Date="",string Sponsor="",string SponsorId="",string Introduced="",string Effective="");
public record Proposal(string Name,string Action,string Url);
public record Person(string Id,string Name,string Chamber,string Party,string District,string Contact,string Role="",string LastName="",string OtherChamber="");
public record Ballot(string Member,string Name,string Bill,string Motion,string Date,string Chamber,string Choice);
public sealed class ActivityFeed(LegislatureClient api)
{
    static string F(XElement? e,string key)=>e?.Elements().FirstOrDefault(x=>x.Name.LocalName==key)?.Value.Trim()??"";
    static IEnumerable<XElement> Rows(XDocument d)=>d.Root!.Elements();
    static string Day(string date)=>date.Split('T')[0];
    static string Number(XElement x)=>Regex.Match(F(x,"BillId"),@"\d{4}$").Value;
    public static Dictionary<string,Movement> ParseActivity(XDocument d,string period)=>Rows(d)
        .Where(x=>F(x,"Biennium")==period && Number(x)!="")
        .GroupBy(Number).ToDictionary(g=>g.Key,g=>{
            var item=g.OrderByDescending(x=>F(x,"Active")=="true").ThenByDescending(x=>F(x.Element(LegislatureClient.Namespace+"CurrentStatus"),"ActionDate")).First();
            var s=item.Elements().FirstOrDefault(e=>e.Name.LocalName=="CurrentStatus");
            return new Movement(F(s,"Status"),F(s,"HistoryLine"),Day(F(s,"ActionDate")),F(item,"Sponsor"),F(item,"PrimeSponsorID"),Day(F(item,"IntroducedDate")),F(s,"HistoryLine").StartsWith("Effective date")?F(s,"HistoryLine"):Day(F(item,"EffectiveDate")));
        });
    public async Task<Dictionary<string,Movement>> Activity(string period,CancellationToken ct)=>
        ParseActivity(await api.GetLegislationIntroducedSinceAsync($"{int.Parse(period[..4])-1}-12-01",ct),period);
    public async Task<Dictionary<string,Proposal[]>> Proposals(string period,CancellationToken ct){
        int year=int.Parse(period[..4]);var list=new List<XElement>();
        for(int y=year;y<=Math.Min(year+1,Settings.PacificNow.Year);y++)
            list.AddRange(Rows(await api.GetAmendmentsAsync(y.ToString(),ct)));
        return list.Where(x=>Number(x)!="").GroupBy(Number).ToDictionary(g=>g.Key,g=>g.Select(x=>new Proposal(
            F(x,"Name")+" • "+F(x,"Description")+" • "+F(x,"SponsorName"),F(x,"FloorAction"),
            (F(x,"HtmUrl")!=""?F(x,"HtmUrl"):F(x,"PdfUrl")).Replace("http://","https://"))).Distinct().OrderBy(p=>p.Name).ToArray());
    }
    public async Task<Dictionary<string,Hearing[]>> Agenda(string period,CancellationToken ct){
        var now=Settings.PacificNow;
        var meetings=Rows(await api.GetCommitteeMeetingsAsync(now.AddDays(-1).ToString("yyyy-MM-dd"),now.AddDays(15).ToString("yyyy-MM-dd"),ct));
        var events=new System.Collections.Concurrent.ConcurrentBag<Hearing>();
        await Parallel.ForEachAsync(meetings.Where(x=>F(x,"Cancelled")!="true"),new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=4},async(m,token)=>{
            var id=F(m,"AgendaId");var name=string.Join(", ",m.Descendants().Where(e=>e.Name.LocalName=="LongName").Select(e=>e.Value));
            foreach(var i in Rows(await api.GetCommitteeMeetingItemsAsync(id,token))){
                if(F(i,"Biennium")!=period||Number(i)==""||F(i,"HearingType") is not ("Public" or "Executive"))continue;
                var h=new Hearing(F(m,"Date"),name,F(m,"Room"),F(i,"ItemDescription"),F(i,"BillId"),F(i,"HearingType"),id);
                if(h.Deadline(now)!=null)events.Add(h);
            }
        });
        return events.GroupBy(h=>Settings.BillNumber(h.AgendaBillId)).ToDictionary(g=>g.Key,g=>g.Distinct().OrderBy(h=>h.TimePacific).ThenBy(h=>h.Committee).ThenBy(h=>h.Kind).ToArray());
    }
    public async Task<string[]> History(Document d,CancellationToken ct){
        int year=int.Parse(d.Biennium[..4]);
        var xml=await api.GetLegislativeStatusChangesByBillNumberAsync(d.Biennium,Settings.BillNumber(d.BillId),$"{year-1}-12-01",$"{year+1}-12-31",ct);
        return Rows(xml).OrderBy(x=>F(x,"ActionDate")).Select(x=>$"{Day(F(x,"ActionDate"))}   {F(x,"BillId")}    {F(x,"HistoryLine")}   {F(x,"Status")}").ToArray();
    }
    static Person[] People(XDocument xml)=>Rows(xml).Select(x=>new Person(F(x,"Id"),(F(x,"FirstName")+" "+F(x,"LastName")).Trim(),F(x,"Agency"),F(x,"Party"),F(x,"District"),F(x,"Phone")+"  "+F(x,"Email"),F(x,"Type"),F(x,"LastName"))).GroupBy(x=>x.Id).Select(g=>g.First() with{OtherChamber=g.Select(p=>p.Chamber).FirstOrDefault(c=>c!=g.First().Chamber)??""}).ToArray();
    public async Task<Person[]> Directory(string period,CancellationToken ct)=>People(await api.SponsorGetSponsorsAsync(period,ct));
    public async Task<string[]> FilterOptions(string period,string field,Journal journal,CancellationToken ct)
    {
        if(field is not ("sponsor" or "committee"))throw new ArgumentException("Unknown filter field.");
        var scope=period+"/filter-options";
        var cacheKey=field=="sponsor"?"sponsor-labels":field;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            IEnumerable<string> names;
            if(field=="sponsor")
            {
                var people=await Directory(period,timeout.Token);
                names=people.Select(DirectoryFilter.SponsorLabel);
                if(people.Length>0)journal.Write(period+"/people",people.ToDictionary(p=>p.Id),true);
            }
            else
            {
                var committees=await api.GetCommitteesAsync(period,timeout.Token);
                names=Rows(committees).SelectMany(c=>new[]{F(c,"Name"),F(c,"LongName")});
            }
            var options=names.Where(n=>n.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if(options.Length>0){journal.Put(scope,cacheKey,options);return options;}
        }
        catch(Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or System.Xml.XmlException) { }
        ct.ThrowIfCancellationRequested();
        if(journal.Read<string[]>(scope).TryGetValue(cacheKey,out var saved))return saved;
        IEnumerable<string> local=field=="sponsor"
            ? journal.Read<Person>(period+"/people").Values.Select(DirectoryFilter.SponsorLabel)
            : journal.Read<Hearing[]>(period+"/agenda").Values.SelectMany(items=>items.Select(h=>h.Committee));
        return local.Where(n=>n.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public async Task<Person[]> Sponsors(Document d,CancellationToken ct)=>People(await api.LegislationGetSponsorsAsync(d.Biennium,d.BillId,ct));
    public async Task<Dictionary<string,Person[]>> Committees(string period,CancellationToken ct){
        var members=new System.Collections.Concurrent.ConcurrentDictionary<string,Person[]>();
        var committees=Rows(await api.GetCommitteesAsync(period,ct));
        await Parallel.ForEachAsync(committees,new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=3},async(c,t)=>{
            var chamber=F(c,"Agency");var name=F(c,"Name");
            if(chamber is "House" or "Senate")members[chamber+" "+name]=People(await api.GetCommitteeMembersAsync(period,chamber,name,t));
        });
        return members.ToDictionary();
    }
    public static Ballot[] ParseVotes(XDocument xml)=>Rows(xml).SelectMany(x=>x.Descendants().Where(v=>v.Name.LocalName=="Vote" && F(v,"MemberId")!="")
        .Select(v=>new Ballot(F(v,"MemberId"),F(v,"Name"),F(x,"BillId"),F(x,"Motion"),Day(F(x,"VoteDate")),F(x,"Agency"),F(v,"VOte")!=""?F(v,"VOte"):F(v,"Vote")))).ToArray();
    public async Task<Ballot[]> Votes(string period,string number,CancellationToken ct)=>ParseVotes(await api.GetRollCallsAsync(period,number,ct));
}
