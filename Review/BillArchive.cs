using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Washington.Legislature;

namespace WALeg.Review;

public sealed record ArchivedBill(string Biennium, string Number);
public sealed record ArchiveEntry(Document Doc, string Hash, string? ETag, DateTimeOffset Saved, bool FromFullSync = false);
public sealed record ArchiveIndex(DateTimeOffset Synced, List<ArchivedBill> Current, List<ArchivedBill> Tracked, List<ArchiveEntry> Entries);

public sealed class BillArchive(LegislatureClient api, BillText texts)
{
    public string Root => texts.ArchiveRoot;
    private string IndexPath => Path.Combine(Root,"index.json");
    private static readonly XNamespace N = LegislatureClient.Namespace;
    private static string Field(XElement e, string name) => ((string?)e.Element(N + name) ?? "").Trim();
    private async Task<ArchiveIndex> ReadIndex(CancellationToken ct)
    {
        if (!File.Exists(IndexPath)) return new(default, [], [], []);
        using var stream=new FileStream(IndexPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
        return await JsonSerializer.DeserializeAsync<ArchiveIndex>(stream,Settings.Json,ct)
            ?? throw new InvalidDataException("Invalid archive index.");
    }

    private IEnumerable<string> MigrateLegacyRevisions(CancellationToken ct)
    {
        foreach (var numberDir in Directory.GetDirectories(Root))
        {
            if (!Regex.IsMatch(Path.GetFileName(numberDir), @"^[0-9]{4}$")) continue;
            foreach (var sessionDir in Directory.GetDirectories(numberDir))
            {
                string biennium = Path.GetFileName(sessionDir);
                if (!Regex.IsMatch(biennium, @"^[0-9]{4}-[0-9]{2}$")) continue;
                foreach (var oldDir in Directory.GetDirectories(sessionDir))
                {
                    ct.ThrowIfCancellationRequested();
                    string revision = Path.GetFileName(oldDir);
                    if (!Regex.IsMatch(revision, @"^[0-9TZ]+-[a-f0-9]{8}$")) continue;
                    string parent = Path.Combine(Root,biennium,Path.GetFileName(numberDir));
                    string dest = Path.Combine(parent,revision);
                    if (Directory.Exists(dest))
                    {
                        yield return $"Both archive paths exist for {biennium} bill {Path.GetFileName(numberDir)}, revision {revision}. Both copies were retained.";
                        continue;
                    }
                    Directory.CreateDirectory(parent);
                    Directory.Move(oldDir,dest);
                }
                if (!Directory.EnumerateFileSystemEntries(sessionDir).Any()) Directory.Delete(sessionDir);
            }
            if (!Directory.EnumerateFileSystemEntries(numberDir).Any()) Directory.Delete(numberDir);
        }
    }

    public IAsyncEnumerable<Update> SyncAsync(CancellationToken ct = default) => SyncCore(null,ct);

    public IAsyncEnumerable<Update> SyncAllAsync(string biennium,CancellationToken ct = default)
    {
        if (biennium?.Length!=7 || !int.TryParse(biennium[..4],out int start) || start<1991 || Settings.Biennium(start)!=biennium)
            throw new ArgumentException("Use a biennium such as 2025-26.");
        return SyncCore(biennium,ct);
    }

    private static Document ToDocument(XElement row,string biennium) => new(biennium,Field(row,"BillId"),
        Field(row,"Name"),Field(row,"ShortFriendlyName"),Field(row,"HtmUrl"),Field(row,"HtmLastModifiedDate"));

    private async IAsyncEnumerable<Update> SyncCore(string? biennium,[EnumeratorCancellation] CancellationToken ct)
    {
        Directory.CreateDirectory(Root);
        using var writer = new FileStream(Path.Combine(Root,"sync.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        int migrationWarnings=0;
        foreach(var warning in MigrateLegacyRevisions(ct)){migrationWarnings++;yield return new("warning",warning);}
        var index = await ReadIndex(ct);
        // A cancelled run can leave complete snapshots ahead of the last published index.
        var known=index.Entries.Select(e=>texts.SnapshotFile(e.Doc,"metadata.json")).ToHashSet();
        var recovered=new List<ArchiveEntry>();
        foreach(var path in Directory.EnumerateFiles(Root,"metadata.json",SearchOption.AllDirectories))
        {
            if(known.Contains(path)) continue;
            var entry=JsonSerializer.Deserialize<ArchiveEntry>(await File.ReadAllTextAsync(path,ct),Settings.Json);
            if(entry!=null && texts.SnapshotFile(entry.Doc,"metadata.json")==path) recovered.Add(entry);
        }
        index.Entries.AddRange(recovered.OrderBy(e=>e.Saved));
        var current=index.Current;
        var tracked=index.Tracked.Union(recovered.Where(e=>!e.FromFullSync).Select(e=>
            new ArchivedBill(e.Doc.Biennium,Settings.BillNumber(e.Doc.BillId)))).ToList();
        Dictionary<ArchivedBill,List<Document>>? catalog=null;
        if (biennium==null)
        {
            var feed=await api.GetPrefiledLegislationAsync(ct);
            current=feed.Root!.Elements().Select(e=>new ArchivedBill(Field(e,"Biennium"),Settings.BillNumber(Field(e,"BillNumber")))).Distinct().ToList();
            tracked=current.Union(tracked).ToList();
        }
        else
        {
            yield return new("progress",$"Reading the {biennium} bill document catalog…");
            var listing=await api.GetAllDocumentsByClassAsync(biennium,"Bills",ct);
            catalog=listing.Root!.Elements()
                .Where(e=>Field(e,"Biennium") is "" || Field(e,"Biennium")==biennium)
                .Select(e=>ToDocument(e,biennium))
                .Where(d=>Regex.IsMatch(d.BillId,@"[0-9]{4}$"))
                .DistinctBy(d=>(d.BillId,d.Name,d.Url))
                .GroupBy(d=>new ArchivedBill(biennium,Settings.BillNumber(d.BillId)))
                .ToDictionary(g=>g.Key,g=>g.ToList());
            yield return new("progress",$"{catalog.Count} bills, {catalog.Values.Sum(v=>v.Count)} published versions.");
        }
        int added=0, errors=migrationWarnings;
        var entries=index.Entries;
        IEnumerable<ArchivedBill> bills=catalog==null ? tracked : catalog.Keys;
        int processed=0;
        foreach (var bill in bills)
        {
            ct.ThrowIfCancellationRequested();
            processed++;
            yield return new("progress",catalog==null ? $"Checking {bill.Biennium} bill {bill.Number}…" : $"{biennium}: bill {processed} of {catalog.Count} ({bill.Number})");
            List<Document> documents=[];
            string? error=null;
            try
            {
                if (!Regex.IsMatch(bill.Biennium,@"^\d{4}-\d{2}$")) throw new InvalidDataException("Unexpected biennium.");
                if(catalog!=null) documents=catalog[bill];
                else
                {
                    var listing=await api.GetDocumentsByClassAsync(bill.Biennium,"Bills",bill.Number,ct);
                    documents=listing.Root!.Elements().Where(e=>Field(e,"BillId").EndsWith(bill.Number,StringComparison.Ordinal))
                        .Select(e=>ToDocument(e,bill.Biennium)).DistinctBy(d=>(d.Name,d.Url)).ToList();
                }
                if (documents.Count==0) error="No bill HTML listed yet.";
            }
            catch(Exception ex) when (!ct.IsCancellationRequested) { error=ex.Message; }
            if(error!=null){ errors++; yield return new("warning",$"{bill.Biennium} {bill.Number}: {error}"); continue; }
            foreach(var doc in documents)
            {
                error=null;
                try { if(await SaveRevision(doc,entries,catalog!=null,ct)) added++; }
                catch(Exception ex) when (!ct.IsCancellationRequested) { error=ex.Message; }
                if(error!=null){ errors++; yield return new("warning",$"{doc.BillId} {doc.Name}: {error}"); }
            }
        }
        var updated=new ArchiveIndex(DateTimeOffset.UtcNow,current,tracked,entries);
        string tmp=IndexPath+".tmp";
        await File.WriteAllTextAsync(tmp,JsonSerializer.Serialize(updated,Settings.Json),ct);
        File.Move(tmp,IndexPath,true);
        string scope=catalog==null ? $"{current.Count} currently prefiled, {tracked.Count} tracked" : $"{biennium}: {catalog.Count} bills checked";
        yield return new("done",$"{scope}, {added} new revisions, {errors} retrieval issues.");
    }

    private async Task<bool> SaveRevision(Document doc,List<ArchiveEntry> entries,bool fromFullSync,CancellationToken ct)
    {
        var last=entries.LastOrDefault(e=>e.Doc.Biennium==doc.Biennium && e.Doc.BillId==doc.BillId && e.Doc.Name==doc.Name);
        bool intact=last!=null && File.Exists(texts.SnapshotFile(last.Doc,"bill.txt")) && File.Exists(texts.SnapshotFile(last.Doc,"bill.html"));
        using var req=new HttpRequestMessage(HttpMethod.Get,BillText.OfficialUri(doc.Url));
        if(intact && last!.ETag!=null && last.Doc.Url==doc.Url && last.Doc.Modified==doc.Modified)
            req.Headers.TryAddWithoutValidation("If-None-Match",last.ETag);
        using var response=await texts.Http.SendAsync(req,ct);
        if(response.StatusCode==HttpStatusCode.NotModified && intact) return false;
        response.EnsureSuccessStatusCode();
        string html=await response.Content.ReadAsStringAsync(ct);
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html)));
        string? tag=response.Headers.ETag?.ToString();
        if(last!=null && hash==last.Hash && doc==last.Doc with { Revision=null } && intact)
        {
            if(last.ETag!=tag) entries[entries.LastIndexOf(last)]=last with{ETag=tag};
            return false;
        }
        string body=BillText.Extract(html);
        if(string.IsNullOrWhiteSpace(body)) throw new InvalidDataException("Empty bill text.");
        var saved=DateTimeOffset.UtcNow;
        doc=doc with{Revision=saved.ToString("yyyyMMddTHHmmssfffffffZ")+"-"+Guid.NewGuid().ToString("N")[..8]};
        string dir=Path.GetDirectoryName(texts.SnapshotFile(doc,"bill.txt"))!;
        Directory.CreateDirectory(dir);
        var entry=new ArchiveEntry(doc,hash,tag,saved,fromFullSync);
        await File.WriteAllTextAsync(Path.Combine(dir,"bill.html"),html,ct);
        await File.WriteAllTextAsync(Path.Combine(dir,"bill.txt"),body,ct);
        await File.WriteAllTextAsync(Path.Combine(dir,"metadata.tmp"),JsonSerializer.Serialize(entry,Settings.Json),ct);
        File.Move(Path.Combine(dir,"metadata.tmp"),Path.Combine(dir,"metadata.json"));
        entries.Add(entry);
        return true;
    }

