using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WALeg.Review;

public sealed record ListSet(string Name,string[] SearchTerms,string[] IgnoreList,string[] WatchList)
{
    public ListSet Normalize()
    {
        if(string.IsNullOrWhiteSpace(Name) || SearchTerms==null || IgnoreList==null || WatchList==null)
            throw new ArgumentException("Each set needs a name, search terms, ignore list and watch list.");
        if(SearchTerms.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Remove blank search terms.");
        var terms=SearchTerms.Select(t=>Regex.Replace(t.Trim(),@"\s+"," ")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var ignore=IgnoreList.Select(Settings.BillNumber).Distinct().ToArray();
        var watch=WatchList.Select(Settings.BillNumber).Distinct().ToArray();
        if(ignore.Intersect(watch).Any()) throw new ArgumentException("A bill can appear on only one of the watch and ignore lists in a set.");
        return new(Name.Trim(),terms,ignore,watch);
    }

    public ListSet Classify(string billId,bool watch)
    {
        string n=Settings.BillNumber(billId);
        var ignored=IgnoreList.Where(x=>x!=n);
        var watched=WatchList.Where(x=>x!=n);
        return this with{IgnoreList=(watch?ignored:ignored.Append(n)).ToArray(),WatchList=(watch?watched.Append(n):watched).ToArray()};
    }
}

public sealed record ListSettings(string ActiveSet,ListSet[] ListSets,string Prompt,string Model)
{
    public ListSet Find(string name)=>ListSets.FirstOrDefault(s=>s.Name.Equals(name,StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown list set '{name}'.");
    public Settings For(string? name=null)
    {
        var set=Find(name??ActiveSet);
        return new(set.SearchTerms,set.IgnoreList,Prompt,Model){WatchList=set.WatchList};
    }
    public ListSettings WithSet(string? previous,ListSet value)
    {
        var set=value.Normalize();
        if(ListSets.Any(s=>s.Name!=previous && s.Name.Equals(set.Name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A set with that name already exists.");
        var sets=previous==null?ListSets.Append(set):ListSets.Select(s=>s.Name==previous?set:s);
        return this with{ListSets=sets.ToArray(),ActiveSet=set.Name};
    }
    public static ListSettings Parse(string json)
    {
        var data=JsonNode.Parse(json)?.AsObject()??throw new ArgumentException("Invalid settings file.");
        ListSettings book;
        if(data.ContainsKey("listSets"))
            book=data.Deserialize<ListSettings>(Settings.Json)??throw new ArgumentException("Invalid list settings.");
        else
        {
            // Existing single-set settings become an editable Default set.
            var terms=(data["searchTerms"]??data["whitelist"])?.Deserialize<string[]>();
            var ignore=(data["ignoreList"]??data["blacklist"])?.Deserialize<string[]>();
            var watch=data["watchList"]?.Deserialize<string[]>()??[];
            if(terms==null || ignore==null) throw new ArgumentException("Settings require search terms and an ignore list.");
            book=new("Default",[new("Default",terms,ignore,watch)],(string?)data["prompt"]??"",(string?)data["model"]??"");
        }
        if(book.ListSets is not {Length:>0} || string.IsNullOrWhiteSpace(book.Model) || string.IsNullOrWhiteSpace(book.Prompt))
            throw new ArgumentException("Settings require a list set, prompt and model.");
        var normalized=book.ListSets.Select(s=>s.Normalize()).ToArray();
        if(normalized.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=normalized.Length)
            throw new ArgumentException("List set names must be unique.");
        book=book with{ListSets=normalized};
        return book with{ActiveSet=book.Find(book.ActiveSet).Name};
    }
    public string Save(string path,string expected)
    {
        using var writer=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(File.ReadAllText(path)!=expected) throw new IOException("Settings changed on disk. Reopen the settings file before saving.");
        string updated=JsonSerializer.Serialize(this,Settings.Json);
        string tmp=path+"."+Guid.NewGuid()+".tmp";
        try{File.WriteAllText(tmp,updated);File.Move(tmp,path,true);}
        finally{File.Delete(tmp);}
        return updated;
    }
}
