using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace WALeg.Review;

public static class BillHtmlExport
{
    private static string E(string value)=>WebUtility.HtmlEncode(value);
    private static string Link(string url,string text)=>$"<a href=\"{E(url)}\">{E(text)}</a>";
    private static string Page(string title,string contents)=>$$"""
        <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{{E(title)}}</title>
        <style>body{margin:2rem auto;max-width:64rem;padding:0 1rem;font:1rem/1.55 system-ui;color:#193c34}a{color:#135e50}article,li{margin:1rem 0}article{border-top:1px solid #ccd5cd}h1,h2{line-height:1.2}.note{white-space:pre-wrap;overflow-wrap:anywhere}blockquote{margin:0 0 1rem 1rem;white-space:pre-wrap}</style></head>
        <body><main><h1>{{E(title)}}</h1>{{contents}}</main></body></html>
        """;

    public static async Task<string> WriteNotedAsync(string parent,Reviewer reviewer,string biennium,Settings profile,CancellationToken ct,IReadOnlyDictionary<string,string>? publicNotes=null)
    {
        var notes=new Dictionary<string,string>(profile.Notes);
        if(publicNotes!=null)
            foreach(var (key,value) in publicNotes.Where(x=>!string.IsNullOrWhiteSpace(x.Value)))
                notes[key]=string.Join("\n",new[]{notes.GetValueOrDefault(key),value}.Where(v=>!string.IsNullOrWhiteSpace(v)));
        var numbers=notes.Where(p=>!string.IsNullOrWhiteSpace(p.Value)).Select(p=>p.Key).ToArray();
        if(numbers.Length==0)throw new InvalidOperationException("No bill notes in the selected settings file.");
        var filter=profile with{Whitelist=[],WatchList=numbers,Notes=notes};
        var query=new Search("archive",biennium,default,WatchOnly:true,IncludeIgnored:true);
        var results=new List<Result>();
        await foreach(var update in reviewer.RunAsync(query,filter,ct))
        {
            if(update.Kind=="warning")throw new InvalidOperationException(update.Message);
            if(update.Result is {} row)results.Add(row with{HumanEffect=profile.Effects.GetValueOrDefault(Settings.BillNumber(row.Document.BillId))});
        }
        if(results.Count==0)throw new InvalidOperationException($"No archived bills with notes for {biennium}.");
        ct.ThrowIfCancellationRequested();
        return Write(parent,results,$"Bills with notes · {biennium}",new ScoreStore(reviewer.Archive.Root).Load(biennium,profile));
    }

    private static string ReviewHtml(Report review,bool summary)
    {
        var a=review.Assessment;
        var html=new StringBuilder($"<section><h3>AI review · {E(review.SearchSet??"Earlier review")} · Attention {a.Score}/100 · {E(a.Direction)}</h3>");
        html.Append($"<p>Confidence {E(a.Confidence)} · {E(review.Model)} · {review.Created.UtcDateTime:yyyy-MM-dd HH:mm} UTC</p>");
        html.Append($"<p class='note'>{E(a.Rationale)}</p>");
        if(!summary){
            foreach(var (heading,value) in a.Sections??[])
                html.Append($"<h4>{E(heading)}</h4><p class='note'>{E(value)}</p>");
            if(a.Evidence.Length>0)html.Append("<h4>Supporting quotations</h4>");
            foreach(var quote in a.Evidence)html.Append($"<blockquote>{E(quote)}</blockquote>");
        }
        return html.Append("</section>").ToString();
    }

    public static string Write(string parent,IEnumerable<Result> results,string setName,IReadOnlyDictionary<string,Report>? scores=null)
    {
        var groups=results.GroupBy(r=>(r.Document.Biennium,Number:Settings.BillNumber(r.Document.BillId))).ToArray();
        if(groups.Length==0) throw new ArgumentException("Search for bills before exporting.");
        Directory.CreateDirectory(parent);
        string folder=Path.Combine(parent,$"WALeg-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");
        string temp=folder+".tmp";
        Directory.CreateDirectory(temp);
        try
        {
            var list=new StringBuilder($"<p>{E(setName)} · {groups.Length} bills</p><ul>");
            foreach(var group in groups)
            {
                var (biennium,num)=group.Key;
                if(!Regex.IsMatch(biennium,@"^[0-9]{4}-[0-9]{2}$")) throw new InvalidDataException("Invalid bill biennium.");
                string file=$"{biennium}-{num}.html";
                string official=Link($"https://app.leg.wa.gov/billsummary/?BillNumber={num}&Year={biennium[..4]}","Official bill page");
                var first=group.First();
                string title=$"{first.Document.BillId} ({biennium})";
                list.Append($"<li>{Link(file,title)} — {E(first.Title)} · {E(first.Document.VersionLabel)} · {official}");
                if(!string.IsNullOrWhiteSpace(first.Note))list.Append($"<div class='note'><strong>Note</strong> {E(first.Note)}</div>");
                if(first.SponsorLine.Length>0)list.Append($"<p>{E(first.Party)} · {E(first.SponsorLine)}</p>");
                if(first.HumanEffect!=null)list.Append($"<p><strong>Reviewer override · {E(first.HumanEffect)}</strong></p>");
                var reviews=group.Select(row=>scores?.GetValueOrDefault(ScoreStore.Key(row.Document))).OfType<Report>().ToArray();
                foreach(var review in reviews)list.Append(ReviewHtml(review,true));
                list.Append("</li>");
                var body=new StringBuilder($"<p>{Link("index.html","Back to bill list")} · {official}</p>");
                foreach(var r in group)
                {
                    var d=r.Document;
                    body.Append($"<article><h2>{E(d.VersionLabel)}</h2><p>{E(r.Title)}</p>");
                    if(!string.IsNullOrWhiteSpace(r.Note)) body.Append($"<p class='note'><strong>Note</strong> {E(r.Note)}</p>");
                    if(r.SponsorLine.Length>0)body.Append($"<p>{E(r.Party)} · {E(r.SponsorLine)}</p>");
                    if(r.HumanEffect!=null)body.Append($"<p><strong>Reviewer override · {E(r.HumanEffect)}</strong></p>");
                    if(scores?.GetValueOrDefault(ScoreStore.Key(d)) is {} review)body.Append(ReviewHtml(review,false));
                    if(r.Participation)body.Append("<p>"+Link("https://app.leg.wa.gov/CSI/","Committee sign-in and testimony")+" · "+Link("https://app.leg.wa.gov/committeeschedules/Home","Committee documents")+"</p>");
                    body.Append(Link(BillText.OfficialUri(d.Url).AbsoluteUri,"Official text for this version"));
                    foreach(var h in r.Hearings)body.Append($"<p>{E(h.TimePacific)} PT · {E(h.Committee)} · {E(h.Room)}<br>{E(h.AgendaNote)}</p>");
                    foreach(var hit in r.Hits)body.Append($"<p><strong>{E(hit.Term)}</strong></p><blockquote>{E(hit.Excerpt)}</blockquote>");
                    body.Append("</article>");
                }
                File.WriteAllText(Path.Combine(temp,file),Page(title,body.ToString()));
            }
            File.WriteAllText(Path.Combine(temp,"index.html"),Page("Washington bill review",list.Append("</ul>").ToString()));
            Directory.Move(temp,folder);
        }
        finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
        return Path.Combine(folder,"index.html");
    }
}