    internal async Task<Dictionary<(string Url,string Modified),Document>> PublishedCopies(string biennium,CancellationToken ct)
    {
        var copies=new Dictionary<(string,string),Document>();
        var index=await ReadIndex(ct);
        foreach(var entry in index.Entries)
        {
            var doc=entry.Doc;
            if(doc.Biennium==biennium && doc.Modified.Length!=0) copies[(doc.Url,doc.Modified)]=doc;
        }
        return copies;
    }

    public async IAsyncEnumerable<Update> SearchAsync(Search query,Settings settings,[EnumeratorCancellation] CancellationToken ct=default)
    {
        var index=await ReadIndex(ct);
        if(index.Synced==default){yield return new("warning","No local snapshot yet. Sync bills first.");yield break;}
        var watch=settings.WatchList.ToHashSet();
        var blocked=settings.Blacklist.Select(Settings.BillNumber).ToHashSet();
        var current=index.Current.ToHashSet();
        string? only=query.Bill==null?null:Settings.BillNumber(query.Bill);
        ArchiveSearchCache? cache=null;
        var matcher=new TermMatcher(settings.Whitelist);
        bool narrow=only!=null || query.WatchOnly || query.Mode=="prefiled" && current.Count<50;

        int count=0,matched=0,errors=0;
        foreach(var entry in index.Entries.AsEnumerable().Reverse())
        {
            ct.ThrowIfCancellationRequested();
            var doc=entry.Doc;
            if(doc.Biennium!=query.Biennium) continue;
            string num=Settings.BillNumber(doc.BillId);
            if(blocked.Contains(num) || query.WatchOnly && !watch.Contains(num) || only!=null && only!=num) continue;
            if(query.Mode=="prefiled" && !current.Contains(new(doc.Biennium,num))) continue;
            string title="",readError="";
            List<Hit> hits=[];
            try
            {
                if(narrow)
                {
                    string body=await texts.ReadAsync(doc,ct);
                    title=Reviewer.Title(body, doc);
                    hits=matcher.Find(body);
                }
                else
                {
                    cache??=await ArchiveSearchCache.Open(Root,query.Biennium,settings.Whitelist,ct);
                    (title,hits)=await cache.Inspect(texts,doc,ct);
                }
            }
            catch(Exception e) when (!ct.IsCancellationRequested){readError=e.Message;}
            if(readError.Length!=0){errors++;yield return new("warning",$"{doc.BillId} {doc.Revision}: {readError}");continue;}
            count++;
            if(count%250==0)yield return new("progress",$"{count} archived versions searched, {matched} matched.");

            if(!query.Browse && !watch.Contains(num) && settings.Whitelist.Length!=0 && hits.Count==0) continue;
            matched++;
            yield return new("match",doc.BillId,new(doc,title,hits,[]));
        }
        if(cache!=null) await cache.Flush(ct);
        yield return new("done",$"{count} archived versions searched, {matched} matched, {errors} retrieval issues. Last sync {index.Synced:u}");
    }
}
