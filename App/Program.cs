using System.Text.Json;
using WALeg.Review;
using Washington.Legislature;

namespace WALeg.App;

internal static class Program
{
    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    internal static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WALeg");
    private const string Help = """
        WALeg — Washington bill review
        WALeg ui [--settings FILE]
        WALeg all [--biennium 2025-26] [--bill 1386] [--settings FILE] [--browse] [--json]
        WALeg export-notes --html DIRECTORY [--biennium 2025-26] [--settings FILE]
        WALeg sync-all [--biennium 2025-26] [--json]
        WALeg archive [--biennium 2025-26] [--bill 1386] [--browse] [--settings FILE] [--json]
        WALeg executive [--biennium 2025-26] [--days 14] [--browse]
        WALeg hearings [--biennium 2025-26] [--from YYYY-MM-DD] [--days 14] [--bill 1386] [--settings FILE] [--browse] [--json]
        WALeg score --bill 1386 --version 1386 [--biennium 2025-26] [--prompt TEXT] [--settings FILE]
        Add --revision ID to score an exact archived copy offline before sending it to OpenAI.
        --version is the document name printed for each match. score sends that version to OpenAI.
        --html DIRECTORY exports matching bills to a linked HTML index and individual bill pages.
        --set NAME selects a named list set. --watch-only limits a search to watched bill numbers.
        --changed-only searches additions, deletions and new sections. --sponsors adds party and district to JSON.
        --browse includes all eligible documents regardless of terms. Use --include-ignored to review ignored bills and notes.
        --json writes one JSON event per line. Exit 2 means incomplete retrieval or failure.
        """;

