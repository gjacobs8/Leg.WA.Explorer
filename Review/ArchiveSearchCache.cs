using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WALeg.Review;

// A disposable accelerator. Archive files and the current query remain authoritative.
internal sealed class ArchiveSearchCache
{
    private sealed class Column(string file)
    {
        private Dictionary<string,string?> values = new(StringComparer.Ordinal);
        private bool dirty;

        public async Task Load(CancellationToken ct)
        {
            try
            {
                using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                using var gzip=new GZipStream(stream,CompressionMode.Decompress);
                values=await JsonSerializer.DeserializeAsync<Dictionary<string,string?>>(gzip,cancellationToken:ct) ?? new();
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                // Missing, damaged or inaccessible cache: rebuild from the bill text.
            }
        }

        public bool TryGet(string key,out string? value){lock(values)return values.TryGetValue(key,out value);}
        public void Set(string key,string? value){lock(values){values[key]=value;dirty=true;}}

        public async Task Flush(CancellationToken ct)
        {
            if(!dirty)return;
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var gzip=new GZipStream(stream,CompressionLevel.Fastest))
                    await JsonSerializer.SerializeAsync(gzip,values,cancellationToken:ct);
                File.Move(tmp,file,true);
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException)
            {
                // A read-only archive can still be searched. Concurrent writers only affect reuse.
            }
            finally
            {
                try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }

    private readonly Column titles;
    private readonly (string Text,TermMatcher Matcher,Column Data)[] terms;
    private ArchiveSearchCache(string folder,string[] searchTerms)
    {
        titles=new(Path.Combine(folder,"titles-v2.gz"));
        terms=searchTerms.Select(term=>{
            string name=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(term)));
            return (term,new TermMatcher([term]),new Column(Path.Combine(folder,name+".gz")));
        }).ToArray();
    }

    public static async Task<ArchiveSearchCache> Open(string root,string biennium,string[] searchTerms,CancellationToken ct)
    {
        if(biennium.Length!=7 || !int.TryParse(biennium[..4],out var year) || Settings.Biennium(year)!=biennium)
            throw new ArgumentException("Invalid search biennium.");
        var cache=new ArchiveSearchCache(Path.Combine(root,"search-cache-v1",biennium),searchTerms);
        await cache.titles.Load(ct);
        foreach(var term in cache.terms) await term.Data.Load(ct);
        return cache;
    }

    public async ValueTask<(string Title,List<Hit> Hits)> Inspect(BillText texts,Document doc,CancellationToken ct)
    {
        string? body=null;
        var file=doc.Revision==null ? texts.OnlineTextFile(doc) : texts.ArchivedTextFile(doc);
        if(!file.Exists)
        {
            body=await texts.ReadAsync(doc,ct).ConfigureAwait(false);
            file=doc.Revision==null ? texts.OnlineTextFile(doc) : texts.ArchivedTextFile(doc);
        }
        string source=doc.Revision ?? file.Name;
        string key=$"{doc.BillId}/{source}/{file.Length}/{file.LastWriteTimeUtc.Ticks}";
        if(!titles.TryGet(key,out var title))
        {
            body??=await texts.ReadAsync(doc,ct).ConfigureAwait(false);
            title=Reviewer.Title(body, doc);
            titles.Set(key,title);
        }
        var hits=new List<Hit>();
        foreach(var term in terms)
        {
            if(!term.Data.TryGet(key,out var excerpt))
            {
                body??=await texts.ReadAsync(doc,ct).ConfigureAwait(false);
                excerpt=term.Matcher.Find(body).FirstOrDefault()?.Excerpt;
                term.Data.Set(key,excerpt);
            }
            if(excerpt!=null) hits.Add(new(term.Text,excerpt));
        }
        return(title??"",hits);
    }

    public async Task Flush(CancellationToken ct)
    {
        await titles.Flush(ct);
        foreach(var term in terms) await term.Data.Flush(ct);
    }
}
