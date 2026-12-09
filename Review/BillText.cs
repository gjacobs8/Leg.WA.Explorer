using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace WALeg.Review;

public sealed class BillText(HttpClient http, string cache, string? archiveRoot = null)
{
    internal HttpClient Http => http;
    public string ArchiveRoot { get; } = (archiveRoot ?? Environment.GetEnvironmentVariable("WALEG_BILLS_DIR")) is { Length: >0 } dir
        ? Path.GetFullPath(dir) : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cache))!,"Bills");

    public string SnapshotFile(Document doc,string file)
    {
        if (!Regex.IsMatch(doc.Biennium,@"^\d{4}-\d{2}$") || !Regex.IsMatch(doc.Revision ?? "",@"^[0-9TZ]+-[a-f0-9]{8}$")
            || file is not ("bill.txt" or "bill.html" or "metadata.json")) throw new InvalidDataException("Invalid archived revision.");
        return Path.Combine(ArchiveRoot,doc.Biennium,Settings.BillNumber(doc.BillId),doc.Revision!,file);
    }

    internal FileInfo ArchivedTextFile(Document doc)
    {
        var current=new FileInfo(SnapshotFile(doc,"bill.txt"));
        if(current.Exists)return current;
        var legacy=new FileInfo(Path.Combine(ArchiveRoot,Settings.BillNumber(doc.BillId),doc.Biennium,doc.Revision!,"bill.txt"));
        return legacy.Exists ? legacy : current;
    }

    public static Uri OfficialUri(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var u) || u.Host != "lawfilesext.leg.wa.gov" ||
            (u.Scheme != "http" && u.Scheme != "https") || !u.IsDefaultPort || u.UserInfo.Length != 0)
            throw new InvalidDataException("Missing or unexpected official bill HTML URL.");
        return new UriBuilder(u) { Scheme = "https", Port = -1 }.Uri;
    }

    internal FileInfo OnlineTextFile(Document doc)
    {
        var uri=OfficialUri(doc.Url);
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("v1|" + uri + "|" + doc.Modified)));
        return new FileInfo(Path.Combine(cache,key+".txt"));
    }

    public Task<string> ReadHtmlAsync(Document doc,CancellationToken ct) =>
        doc.Revision==null ? http.GetStringAsync(OfficialUri(doc.Url),ct) : ReadSnapshotAsync(doc,"bill.html",ct);

    private async Task<string> ReadSnapshotAsync(Document doc,string file,CancellationToken ct)
    {
        string current=SnapshotFile(doc,file);
        string legacy=Path.Combine(ArchiveRoot,Settings.BillNumber(doc.BillId),doc.Biennium,doc.Revision!,file);
        foreach(string path in new[]{current,legacy})
        {
            if(!File.Exists(path))continue;
            try { return await File.ReadAllTextAsync(path,ct); }
            catch(IOException) when(!File.Exists(path)) { /* A sync moved the file. */ }
        }
        var index=await BillArchive.ReadIndexFile(ArchiveRoot,ct);
        var entry=index.Entries.FirstOrDefault(e=>e.Doc.Revision==doc.Revision && e.Doc.Biennium==doc.Biennium && e.Doc.BillId==doc.BillId)
            ?? throw new IOException($"Revision unavailable for {doc.BillId}.");
        await RepairAsync(entry,ct,requireHtml:file=="bill.html");
        return await File.ReadAllTextAsync(SnapshotFile(doc,file),ct);
    }

    internal async Task RepairAsync(ArchiveEntry entry,CancellationToken ct,string? downloaded=null,bool requireHtml=false)
    {
        var doc=entry.Doc;
        string textPath=SnapshotFile(doc,"bill.txt");
        string htmlPath=SnapshotFile(doc,"bill.html");
        string metadata=SnapshotFile(doc,"metadata.json");
        string? body=null;
        string? html=downloaded;
        if(html==null && File.Exists(htmlPath)) html=await File.ReadAllTextAsync(htmlPath,ct);
        if(html==null)
        {
            string legacy=Path.Combine(ArchiveRoot,Settings.BillNumber(doc.BillId),doc.Biennium,doc.Revision!,"bill.html");
            if(File.Exists(legacy))html=await File.ReadAllTextAsync(legacy,ct);
        }
        if(html==null && !File.Exists(textPath))
        {
            body=SqliteArchive.CachedBody(ArchiveRoot,doc);
            if(body!=null) await RestoreFile(textPath,body,ct);
        }
        if(html==null && (requireHtml || !File.Exists(textPath)))
        {
            try { html=await http.GetStringAsync(OfficialUri(doc.Url),ct); }
            catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException)
            {
                throw new IOException($"Could not retrieve {doc.Name} from the Legislature. {ex.Message}",ex);
            }
        }
        if(html!=null)
        {
            string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html)));
            if(!hash.Equals(entry.Hash,StringComparison.OrdinalIgnoreCase))
                throw new IOException($"The available copy of {doc.Name} differs from the saved revision. Sync to get the latest version.");
            body=Extract(html);
            if(string.IsNullOrWhiteSpace(body))throw new IOException($"Empty official text for {doc.Name}.");
            await RestoreFile(htmlPath,html,ct);
            await RestoreFile(textPath,body,ct);
        }
        await RestoreFile(metadata,JsonSerializer.Serialize(entry,Settings.Json),ct);
    }

    private static async Task RestoreFile(string path,string contents,CancellationToken ct)
    {
        if(File.Exists(path))return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await File.WriteAllTextAsync(tmp,contents,ct);
            ct.ThrowIfCancellationRequested();
            try { File.Move(tmp,path); }
            catch(IOException) when(File.Exists(path)) { /* Another reader completed the repair. */ }
        }
        finally { File.Delete(tmp); }
    }

    public async Task<string> ReadAsync(Document doc, CancellationToken ct)
    {
        if(doc.Revision!=null) return await ReadSnapshotAsync(doc,"bill.txt",ct);
        var uri = OfficialUri(doc.Url);
        Directory.CreateDirectory(cache);
        string file = OnlineTextFile(doc).FullName;
        if (doc.Modified.Length > 0 && File.Exists(file)) return await File.ReadAllTextAsync(file, ct);
        string html = await http.GetStringAsync(uri, ct);
        string text = Extract(html);
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("Empty official bill text.");
        string tmp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            await File.WriteAllTextAsync(tmp, text, ct);
            File.Move(tmp, file, true);
        }
        finally { File.Delete(tmp); }
        return text;
    }

    public static string Extract(string html)
    {
        html = Regex.Replace(html, @"<!--.*?-->|<(script|style|head)\b[^>]*>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</(?:div|p|tr|td|li|h[1-6])\s*>|<br\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<[^>]+>", "");
        return string.Join('\n', WebUtility.HtmlDecode(html).Split('\n')
            .Select(s => Regex.Replace(s, @"\s+", " ").Trim()).Where(s => s.Length > 0));
    }
}
