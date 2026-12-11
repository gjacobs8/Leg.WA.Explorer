using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WALeg.Review;

public sealed record ListSet(string Name,string[] SearchTerms,string[] IgnoreList,string[] WatchList)
{
    public string? Prompt { get; init; }
    public ListSet Normalize()
    {
        if(string.IsNullOrWhiteSpace(Name) || SearchTerms==null || IgnoreList==null || WatchList==null)
            throw new ArgumentException("Each set needs a name, search terms, ignore list and watch list.");
        if(SearchTerms.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Remove blank search terms.");
        var terms=SearchTerms.Select(t=>Regex.Replace(t.Trim(),@"\s+"," ")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var ignore=IgnoreList.Select(Settings.BillNumber).Distinct().ToArray();
        var watch=WatchList.Select(Settings.BillNumber).Distinct().ToArray();
        if(ignore.Intersect(watch).Any()) throw new ArgumentException("A bill can appear on only one of the watch and ignore lists in a set.");
        return this with { Name=Name.Trim(),SearchTerms=terms,IgnoreList=ignore,WatchList=watch };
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
    public Dictionary<string,string> Notes {get;init;} = new();
    public Dictionary<string,string> Effects {get;init;}=new();
    public ListSettings WithEffect(string bill,string? value){
        var number=Settings.BillNumber(bill);
        var copy=new Dictionary<string,string>(Effects);
        if(string.IsNullOrEmpty(value))copy.Remove(number);
        else if(Scoring.Effects.Contains(value))copy[number]=value;
        else throw new ArgumentException("Unknown effect.");
        return this with{Effects=copy};
    }
    public string? Period {get;init;}
    public Dictionary<string,PeriodData> Periods {get;init;}=new();
    public string ProfileId {get;init;}=Guid.NewGuid().ToString("N");
    public ListSettings At(string period)
    {
        if(Period==period)return this;
        if(Period==null)return this with{Period=period};
        var map=new Dictionary<string,PeriodData>(Periods);
        map[Period]=new(Notes,ListSets.ToDictionary(x=>x.Name,x=>x.WatchList),ListSets.ToDictionary(x=>x.Name,x=>x.IgnoreList),Effects);
        map.Remove(period,out var next);
        return this with{Period=period,Periods=map,Effects=next?.Effects??new(),Notes=next?.Notes??new(),
            ListSets=ListSets.Select(x=>x with{IgnoreList=next?.Ignore.GetValueOrDefault(x.Name)??[],WatchList=next?.Watch.GetValueOrDefault(x.Name)??[]}).ToArray()};
    }
    public string[] HiddenGridColumns { get; init; } = [];
    public string[] GridColumnOrder { get; init; } = [];
    public int SchemaVersion { get; init; }
    public ListSet Find(string name)=>ListSets.FirstOrDefault(s=>s.Name.Equals(name,StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown list set '{name}'.");
    public Settings For(string? name=null)
    {
        var set=Find(name??ActiveSet);
        return new(set.SearchTerms,set.IgnoreList,set.Prompt??Prompt,Model){WatchList=set.WatchList,Notes=Notes,Effects=Effects,SetName=set.Name};
    }
    public ListSettings WithSet(string? previous,ListSet value, IReadOnlyDictionary<string,string>? edits=null)
    {
        var set=value.Normalize();
        if(ListSets.Any(s=>s.Name!=previous && s.Name.Equals(set.Name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A set with that name already exists.");
        var sets=previous==null?ListSets.Append(set):ListSets.Select(s=>s.Name==previous?set:s);
        var notes=new Dictionary<string,string>(Notes);
        if(edits!=null)
            foreach(var (bill,text) in edits)
            {
                string number=Settings.BillNumber(bill);
                if(string.IsNullOrWhiteSpace(text)) notes.Remove(number);
                else notes[number]=text.Trim();
            }
        return this with{ListSets=sets.ToArray(),ActiveSet=set.Name,Notes=notes};
    }
    public static ListSettings Parse(string json)
    {
        var data=JsonNode.Parse(json)?.AsObject()??throw new ArgumentException("Invalid settings file.");
        ListSettings book;
        if(data.ContainsKey("listSets"))
        {
            // Older profiles stored separate annotations for the same bill in each set.
            var old=new List<(string Number,string Set,string Text)>();
            foreach(var node in data["listSets"]!.AsArray())
            {
                var set=node!.AsObject();
                if(set.Remove("notes",out var legacy) && legacy!=null)
                    foreach(var (bill,text) in legacy.AsObject())
                        if(!string.IsNullOrWhiteSpace((string?)text))
                            old.Add((Settings.BillNumber(bill),(string)set["name"]!,((string)text!).Trim()));
            }
            book=data.Deserialize<ListSettings>(Settings.Json)??throw new ArgumentException("Invalid list settings.");
            foreach(var group in old.GroupBy(n=>n.Number))
            {
                var distinct=group.DistinctBy(n=>n.Text).ToArray();
                book.Notes.TryAdd(group.Key,distinct.Length==1 ? distinct[0].Text :
                    string.Join(" / ",distinct.Select(n=>$"{n.Set}: {n.Text}")));
            }
        }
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
        var normalized=book.ListSets.Select(s=>s.Normalize()).GroupBy(s=>s.Name,StringComparer.OrdinalIgnoreCase)
            .Select(group=>{
                var first=group.First();
                if(group.Skip(1).Any(s=>s.Name!=first.Name || s.Prompt!=first.Prompt ||
                    !first.SearchTerms.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(s.SearchTerms) ||
                    !first.WatchList.ToHashSet().SetEquals(s.WatchList) || !first.IgnoreList.ToHashSet().SetEquals(s.IgnoreList)))
                    throw new ArgumentException($"Conflicting definitions for list set '{first.Name}'.");
                return first;
            }).ToArray();
        book=book with { ListSets=normalized };
        if(book.SchemaVersion<11)
        {
            using var stream=typeof(ListSettings).Assembly.GetManifestResourceStream("WALeg.defaults.json")!;
            var defaults=JsonSerializer.Deserialize<ListSettings>(stream,Settings.Json)!;
            var builtins=defaults.ListSets.ToDictionary(s=>s.Name,StringComparer.OrdinalIgnoreCase);
            {
                var starters=defaults.ListSets.Where(s=>(book.SchemaVersion<10 && s.Name=="School Legislation") || (book.SchemaVersion<9 && s.Name=="All Bills") || (book.SchemaVersion<8 && defaults.ListSets.Skip(9).Contains(s)) || (book.SchemaVersion<7 && s.Name is ("Law Offices" or "Constitutional Review")) ||
                    (book.SchemaVersion<2 && s.Name is ("Gender" or "Sheriff" or "Firearms / 2A")));
                var missing=starters.Where(s=>!book.ListSets.Any(old=>old.Name.Equals(s.Name,StringComparison.OrdinalIgnoreCase)));
                book=book with { ListSets=book.ListSets.Concat(missing).ToArray() };
            }
            book=SchoolSetMigration.Apply(book,defaults);
            if(book.SchemaVersion<6)
            {
                using var prior=typeof(ListSettings).Assembly.GetManifestResourceStream("WALeg.legacy-prompts.json")!;
                var shipped=JsonSerializer.Deserialize<HashSet<string>>(prior)!;
                bool IsStock(string value) => shipped.Contains(value.Trim().ReplaceLineEndings("\n"));
                book=book with {
                    Prompt=IsStock(book.Prompt) ? defaults.Prompt : book.Prompt,
                    ListSets=book.ListSets.Select(set=>
                        builtins.TryGetValue(set.Name,out var builtin) && IsStock(set.Prompt??book.Prompt)
                            ? set with {Prompt=builtin.Prompt} : set).ToArray() };
            }
        }
        if(book.SchemaVersion<5 && book.Model=="gpt-4.1-mini")
            book=book with {Model="gpt-6-luna"};
        if(book.Effects==null || book.Effects.Values.Any(e=>!Scoring.Effects.Contains(e)))throw new ArgumentException("Unknown effect in settings.");
        book=book with{HiddenGridColumns=book.HiddenGridColumns??[],GridColumnOrder=book.GridColumnOrder??[],SchemaVersion=Math.Max(11,book.SchemaVersion)};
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
