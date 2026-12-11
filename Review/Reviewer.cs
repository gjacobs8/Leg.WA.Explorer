using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using Washington.Legislature;

namespace WALeg.Review;

public sealed record Search(string Mode, string Biennium, DateOnly From, int Days = 14, string? Bill = null, bool Browse = false, bool WatchOnly = false, string? ExactRevision = null, bool IncludeIgnored = false, string? ExactName = null,bool AlteredOnly=false,bool ShowSponsors=false);
public sealed record Hearing(string TimePacific, string Committee, string Room, string AgendaNote, string AgendaBillId,string Kind="Public",string AgendaId="")
{
    public DateTime Start=>DateTime.Parse(TimePacific,CultureInfo.InvariantCulture);
    public DateTime? Deadline(DateTime now)=>Kind=="Executive" ? (Start>=now?Start:null) :
        now<Start.AddHours(-1)?Start.AddHours(-1):now<Start.AddHours(24)?Start.AddHours(24):null;
    public string Summary=>$"{Kind} • {Start:ddd MMM d yyyy h:mm tt} PT • {Committee} {Room}\n{AgendaNote}"+
        (Kind=="Public"?$"\nSign in by {Start.AddHours(-1):MMM d h:mm tt} PT • Written testimony by {Start.AddHours(24):MMM d h:mm tt} PT":"");
}
public sealed record Document(string Biennium, string BillId, string Name, string Version, string Url, string Modified, string? Revision = null, string? Created = null)
{
    public string VersionLabel => string.IsNullOrWhiteSpace(Version) ? Name
        : Version.Equals("Original Bill",StringComparison.OrdinalIgnoreCase) ? $"{Version} ({Name})"
        : $"{BillId} — {Version} ({Name})";
    internal static IOrderedEnumerable<Document> LatestFirst(IEnumerable<Document> docs) => docs
        .OrderByDescending(d=>d.Created is {Length:>0} ? d.Created : d.Modified,StringComparer.Ordinal)
        .ThenByDescending(d=>d.Name.EndsWith(".SL",StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(d=>d.Name.EndsWith(".PL",StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(d=>d.Modified,StringComparer.Ordinal).ThenByDescending(d=>d.Name,StringComparer.Ordinal)
        .ThenByDescending(d=>d.Revision,StringComparer.Ordinal);
}
public record Result(Document Document, string Title, List<Hit> Hits, IReadOnlyList<Hearing> Hearings, string Note=""){ [System.Text.Json.Serialization.JsonIgnore] internal string? Header {get;init;} public string Party {get;init;}="—"; [System.Text.Json.Serialization.JsonIgnore] public string[] SponsorNames {get;init;}=[]; public string SponsorSummary {get;init;}=""; public string SponsorLine {get;init;}=""; public bool Participation {get;init;} public string? HumanEffect {get;init;} }
public sealed record Update(string Kind, string Message, Result? Result = null);

public sealed class Reviewer(LegislatureClient api, BillText texts)
{
    public ActivityFeed Feed {get;}=new(api);
    public BillText Texts=>texts;
    public BillArchive Archive { get; } = new(api,texts);
    private static readonly XNamespace N = LegislatureClient.Namespace;
    private static string Field(XElement e, string name) => ((string?)e.Element(N + name) ?? "").Trim();
    private static IEnumerable<XElement> Rows(XDocument xml) => xml.Root!.Elements();
    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async IAsyncEnumerable<Update> RunAsync(Search q,Settings settings,[EnumeratorCancellation] CancellationToken ct=default)
    {
        SponsorIndex? index=null;
        var matcher=new TermMatcher(settings.Whitelist);
        int count=0;
        await foreach(var u in CoreAsync(q,settings,ct)){
            if(u.Result is not {} row){
                yield return q.AlteredOnly && u.Kind=="done"?new("done",$"{count} bills matched changed text."):u;
                continue;
            }
            string? warning=null;
            if(q.AlteredOnly){
                try{
                    var changes=BillReading.Changes(await texts.ReadHtmlAsync(row.Document,ct));
                    var hits=matcher.Find(changes);
                    if(changes.Length==0 || settings.Whitelist.Length>0 && hits.Count==0)continue;
                    row=row with{Hits=hits};
                }catch(Exception ex) when(!ct.IsCancellationRequested){warning=ex.Message;}
                if(warning!=null){yield return new("warning",row.Document.BillId+" • "+warning);continue;}
            }
            if(q.ShowSponsors){
                if(index==null){
                    var journal=new Journal(texts.ArchiveRoot);
                    string period=row.Document.Biennium;
                    var roster=journal.Read<Person>(period+"/people");
                    if(roster.Count==0){
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                        timeout.CancelAfter(TimeSpan.FromSeconds(5));
                        try{
                            roster=(await new ActivityFeed(api).Directory(period,timeout.Token)).ToDictionary(x=>x.Id);
                            journal.Write(period+"/people",roster,true);
                        }catch(Exception ex) when(!ct.IsCancellationRequested){warning="Sponsor roster unavailable • "+ex.Message;}
                    }
                    index=new(roster.Values,journal.Read<Person[]>(period+"/sponsors"));
                }
                try{
                    var info=row.Header is {} header?index.Describe(header,Settings.BillNumber(row.Document.BillId)):await index.Read(texts,row.Document,ct);
                    row=row with{Party=info.Party,SponsorLine=info.Line,SponsorSummary=info.ShortLine,SponsorNames=info.FullNames};
                }catch(Exception ex) when(!ct.IsCancellationRequested){warning=row.Document.BillId+" • "+ex.Message;}
                if(warning!=null)yield return new("warning",warning);
            }
            count++;
            yield return u with{Result=row with{Header=null,HumanEffect=settings.Effects.GetValueOrDefault(Settings.BillNumber(row.Document.BillId))}};
        }
    }

    private async IAsyncEnumerable<Update> CoreAsync(Search q, Settings settings,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (q.Mode!="sync-prefiled" && (q.Biennium.Length != 7 || !int.TryParse(q.Biennium[..4], out var year) || year < 1991 ||
            Settings.Biennium(year) != q.Biennium)) throw new ArgumentException("Use a biennium such as 2025-26.");
        if(q.Mode is "sync-prefiled" or "prefiled" or "archive")
        {
            var source=q.Mode=="sync-prefiled" ? Archive.SyncAsync(ct) : Archive.SearchAsync(q,settings,ct);
            await foreach(var update in source) yield return update;
            yield break;
        }
        if (q.Mode is not ("all" or "prefiled" or "hearings" or "executive")) throw new ArgumentException("Choose all, prefiled or hearings.");
        if (q.Days is < 1 or > 90) throw new ArgumentException("Hearing range must be 1 to 90 days.");
        var watch=settings.WatchList.ToHashSet();
        var exclude = settings.Blacklist.Select(Settings.BillNumber).ToHashSet();
        string? only = q.Bill is null ? null : Settings.BillNumber(q.Bill);
        if (!q.IncludeIgnored && only != null && exclude.Contains(only)) { yield return new("done", "Bill excluded by your ignore list."); yield break; }
        var matcher = new TermMatcher(settings.Whitelist);
        var selected = new Dictionary<(string Biennium, string Number), List<Hearing>>();
        bool Wanted(string num) => (q.IncludeIgnored || !exclude.Contains(num)) && (!q.WatchOnly || watch.Contains(num)) && (only == null || only == num);
        int errors = 0;
        if (q.Mode is ("hearings" or "executive"))
        {
            DateOnly end = q.From.AddDays(q.Days);
            var from=q.From==DateOnly.FromDateTime(Settings.PacificNow) && q.Mode=="hearings"?q.From.AddDays(-1):q.From;
            var meetings = Rows(await api.GetCommitteeMeetingsAsync(Date(from), Date(end), ct));
            foreach (var m in meetings)
            {
                if (Field(m, "Cancelled").Equals("true", StringComparison.OrdinalIgnoreCase)) continue;
                DateTime when = DateTime.Parse(Field(m, "Date"), CultureInfo.InvariantCulture);
                if (when < from.ToDateTime(TimeOnly.MinValue) || when >= end.ToDateTime(TimeOnly.MinValue)) continue;
                if (q.From == DateOnly.FromDateTime(Settings.PacificNow) && when.AddHours(q.Mode=="hearings"?24:0) <= Settings.PacificNow) continue;
                string committee = string.Join(", ", m.Descendants(N + "Committee").Select(c => Field(c, "LongName")));
                var agenda = await TryRows(() => api.GetCommitteeMeetingItemsAsync(Field(m, "AgendaId"), ct),ct);
                if (agenda.Error != null) { errors++; yield return new("warning", $"{committee} {when:g}: {agenda.Error}"); continue; }
                foreach (var item in agenda.Rows)
                {
                    if (Field(item,"Biennium") != q.Biennium) continue;
                    if (Field(item, "HearingType") != (q.Mode=="executive"?"Executive":"Public") || Field(item, "BillId") == "") continue;
                    string num;
                    try { num = Settings.BillNumber(Field(item,"BillId")); }
                    catch (ArgumentException) { continue; }
                    if (!Wanted(num)) continue;
                    var key = (Field(item,"Biennium"), num);
                    if (!selected.TryGetValue(key, out var hearings)) selected[key] = hearings = [];
                    hearings.Add(new(Field(m,"Date"), committee, Field(m,"Room"), Field(item,"ItemDescription"), Field(item,"BillId"),Field(item,"HearingType"),Field(m,"AgendaId")));
                }
            }
        }
        bool watchLookup=q.Mode=="all" && q.WatchOnly && only==null && watch.Count<=32;
        if(watchLookup)
            foreach(string num in watch.Where(Wanted)) selected.TryAdd((q.Biennium,num),[]);
        if (q.Mode == "all" && only != null) selected.Add((q.Biennium, only), []);
        var groups = q.Mode == "all" && only == null && !watchLookup
            ? new[] { (q.Biennium, Number: (string?)null) }
            : selected.Keys.Select(k => (k.Biennium, Number: (string?)k.Number)).ToArray();
        Dictionary<(string Url,string Modified),Document> copies=[];
        if(groups.Length>0)
        {
            try { copies=await Archive.PublishedCopies(q.Biennium,ct); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            { /* The online scope also works without a readable local archive. */ }
        }
        ArchiveSearchCache? searchCache=null;
        int scanned = 0, matches = 0;
        foreach (var group in groups)
        {
            var docs = await TryRows(() => group.Number == null
                ? api.GetAllDocumentsByClassAsync(group.Biennium, "Bills", ct)
                : api.GetDocumentsByClassAsync(group.Biennium, "Bills", group.Number, ct), ct);
            if (docs.Error != null) { errors++; yield return new("warning",$"{group.Biennium} {group.Number}: {docs.Error}"); continue; }
            bool AvailableForHearing(XElement row, Hearing hearing)
            {
                if (!string.Equals(Field(row,"BillId"), hearing.AgendaBillId, StringComparison.OrdinalIgnoreCase)) return false;
                return !DateTime.TryParse(Field(row,"HtmCreateDate"), CultureInfo.InvariantCulture, out var created)
                    || created <= DateTime.Parse(hearing.TimePacific,CultureInfo.InvariantCulture);
            }
            var agendas = new Dictionary<string,List<Hearing>>();
            if (q.Mode is ("hearings" or "executive"))
            {
                foreach (var row in docs.Rows)
                    agendas[Field(row,"Name")] = selected[(group.Biennium,group.Number!)]
                        .Where(h => AvailableForHearing(row,h)).ToList();
            }
            var documents = docs.Rows.Select(row => new Document(group.Biennium, Field(row,"BillId"),
                    Field(row,"Name"), Field(row,"ShortFriendlyName"), Field(row,"HtmUrl"), Field(row,"HtmLastModifiedDate"),Created:Field(row,"HtmCreateDate")))
                .Where(d => System.Text.RegularExpressions.Regex.IsMatch(d.BillId, @"\d{4}$"))
                .Where(d => q.Mode is not ("hearings" or "executive") || agendas[d.Name].Count > 0)
                .Where(d => Wanted(d.BillId[^4..]) && (group.Number == null || group.Number == d.BillId[^4..]))
                .Where(d=>q.ExactName==null || d.Name==q.ExactName)
                .GroupBy(d=>Settings.BillNumber(d.BillId)).Select(g=>Document.LatestFirst(g).First()).ToArray();
            if (group.Number != null && documents.Length == 0)
            {
                errors++;
                yield return new("warning", $"No published bill text for {group.Biennium} bill {group.Number}.");
            }
            if (group.Number == null) yield return new("progress", $"Searching {documents.Length} eligible bill versions…");
            if(documents.Length>=50 && group.Number==null)
                searchCache??=await ArchiveSearchCache.Open(texts.ArchiveRoot,q.Biennium,settings.Whitelist,ct);
            foreach (var batch in documents.Chunk(4))
            {
                ct.ThrowIfCancellationRequested();
                foreach (var outcome in await Task.WhenAll(batch.Select(d => InspectAsync(d,matcher,copies.GetValueOrDefault((d.Url,d.Modified)),searchCache,ct))))
                {
                    var doc = outcome.Document;
                    if (outcome.Error != null)
                    {
                        errors++;
                        yield return new("warning", $"{doc.BillId} ({doc.Name}): {outcome.Error}");
                        continue;
                    }
                    scanned++;
                    if (q.Browse || watch.Contains(doc.BillId[^4..]) || settings.Whitelist.Length == 0 || outcome.Hits.Count > 0)
                    {
                        matches++;
                        var hearings = agendas.GetValueOrDefault(doc.Name) ?? [];
                        yield return new("match", doc.BillId, new(doc,outcome.Title,outcome.Hits,hearings,settings.Notes.GetValueOrDefault(doc.BillId[^4..],"")));
                    }
                    if (scanned % 20 == 0) yield return new("progress", $"{scanned} versions searched, {matches} matched.");
                }
            }
        }
        if(searchCache!=null)await searchCache.Flush(ct);
        yield return new("done", $"{scanned} versions searched, {matches} matched, {errors} retrieval issues.");
    }

    private async Task<(Document Document, string Title, List<Hit> Hits, string? Error)> InspectAsync(
        Document doc, TermMatcher matcher, Document? archived, ArchiveSearchCache? cache, CancellationToken ct)
    {
        try
        {
            async ValueTask<(string Title,List<Hit> Hits)> Inspect(Document source)
            {
                if(cache!=null && (source.Revision!=null || source.Modified.Length!=0))
                    return await cache.Inspect(texts,source,ct).ConfigureAwait(false);
                string body=await texts.ReadAsync(source,ct).ConfigureAwait(false);
                return (Title(body, source),matcher.Find(body));
            }
            (string Title,List<Hit> Hits) result;
            if(archived==null)result=await Inspect(doc);
            else
            {
                try { result=await Inspect(archived); }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                { result=await Inspect(doc); }
            }
            return (doc,result.Title,result.Hits,null);
        }
        catch (Exception e) when (!ct.IsCancellationRequested) { return (doc,"",[],e.Message); }
    }

    internal static string Title(string body, Document doc)
    {
        // Resolution filenames often carry the Legislature's concise subject line.
        string header = body[..Math.Min(body.Length, 16000)];
        if (Uri.TryCreate(doc.Url, UriKind.Absolute, out var uri))
        {
            string file = Uri.UnescapeDataString(uri.Segments[^1]);
            var subject = Regex.Match(file, @"^\d{4}-([^/]+)\.html?$", RegexOptions.IgnoreCase);
            if (subject.Success && subject.Groups[1].Value.Any(char.IsLower) &&
                Regex.IsMatch(doc.BillId, @"(?:R|M)\s*\d{4}$", RegexOptions.IgnoreCase))
                return subject.Groups[1].Value.Trim();
        }

        var act = Regex.Match(header, @"\bAN ACT\s+Relating to\s+(.+?)(?:;|\s+BE IT ENACTED|\z)",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (act.Success)
            return CompactTitle(act.Groups[1].Value);

        var resolution = Regex.Match(header, @"\bBE IT RESOLVED,?\s+(?:That\s+)?([^;]+)",
            RegexOptions.IgnoreCase);
        if (resolution.Success)
            return CompactTitle(Regex.Split(resolution.Groups[1].Value, @"\.\s+(?=[A-Z])")[0]);

        return doc.BillId;
    }

    private static string CompactTitle(string value)
    {
        string title = Regex.Replace(value, @"\s+", " ").Trim().TrimEnd('.');
        if (title.Length <= 240) return title;
        int space = title.LastIndexOf(' ', 239);
        return title[..(space > 0 ? space : 240)] + "…";
    }

    private static async Task<(XElement[] Rows, string? Error)> TryRows(Func<Task<XDocument>> fetch, CancellationToken ct)
    {
        try { return (Rows(await fetch()).ToArray(), null); }
        catch (Exception e) when (!ct.IsCancellationRequested) { return ([], e.Message); }
    }
}
