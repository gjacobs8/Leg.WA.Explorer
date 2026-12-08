using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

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

    public Task<string> ReadHtmlAsync(Document doc,CancellationToken ct)
    {
        if(doc.Revision==null) return http.GetStringAsync(OfficialUri(doc.Url),ct);
        return File.ReadAllTextAsync(Path.Combine(ArchivedTextFile(doc).DirectoryName!,"bill.html"),ct);
    }

    public async Task<string> ReadAsync(Document doc, CancellationToken ct)
    {
        if(doc.Revision!=null)
        {
            string current=SnapshotFile(doc,"bill.txt");
            if(!File.Exists(current))
            {
                string legacy=Path.Combine(ArchiveRoot,Settings.BillNumber(doc.BillId),doc.Biennium,doc.Revision,"bill.txt");
                try { return await File.ReadAllTextAsync(legacy,ct); }
                catch(IOException) when(File.Exists(current)) { /* Sync moved this revision during the read. */ }
            }
            return await File.ReadAllTextAsync(current,ct);
        }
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
