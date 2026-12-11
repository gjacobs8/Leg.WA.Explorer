using System.Text.RegularExpressions;

namespace WALeg.Review;

public static class BillReading
{
    // WA often underlines only the NEW SECTION heading. Keep its unmarked paragraphs too.
    public static string Changes(string html,int part=0)
    {
        var marked=Civic.Mark(html,true);
        var boundary=marked.Contains('\u001e') ? "\u001e" :
            @"(?im)(?=^[ \t]*(?:(?:\[ADDED: )?NEW SECTION\.?\]? *|Sec\. +\d+[a-z]?\.))";
        var pieces=new List<string>();
        foreach(var section in Regex.Split(marked,boundary)){
            var start=Regex.Replace(section.TrimStart(),@"^\[ADDED: ","");
            if(part!=2 && Regex.IsMatch(start,@"^(?:NEW SECTION\b|Sec\. +\d+[a-z]?\. +A new (?:section|chapter) is added)",RegexOptions.IgnoreCase)){
                pieces.Add(Regex.Replace(Regex.Replace(section,@"\[DELETED: [^\]]*\]"," "),@"\[ADDED: ([^\]]*)\]","$1"));
                if(part==1)continue;
                pieces.Add(Civic.ChangesOnly(section,"DELETED"));
            }else{
                if(part!=2)pieces.Add(Civic.ChangesOnly(section,"ADDED"));
                if(part!=1)pieces.Add(Civic.ChangesOnly(section,"DELETED"));
            }
        }
        return string.Join("\n",pieces.Where(x=>!string.IsNullOrWhiteSpace(x))).Trim();
    }
}

public record Sponsorship(string Party,string Line,string ShortLine){ public string[] FullNames {get;init;}=[]; }
public class SponsorIndex(IEnumerable<Person> members, Dictionary<string,Person[]>? sponsors=null)
{
    readonly Dictionary<string,Person> roster=members.DistinctBy(p=>p.Id).ToDictionary(p=>p.Id);
    static readonly Regex Authors=new(@"(?:\bBy\s*|originally sponsored by\s+)(Representatives?|Senators?)\s+(.+?)(?=;|\bPrefiled|\bRead first|\bAN ACT|\bReferred|\bby request|[)\r\n]|$)",RegexOptions.IgnoreCase);
    // A comma before a lone initial qualifies a surname, as in "Scott, S and Scott, J".
    // Other commas and the final conjunction separate sponsors.
    static readonly Regex AuthorSeparator=new(
        @"\s*,(?!\s*\p{L}\.?(?=\s*(?:,|$)|\s+and\b))\s*(?:and\s+)?|\s+and\s+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex TrailingInitial=new(@"^(.+?),\s*(\p{L})\.?$");
    static string Last(Person p)=>string.IsNullOrEmpty(p.LastName)?p.Name.Split(' ').Last():p.LastName;
    internal static string PartyCode(Person? person) => person?.Party?.Trim().ToUpperInvariant() switch {
        "D" or "DEMOCRAT" or "DEMOCRATIC" => "D",
        "R" or "REPUBLICAN" => "R",
        "I" or "IND" or "INDEPENDENT" => "i",
        _ => "—"
    };
    public static string Label(Person p){
        var code=PartyCode(p);
        return code=="—" ? "" : $" ({code})"+(p.District==""?"":" LD "+p.District);
    }
    public Sponsorship Describe(string header,string number){
        var m=Authors.Match(header);
        string chamber=m.Groups[1].Value.StartsWith("Rep",StringComparison.OrdinalIgnoreCase)?"House":"Senate";
        var official=sponsors?.GetValueOrDefault(number)?.Select(p=>roster.GetValueOrDefault(p.Id)??p).DistinctBy(p=>p.Id).ToArray()??[];
        var parties=new List<string>();
        var shortNames=new List<string>();
        var fullNames=new List<string>();
        void AddSponsor(Person? person,string surname){
            if(person!=null)fullNames.Add(person.Name);
            string code=PartyCode(person);
            parties.Add(code);
            shortNames.Add($"{surname} ({code})");
        }
        var labels=new List<string>();
        if(m.Success){
            foreach(var raw in AuthorSeparator.Split(m.Groups[2].Value)){
                string name=raw.Trim().TrimEnd('.');
                if(name=="")continue;
                var qualified=TrailingInitial.Match(name);
                string lookup=qualified.Success
                    ? qualified.Groups[2].Value+". "+qualified.Groups[1].Value.Trim()
                    : name;
                var options=(official.Length>0?official:roster.Values.AsEnumerable()).Where(p=>(p.Chamber==chamber||p.OtherChamber==chamber) &&
                    (lookup.Equals(Last(p),StringComparison.OrdinalIgnoreCase)||lookup.Equals(p.Name,StringComparison.OrdinalIgnoreCase)||
                     lookup.Equals(p.Name.FirstOrDefault()+". "+Last(p),StringComparison.OrdinalIgnoreCase))).ToArray();
                Person? found=options.Length==1?options[0]:null;
                labels.Add(name+(found==null?"":Label(found)));
                AddSponsor(found,found!=null?Last(found):qualified.Success?qualified.Groups[1].Value.Trim():name);
            }
        }
        if(labels.Count==0)
            foreach(var person in official)AddSponsor(person,Last(person));
        string party=parties.Count==0?"—":string.Concat(parties);
        string line=m.Success?m.Groups[1].Value+" "+string.Join(", ",labels):string.Join(", ",official.Select(p=>p.Name+Label(p)));
        return new(party,line,string.Join(", ",shortNames)){ FullNames=fullNames.ToArray() };
    }
    public static string Annotate(string text,string line){
        if(string.IsNullOrEmpty(line) || !(text.Contains("Representative")||text.Contains("Senator")))return text;
        var m=Authors.Match("By "+text);
        if(!m.Success || !line.StartsWith(m.Groups[1].Value,StringComparison.OrdinalIgnoreCase))return text;
        return text[..(m.Groups[1].Index-3)]+line+text[(m.Groups[2].Index+m.Groups[2].Length-3)..];
    }
    public async Task<Sponsorship> Read(BillText texts,Document doc,CancellationToken ct){
        string header;
        if(doc.Revision!=null && texts.ArchivedTextFile(doc) is {Exists:true} file){
            using var reader=file.OpenText();
            var buffer=new char[6000];
            header=new string(buffer,0,reader.ReadBlock(buffer,0,buffer.Length));
        }else header=await texts.ReadAsync(doc,ct);
        return Describe(header[..Math.Min(header.Length,6000)],Settings.BillNumber(doc.BillId));
    }
}