    public static async Task<int> Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try
        {
            string cmd = args.FirstOrDefault() ?? "ui";
            if (cmd is "help" or "--help" or "-h") { Console.WriteLine(Help); return 0; }
            string options = cmd switch {
                "export-notes" => "biennium settings html", "sync-all" => "biennium json", "ui" => "settings", "archive" => "settings biennium bill browse json", "hearings" or "executive" => "settings biennium bill from days browse json",
                "all" => "settings biennium bill browse json", "score" => "settings biennium bill version prompt revision",
                _ => throw new ArgumentException(Help) };
            if(cmd is "all" or "archive" or "hearings" or "executive") options+=" set watch-only include-ignored changed-only sponsors html";
            if(cmd=="score") options+=" set";
            var opt = new Dictionary<string,string>();
            for (int i=1; i<args.Length; i++)
            {
                string key = args[i].StartsWith("--") ? args[i][2..] : "";
                if (!options.Split(' ').Contains(key)) throw new ArgumentException($"Unknown option {args[i]} for {cmd}.");
                string val = "true";
                if (key is not ("browse" or "json" or "watch-only" or "include-ignored" or "changed-only" or "sponsors"))
                {
                    if (++i >= args.Length || args[i].StartsWith("--")) throw new ArgumentException($"Missing --{key} value.");
                    val = args[i];
                }
                opt.Add(key,val);
            }
            var appDir = new DirectoryInfo(AppContext.BaseDirectory);
            string profileDir = appDir.Name == "cli" && appDir.Parent?.Name == "run" ? appDir.Parent.FullName : appDir.FullName;
            string settingsPath = opt.GetValueOrDefault("settings") ?? Path.Combine(profileDir,"settings.json");

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            var texts = new BillText(http,Path.Combine(DataDir,"text"));
            var reviewer = new Reviewer(new LegislatureClient(http),texts);
            if(cmd=="sync-all")
            {
                bool partial=false;
                var sync=reviewer.Archive.SyncAllAsync(opt.GetValueOrDefault("biennium",Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow))[0]),stop.Token);
                await foreach(var update in sync)
                {
                    partial |= update.Kind=="warning";
                    if(opt.ContainsKey("json")) Console.WriteLine(JsonSerializer.Serialize(update,Wire));
                    else Console.WriteLine(update.Message);
                }
                return partial ? 2 : 0;
            }
            var raw=await File.ReadAllTextAsync(settingsPath);
            var book=ListSettings.Parse(raw);
            if(!raw.Contains("\"profileId\""))book=book with{ProfileId=Civic.Digest(Path.GetFullPath(settingsPath).ToUpperInvariant())};
            var settings=book.At(opt.GetValueOrDefault("biennium",Settings.Biennia(DateOnly.FromDateTime(Settings.PacificNow))[0])).For(opt.GetValueOrDefault("set"));
            var scoring = new Scoring(http,texts);
            if (cmd == "ui") { await BrowserUi.Run(book,reviewer,scoring,settingsPath,raw,stop.Token); return 0; }
            DateOnly today = DateOnly.FromDateTime(Settings.PacificNow);
            if(cmd=="export-notes")
            {
                if(!opt.TryGetValue("html",out var folder))throw new ArgumentException("export-notes requires --html DIRECTORY.");
                Console.WriteLine(await BillHtmlExport.WriteNotedAsync(folder,reviewer,opt.GetValueOrDefault("biennium",Settings.Biennia(today)[0]),settings,stop.Token));
                return 0;
            }
            var query = new Search(cmd == "score" ? (opt.ContainsKey("revision") ? "archive" : "all") : cmd,opt.GetValueOrDefault("biennium",Settings.Biennia(today)[0]),
                opt.TryGetValue("from",out var date) ? DateOnly.ParseExact(date,"yyyy-MM-dd") : today,
                opt.TryGetValue("days",out var days) ? int.Parse(days) : 14,opt.GetValueOrDefault("bill"),cmd=="score" || opt.ContainsKey("browse"),opt.ContainsKey("watch-only"),opt.GetValueOrDefault("revision"),opt.ContainsKey("include-ignored"),opt.GetValueOrDefault("version"),opt.ContainsKey("changed-only"),opt.ContainsKey("sponsors"));
            if (cmd=="score" && (query.Bill == null || !opt.ContainsKey("version"))) throw new ArgumentException("score requires --bill and --version.");
            List<Result>? export=opt.ContainsKey("html") ? [] : null;
            bool incomplete = false;
            await foreach (var u in reviewer.RunAsync(query,settings,stop.Token))
            {
                if (u.Kind=="warning") incomplete=true;
                if (cmd=="score")
                {
                    if (u.Kind=="warning") Console.Error.WriteLine(u.Message);
                    if (u.Result?.Document.Name != opt["version"]) continue;
                    if(opt.TryGetValue("revision",out var revision) && (u.Result.Document.Revision!=revision || u.Result.Document.Biennium!=query.Biennium)) continue;
                    var report = await scoring.ScoreAsync(u.Result.Document, settings with { Prompt = opt.GetValueOrDefault("prompt",settings.Prompt) },
                        Environment.GetEnvironmentVariable("OPENAI_API_KEY"),stop.Token);
                    Console.WriteLine(JsonSerializer.Serialize(report,Settings.Json));
                    return 0;
                }
                if(u.Result!=null)export?.Add(u.Result);
                if (opt.ContainsKey("json")) Console.WriteLine(JsonSerializer.Serialize(u,Wire));
                else if (u.Result is {} r)
                {
                    if(r.Note.Length>0) Console.WriteLine($"Note: {r.Note}");
                    Console.WriteLine($"{r.Document.BillId} | {r.Document.Biennium} | {r.Document.VersionLabel}\n{r.Document.Url}");
                    if (r.Title.Length > 0) Console.WriteLine(r.Title);
                    foreach (var hit in r.Hits) Console.WriteLine($"  {hit.Term}: {hit.Excerpt}");
                    foreach (var h in r.Hearings) Console.WriteLine($"  {h.TimePacific} PT | {h.Committee} | {h.Room} | {h.AgendaNote}");
                }
                else Console.Error.WriteLine(u.Message);
            }
            if (cmd=="score") throw new ArgumentException("No eligible bill document matched that version.");
            if(export is {Count:>0})Console.Error.WriteLine(BillHtmlExport.Write(opt["html"],export,opt.GetValueOrDefault("set",book.ActiveSet),scoring.Scores.Load(query.Biennium,settings)));
            return incomplete ? 2 : 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 130; }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 2; }
    }
}
