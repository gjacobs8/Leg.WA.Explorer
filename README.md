# WALeg bill review

WALeg searches Washington Legislature bill text in a native Windows WPF desktop app, from the command line or in a local browser. All three use the same .NET review engine and JSON settings.

## Run on Windows

1. Install the **.NET 10 SDK** on Windows, or install the **.NET 10 Desktop Runtime** for WPF and the **ASP.NET Core Runtime 10** for the CLI/browser. Download from https://dotnet.microsoft.com/download/dotnet/10.0.
2. Extract the ZIP and open **run/WALeg.Desktop.exe** on 64-bit Windows. **WALeg-Desktop.cmd** launches the same app. In Visual Studio open **WALeg.sln** and choose **Desktop** as the startup project. **WALeg-UI.cmd** still opens the browser interface.
3. To download a complete biennium, choose **Full archive (local)**, select a biennium (for example **2025-26**), and click **Sync all 2025-26 bills**. Search the results with **Full archive (local)**. To download the current prefiled list, select **Prefiled (local)** and click **Sync prefiled bills**. The button names the active download until it finishes or you stop it. Then choose **Prefiled (local)** and **Search bills**. Use **Select settings…** for an alternate JSON profile. Select a row and click **Read full text** to read that archived copy. **Full archive (local)** also includes bills that have left prefiling.

## Local bill versions

The default folder on Windows is **%LOCALAPPDATA%/WALeg/Bills**. **Open Bills folder** opens it in Explorer. Set **WALEG_BILLS_DIR** to an absolute directory before launching to choose a different location for all three interfaces.

Each revision lives under **Bills / biennium / bill number / UTC capture timestamp and identifier** with **bill.html**, **bill.txt**, and **metadata.json**. Metadata records the official bill ID, document name, version label, source URL, official modification time, capture time and SHA-256 of the decoded HTML. Different biennia can reuse a number. Existing bill-number-first folders are readable offline and move to the new layout on the next sync. The local index records current prefiled membership at the last sync.

**Sync all bills** loads the selected biennium’s official Bills catalog and archives every numbered bill document, including substitutes and final versions. Sync ignores the search profile. A first full download can take time. Progress and individual retrieval failures appear in Activity. Repeat the command to check for revisions.

**Sync prefiled bills** fetches the current prefiled feed and revisits previously tracked families for new published versions, including after introduction. It ignores search terms, watch lists and ignore lists. A named substitute or a change to an existing document is captured separately. HTTP validators and content hashes avoid duplicate copies on repeated runs. Only revisions available when a sync runs can be captured. The biennium selector applies to all four search scopes. It opens on the newest period and lists earlier periods back to 1991–92. On December 1 of each even-numbered year (Pacific time), the upcoming biennium becomes the default for prefiling. Sync still checks all tracked families. Both local scopes search every captured revision of eligible bills in the selected biennium. A profile change takes effect on your next search, without a download.

Only one sync can write an archive at a time. Local searches read the last published index while sync is running. Partial retrievals are reported in Activity and at the CLI. Previously saved versions survive an empty feed or a retrieval failure. If a run is interrupted, the next sync recovers completed copies before publishing the index.

## Command line

Run these from the extracted folder. In PowerShell prefix the launcher with .\ as shown.

```powershell
.\WALeg.cmd sync-all --biennium 2025-26
.\WALeg.cmd sync-prefiled
.\WALeg.cmd prefiled
.\WALeg.cmd archive --bill 1386 --browse
.\WALeg.cmd hearings --days 14 --settings ".\my-settings.json"
.\WALeg.cmd all --biennium 2025-26
.\WALeg.cmd all --biennium 2025-26 --bill 1386
.\WALeg.cmd hearings --biennium 2025-26 --from 2025-01-20 --days 1 --bill 5062 --browse
.\WALeg.cmd all --bill 1386 --biennium 2025-26 --json > matches.jsonl
.\WALeg.cmd ui --settings ".\my-settings.json"
```

On macOS or Linux substitute `dotnet run/cli/WALeg.dll` for the Windows launcher. `help` lists all options. In Visual Studio open **WALeg.sln**, select **App** as the startup project, and run. Source builds use **App/settings.json**. The ready-to-run build uses **run/settings.json**. An explicit settings path is relative to your working directory.

## Search behavior

- **Prefiled** searches locally using membership at the most recent sync. **Archive** searches all tracked families in the selected biennium.
- **Public hearings** defaults to the next 14 calendar days in Washington, including the rest of today. It skips cancelled meetings and executive sessions. Historical date ranges are available for replay. Each result shows the committee, Pacific time, room, agenda note, and published version. A proposed substitute mentioned only in an agenda note can differ from the published bill linked in the results. Check the agenda note when reviewing hearing text.
- **All bills** queries the official Bills document class for one biennium, including original, substitute, engrossed and final versions. Results are per published version so earlier wording remains searchable. Supply a bill number to narrow the query. The first biennium-wide search may download thousands of documents. Results arrive while it runs. Stop it in the UI or press Ctrl+C. Subsequent searches reuse texts cached by official URL and modification timestamp in your local application data folder under WALeg/text.
- **Search terms list** uses case-insensitive, literal whole words and phrases. Any one match qualifies. Whitespace can span lines. Add both singular and plural terms if needed. Each hit includes an excerpt from the document body. A blank search terms list or **--browse** includes every eligible version.
- **Ignore list** operates on the four-digit bill number during search and scoring. Archive sync downloads every tracked family. For example, **1386**, **HB 1386** and **SHB 1386** exclude the same bill family. The ignore list applies to every biennium searched with that profile, including browsing and scoring.
- Retrieval failures are reported separately. The CLI returns 0 for a completed search, 2 for a failure or partial search, and 130 for keyboard cancellation. **--json** emits match, progress, warning and done records, one per line. Look at the final counts to distinguish a complete zero-match search from partial coverage.

