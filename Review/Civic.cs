using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Data.Sqlite;

namespace WALeg.Review;

public record PeriodData(Dictionary<string,string> Notes,Dictionary<string,string[]> Watch,Dictionary<string,string[]> Ignore, Dictionary<string,string>? Effects=null);
public record Assignment(string Position="Undecided",string Priority="Normal",string Reviewer="",string Stage="Unreviewed",string Next="",string Due="",bool Submitted=false,string Private="",string Public="",string Version="");
public record Suppression(string Revision,string? Fingerprint);
public record MonitorPrefs(string Frequency="Off",int Threshold=80,string District="",string[]? Events=null,string SessionStart="",string Cutoffs="");
public record Observation(string Version,string Status,string Agenda,string Amendments,int? Score,string Fingerprint="",string Text="");
public sealed class Journal(string root)
{
    private SqliteConnection Open(){
        Directory.CreateDirectory(root);
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(root,"civic.sqlite3"),Pooling=false}.ToString());
        db.Open();using var cmd=db.CreateCommand();
        cmd.CommandText="CREATE TABLE IF NOT EXISTS civic(scope TEXT,k TEXT,v TEXT,PRIMARY KEY(scope,k))";cmd.ExecuteNonQuery();return db;
    }
    public Dictionary<string,T> Read<T>(string scope){
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT k,v FROM civic WHERE scope=$s";cmd.Parameters.AddWithValue("$s",scope);
        using var r=cmd.ExecuteReader();var result=new Dictionary<string,T>();
        while(r.Read())result[r.GetString(0)]=JsonSerializer.Deserialize<T>(r.GetString(1))!;
        return result;
    }
    public void Put<T>(string scope,string key,T data)=>Write(scope,new Dictionary<string,T>{{key,data}});
    public void Write<T>(string scope,Dictionary<string,T> data,bool replace=false){
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.Parameters.AddWithValue("$s",scope);
        if(replace){cmd.CommandText="DELETE FROM civic WHERE scope=$s";cmd.ExecuteNonQuery();}
        cmd.CommandText="INSERT OR REPLACE INTO civic VALUES($s,$k,$v)";
        var key=cmd.Parameters.Add("$k",SqliteType.Text);var value=cmd.Parameters.Add("$v",SqliteType.Text);
        foreach(var pair in data){key.Value=pair.Key;value.Value=JsonSerializer.Serialize(pair.Value);cmd.ExecuteNonQuery();}
        tx.Commit();
    }
}
public static class Civic
{
    public static string Digest(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    public static string Fingerprint(string s)=>Digest(Regex.Replace(s,@"\s+"," ").Trim());
    public static string BillUrl(Document doc)=>$"https://app.leg.wa.gov/billsummary/?BillNumber={Settings.BillNumber(doc.BillId)}&Year={doc.Biennium[..4]}";
    public static string Mark(string html,bool boundaries=false)
    {
        var dom=new HtmlParser().ParseDocument(html);
        var result=new StringBuilder();
        void Visit(INode node){
            if(boundaries && node is IComment comment && comment.Data.Contains("BeginningSection",StringComparison.OrdinalIgnoreCase))result.Append('\u001e');
            if(node is IText text){result.Append(text.Data);return;}
            if(node is not IElement e || e.LocalName is "script" or "style" or "iframe" or "object")return;
            var style=(e.GetAttribute("style")??"").ToLowerInvariant();
            var tag=e.LocalName;
            var mark=tag is "del" or "s" or "strike" || style.Contains("line-through")?"DELETED":
                tag is "u" or "ins" || style.Contains("underline")?"ADDED":null;
            if(mark!=null)result.Append("["+mark+": ");
            foreach(var child in e.ChildNodes)Visit(child);
            if(mark!=null)result.Append(']');
            if(tag is "div" or "br" or "p" or "li" or "tr" or "td" or "h1" or "h2")result.AppendLine();
        }
        if(dom.Body!=null)Visit(dom.Body);
        var body=Regex.Replace(result.ToString(),@"[\t \u00a0]+"," ").Trim();
        if(body.Length==0)throw new InvalidDataException("Empty bill markup.");
        return body;
    }
    public static string ChangesOnly(string body,string mode)=>string.Join(" ",Regex.Matches(body,@"\["+mode+@": ([^\]]*)\]").Select(m=>m.Groups[1].Value));
    public static int Urgency(IEnumerable<Hearing> events,DateTime now,DateTime? due=null){
        var next=events.Select(h=>h.Deadline(now)).Append(due).Where(x=>x>=now).Min();
        if(next==null)return 0;
        return (next.Value-now).TotalHours switch {<=6=>100,<=24=>95,<=48=>80,<=168=>60,_=>30};
    }
    public static string Calendar(Hearing h,string id,string url){
        var zone=TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        string Utc(DateTime t)=>TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(t,DateTimeKind.Unspecified),zone).ToString("yyyyMMdd'T'HHmmss'Z'");
        string Escape(string s)=>s.Replace("\\","\\\\").Replace("\r","").Replace("\n","\\n").Replace(",","\\,").Replace(";","\\;");
        return string.Join("\r\n",new[]{"BEGIN:VCALENDAR","VERSION:2.0","PRODID:-//WALeg//Agenda//EN","BEGIN:VEVENT","UID:"+Digest(id+h.TimePacific+h.Committee+h.Kind)+"@waleg","DTSTAMP:"+DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'"),"DTSTART:"+Utc(h.Start),"SUMMARY:"+Escape(id+" "+h.Kind+" • "+h.Committee),"LOCATION:"+Escape(h.Room),"DESCRIPTION:"+Escape(h.Summary),"URL:"+url,"BEGIN:VALARM","ACTION:DISPLAY","TRIGGER:-PT2H","DESCRIPTION:Check registration and agenda","END:VALARM","END:VEVENT","END:VCALENDAR",""});
    }
}
// OR groups of implicit or explicit AND operands. Quoted phrases, NOT and NEAR/n.
public sealed class ExpressionFilter
{
    private readonly List<List<Func<string,bool>>> groups=[[]];
    public ExpressionFilter(string expression){
        var tokens=Regex.Matches(expression,"\"[^\"]*\"|[^\\s]+").Select(m=>m.Value).ToArray();
        if(expression.Count(c=>c=='"')%2!=0)throw new ArgumentException("Unclosed phrase.");
        string Pattern(string t){
            if(t is "AND" or "OR" or "NOT" || t.StartsWith("NEAR/") || t.Trim('"','*').Length==0)throw new ArgumentException("Expected search term.");
            return @"(?<![\p{L}\d])"+Regex.Escape(t.Trim('"')).Replace(@"\*",@"[\p{L}\d]*").Replace(@"\ ",@"\s+")+@"(?![\p{L}\d])";
        }
        bool need=true;
        for(int i=0;i<tokens.Length;i++){
            if(tokens[i] is "OR" or "AND"){
                if(need)throw new ArgumentException("Missing left operand.");
                if(tokens[i]=="OR")groups.Add([]);need=true;continue;
            }
            bool negative=tokens[i]=="NOT";if(negative)i++;
            if(i>=tokens.Length)throw new ArgumentException("Missing search term.");
            string p=Pattern(tokens[i]);
            if(i+1<tokens.Length && tokens[i+1].StartsWith("NEAR/")){
                if(!int.TryParse(tokens[++i][5..],out var distance)||distance is <0 or >100 || ++i>=tokens.Length)throw new ArgumentException("Use term NEAR/10 term.");
                var b=Pattern(tokens[i]);string gap=@"\W+(?:\w+\W+){0,"+distance+"}";
                p="(?:"+p+gap+b+"|"+b+gap+p+")";
            }
            var rx=new Regex(p,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
            groups[^1].Add(body=>rx.IsMatch(body)!=negative);need=false;
        }
        if(need && tokens.Length>0)throw new ArgumentException("Incomplete expression.");
    }
    public bool Matches(string body)=>groups.Any(g=>g.All(test=>test(body)));
}
