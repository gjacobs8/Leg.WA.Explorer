using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text.Json;
using WALeg.Review;

namespace WALeg.App;

internal sealed record SearchRequest(Search Query, JsonElement Profile);
internal sealed record ExportRequest(string SetName,Result[] Results,string? NotedBiennium=null,JsonElement? Profile=null);
internal sealed record ScoreRequest(string DocumentKey, JsonElement Profile, bool ConfirmCost=false);

internal record RefineRequest(string[] Keys,string Expression,int Part,string Sponsor,string Committee,bool Altered);
internal record SaveProfile(JsonElement Profile,string Stamp);
internal static class BrowserUi
{
    public static async Task Run(ListSettings settings, Reviewer reviewer, Scoring scoring,string path,string raw,CancellationToken ct)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        var docs = new ConcurrentDictionary<string,Document>();
        var assembly = Assembly.GetExecutingAssembly();
        using var reader = new StreamReader(assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n=>n.EndsWith("Interface.html")))!);
        string page = await reader.ReadToEndAsync(ct);
        app.Use(async (context,next) => {
            if (context.Request.Host.Host != "127.0.0.1" || (context.Request.Method == "POST" &&
                context.Request.Headers.Origin.ToString() != $"http://{context.Request.Host}"))
            { context.Response.StatusCode = 403; return; }
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            await next();
        });
        app.MapGet("/favicon.ico",()=>Results.Stream(assembly.GetManifestResourceStream("WALeg.ico")!,"image/x-icon"));
        app.MapGet("/", () => Results.Content(page,"text/html; charset=utf-8"));
        app.MapGet("/defaults", () => new { settings, stamp=Civic.Digest(raw), today = DateOnly.FromDateTime(Settings.PacificNow), biennia = Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow)) });
        app.MapPost("/profile",(JsonElement profile)=>{
            try { return Results.Ok(ListSettings.Parse(profile.GetRawText())); }
            catch(Exception ex){return Results.BadRequest(ex.Message);}
        });
        var gate=new object();
        app.MapPost("/save",(SaveProfile req)=>{
            lock(gate){
                try{
                    if(req.Stamp!=Civic.Digest(raw))return Results.Conflict("Another tab changed these settings. Download your copy before reloading.");
                    var updated=ListSettings.Parse(req.Profile.GetRawText());
                    raw=updated.Save(path,raw);
                    settings=updated;
                    return Results.Ok(new{stamp=Civic.Digest(raw),settings});
                }catch(Exception e){return Results.BadRequest(e.Message);}
            }
        });
        var journal=new Journal(reviewer.Texts.ArchiveRoot);
        app.MapGet("/filter-options",async (string period,string field,CancellationToken token)=>{
            if(!Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow)).Contains(period) || field is not ("sponsor" or "committee"))
                return Results.BadRequest("Unknown biennium or filter.");
            var options=await reviewer.Feed.FilterOptions(period,field,journal,token);
            return Results.Ok(options.Select(label=>new {label,term=DirectoryFilter.Term(label,field=="sponsor")}));
        });
        var metadata=new ConcurrentDictionary<string,(string Sponsors,string Committees)>();
        app.MapPost("/text",async (ScoreRequest req,CancellationToken token)=>{
            if(!docs.TryGetValue(req.DocumentKey,out var doc))return Results.BadRequest("Search again.");
            try{
                var body=Civic.Mark(await reviewer.Texts.ReadHtmlAsync(doc,token));
                return Results.Ok(body);
            }catch(Exception e) when(!token.IsCancellationRequested){return Results.BadRequest(e.Message);}
        });
        app.MapPost("/notes",(ScoreRequest req)=>{
            if(!docs.TryGetValue(req.DocumentKey,out var doc))return Results.BadRequest("Search again.");
            var profile=ListSettings.Parse(req.Profile.GetRawText());
            var work=journal.Read<Assignment>(profile.ProfileId+"/"+doc.Biennium+"/work");
            return Results.Ok(new{reports=scoring.Scores.History(doc),assignment=work.GetValueOrDefault(Settings.BillNumber(doc.BillId))});
        });
        app.MapPost("/refine",async (RefineRequest req,CancellationToken token)=>{
            try{
                var search=new DisplayedSearch(req.Expression,req.Part,req.Sponsor,req.Committee,req.Altered);
                var hits=new List<string>();
                foreach(var key in req.Keys.Distinct()){
                    if(!docs.TryGetValue(key,out var doc)||!metadata.TryGetValue(key,out var fields))return Results.BadRequest("Search again.");
                    if(await search.MatchesAsync(reviewer.Texts,doc,fields.Sponsors,fields.Committees,token))hits.Add(key);
                }
                return Results.Ok(hits);
            }catch(Exception e) when(!token.IsCancellationRequested){return Results.BadRequest(e.Message);}
        });
        app.MapPost("/search", async (SearchRequest req, HttpContext ctx) => {
            ctx.Response.ContentType = "application/x-ndjson";
            var token = ctx.RequestAborted;
            async Task Emit(object value) {
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(value,Program.Wire)+"\n",token);
                await ctx.Response.Body.FlushAsync(token);
            }
            try
            {
                if(req.Query.Mode is not ("archive" or "all" or "hearings" or "executive" or "sync-all"))throw new ArgumentException("Unknown search scope.");
                var profile=ListSettings.Parse(req.Profile.GetRawText()).At(req.Query.Biennium).For();
                var scores=scoring.Scores.Load(req.Query.Biennium,profile);
                var moves=journal.Read<Movement>(req.Query.Biennium+"/moves");
                var updates = req.Query.Mode=="sync-all" ? reviewer.Archive.SyncAllAsync(req.Query.Biennium,token)
                    : reviewer.RunAsync(req.Query with{ShowSponsors=true},profile,token);
                await Emit(new { kind = "progress", message = "Reading Washington Legislature records…" });
                await foreach (var u in updates)
                {
                    string? key = null;
                    if (u.Result is {} row)
                    {
                        key = row.Document.Biennium+"|"+row.Document.Url+"|"+row.Document.Modified+"|"+row.Document.Revision;
                        docs[key]=row.Document;
                        var move=moves.GetValueOrDefault(Settings.BillNumber(row.Document.BillId));
                        metadata[key]=(string.Join(" ",row.SponsorNames)+" "+row.SponsorLine+" "+move?.Sponsor,move?.Status+" "+move?.History+" "+string.Join(" ",row.Hearings.Select(h=>h.Committee)));
                        await Emit(new{u.Kind,u.Message,u.Result,key,sponsors=metadata[key].Sponsors,committees=metadata[key].Committees,url=Civic.BillUrl(row.Document),report=scores.GetValueOrDefault(ScoreStore.Key(row.Document))});
                        continue;
                    }
                    await Emit(new {u.Kind,u.Message,u.Result,key});
                }
            }
            catch (Exception e) when (!token.IsCancellationRequested) { await Emit(new { kind="error", message=e.Message }); }
        });
        app.MapPost("/export",async (ExportRequest req,CancellationToken ct)=>{
            string temp=Path.Combine(Path.GetTempPath(),"waleg-export-"+Guid.NewGuid());
            try
            {
                var period=req.NotedBiennium??req.Results.FirstOrDefault()?.Document.Biennium??throw new ArgumentException("No bills to export.");
                var profile=ListSettings.Parse(req.Profile?.GetRawText()??"{}").At(period);
                var exportProfile=profile.For();
                string index=req.NotedBiennium is null ? BillHtmlExport.Write(temp,req.Results,req.SetName,scoring.Scores.Load(period,exportProfile))
                    : await BillHtmlExport.WriteNotedAsync(temp,reviewer,req.NotedBiennium,exportProfile,ct,
                        journal.Read<Assignment>(profile.ProfileId+"/"+period+"/work").ToDictionary(x=>x.Key,x=>x.Value.Public));
                using var bytes=new MemoryStream();
                System.IO.Compression.ZipFile.CreateFromDirectory(Path.GetDirectoryName(index)!,bytes);
                return Results.File(bytes.ToArray(),"application/zip","WALeg-HTML.zip");
            }
            catch(Exception e){return Results.BadRequest(e.Message);}
            finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
        });
        app.MapPost("/score", async (ScoreRequest req, CancellationToken token) => {
            try
            {
                if (!docs.TryGetValue(req.DocumentKey, out var doc)) return Results.BadRequest("Run a search and select a bill version.");
                var profile=ListSettings.Parse(req.Profile.GetRawText()).At(doc.Biennium).For();
                if(!req.ConfirmCost && ScoringCost.Warning(await scoring.EstimateAsync([doc],profile,token)) is string warning)
                    return Results.Conflict(warning);
                return Results.Ok(await scoring.ScoreAsync(doc,profile,Environment.GetEnvironmentVariable("OPENAI_API_KEY"),token));
            }
            catch (Exception e) when (!token.IsCancellationRequested) { return Results.BadRequest(e.Message); }
        });
        await app.StartAsync(ct);
        string url = app.Urls.Single();
        Console.WriteLine($"WALeg is open at {url}. Press Ctrl+C to stop.");
        if (Environment.GetEnvironmentVariable("WALEG_NO_BROWSER") != "1")
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { /* The URL is printed for manual opening. */ }
        await app.WaitForShutdownAsync(ct);
    }
}