## Search speed

**Full archive (local)** is the default desktop search scope. Select the biennium you downloaded and click **Search bills**. The first search after upgrading imports existing revisions into **Bills/search-sqlite/<biennium>.sqlite3** on your machine. Progress appears during import. Future syncs index new revisions automatically. SQLite FTS5 finds candidates for new words and phrases, and WALeg verifies exact matches and builds excerpts from the indexed text. Terms with punctuation or non-ASCII characters use the same exact matcher over stored text. To browse all eligible revisions, check **Include bills without a search term match**. The original revision folders remain available for full text and export.

**All bills (online)** still asks the Legislature for its current catalog. For documents with a matching official URL and modification timestamp it reuses the synced copy. Broad online searches can also reuse saved match results for versioned text. Downloading previously unseen bills still depends on the Legislature’s response time.

## Named lists and HTML export

Choose **Local Government**, **Parental Rights**, **Taxes**, or **Default** in the list set dropdown. The first three include editable example search terms. Use **New set** to create another topic. **Edit lists** lets you rename the set and edit search terms, ignored bill numbers and watched bill numbers. The desktop saves changes into the currently selected settings file. Older single-list settings open as a Default set.

Right-click a result to **Add to Ignore list** or **Add to Watch list** for the active set. Classification applies to the bill number across revisions and selected biennia. Moving a bill to one list removes it from the opposite list in that set. Other sets are independent. Watched bills qualify even without a search term match. **Watched bills only** narrows results to just those numbers in the selected search scope. Sync still archives all eligible bills.

After a search, click **Export HTML…** and choose a destination. A new folder contains **index.html** and a local detail page for each bill in each biennium. The index and detail pages link to the official Legislature bill summary. Each exported version links to its official text. The export includes the displayed results, matching excerpts and hearing notes. To share it, send the whole folder. The browser interface downloads the same report as a ZIP. Example CLI command:

```powershell
.\WALeg.cmd archive --biennium 2025-26 --set "Local Government" --watch-only --html ".\Reports"
```

## WPF bill details and saved prompts

Select a result to see its matched excerpts. Check **Read full text** to see that revision’s complete text. Uncheck it to restore the excerpts. **Copy bill to clipboard** copies the full text of the selected revision in either view.

In **Concern score**, select a saved prompt from the dropdown or choose **New prompt**. Enter a name and text, then click **Save prompt**. Select a saved prompt, edit its text, and save under the same name to update it. A different name saves a separate copy. The editable text shown in the window is used when scoring. Named prompts are shared across desktop profiles in **%LOCALAPPDATA%/WALeg/prompts.json**; the settings profile supplies its own default.

## Optional concern scoring

Set **OPENAI_API_KEY** in the environment of the process that starts WALeg. Use an OpenAI API account with access to the model in settings. An API request may incur charges. Searching the Legislature works independently of scoring.

Click **Send to OpenAI for score** on a specific result, or run the score command. The prompt and the complete extracted text of the named version are sent to the OpenAI Responses API with store set to false. The app requests a score from 0 to 100, a rationale and short supporting quotes. The score reflects the chosen prompt. Consult the linked official text for amendment typography and to verify quotations. An API error, including an overlong bill for the selected model, is reported without silently shortening the text.

```powershell
.\WALeg.cmd score --biennium 2025-26 --bill 1386 --version 1386 --prompt "Assess fiscal exposure for a small Washington city." > HB1386-review.json
```

To score a saved copy, add **--revision** followed by the exact revision ID printed in local search output. The assessment uses that archived text. Copy the version name from search output, such as **1386** or **5062-S**. The JSON report identifies the document, URL, prompt, model and review time. Use **Download assessment** in the UI or redirect CLI output to keep a copy. The API key belongs in the environment and is never written into the profile or report.

## Reuse the DLL

Reference **Washington.Legislature/Washington.Legislature.csproj**, or reference **run/Washington.Legislature.dll** from a .NET 10 project. The class library exposes all 82 HTTP GET operations across the nine published ASMX services, with named string parameters matching the wire format and an optional CancellationToken. Methods return XDocument to preserve all service fields. The two GetSponsors operations are named LegislationGetSponsorsAsync and SponsorGetSponsorsAsync to identify their service.

```csharp
using Washington.Legislature;

using var http = new HttpClient();
var wa = new LegislatureClient(http);
var xml = await wa.GetLegislationAsync("2025-26", "1386");
var ns = LegislatureClient.Namespace;
foreach (var bill in xml.Root!.Elements(ns + "Legislation"))
    Console.WriteLine($"{bill.Element(ns + "BillId")?.Value}: {bill.Element(ns + "ShortDescription")?.Value}");
```

The class library covers Legislation, LegislativeDocument, CommitteeMeeting, CommitteeAction, Committee, Amendment, RcwCiteAffected, SessionLaw and Sponsor. Operation-specific parameters are visible in the corresponding .g.cs file. The HTTP client is caller-owned and reusable. Official contracts and samples are at https://wslwebservices.leg.wa.gov/.

## Build and verify

```text
dotnet build WALeg.sln -c Release
dotnet run --project Checks -c Release
dotnet run --project App -- ui
```

Checks use a deterministic HTTP fixture for full-text matches, ignore-list enforcement, caching, hearing selection, a status-history overload, and the OpenAI request and response path. No API key is required for these checks.
