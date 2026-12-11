# WALeg bill review

See [START-HERE.md](START-HERE.md) for the Legislative Desk dashboard, migration, monitoring, advanced search and review workflow.

WALeg searches Washington Legislature bill text in a native Windows WPF desktop app, from the command line or in a local browser. All three use the same .NET review engine and JSON settings.

## Run on Windows

1. The packaged Windows x64 desktop app includes .NET and SQLite. For the optional CLI/browser install the ASP.NET Core Runtime 10, or install the .NET 10 SDK to build the solution.
2. Extract the ZIP and open **run/WALeg.Desktop.exe** on 64-bit Windows. **WALeg-Desktop.cmd** launches the same app. In Visual Studio open **WALeg.sln** and choose **Desktop** as the startup project. **WALeg-UI.cmd** still opens the browser interface.
3. At startup choose the legislative year and search set. Check **Get latest bills before starting?** to sync the selected biennium before searching. Use **Select settings…** to open another profile.

## Automatic file repair

The first local search after upgrading checks indexed text files for the selected biennium. When a revision is missing, WALeg reconstructs its text from saved HTML or the corresponding SQLite row. If needed, it requests the official document and checks its SHA-256 hash against the archive entry. Full-text view can restore missing HTML on demand. Sync repairs matching documents in the original revision folder. If the Legislature has replaced the original, WALeg preserves the historical record and saves changed documents as new revisions during sync. An incomplete index retries after 15 minutes on a subsequent search or on the next sync.

## Local bill versions

The default folder on Windows is **%LOCALAPPDATA%/WALeg/Bills**. **Open Bills folder** opens it in Explorer. Set **WALEG_BILLS_DIR** to an absolute directory before launching to choose a different location for all three interfaces.

Each revision lives under **Bills / biennium / bill number / UTC capture timestamp and identifier** with **bill.html**, **bill.txt**, and **metadata.json**. Metadata records the official bill ID, document name, version label, source URL, official modification time, capture time and SHA-256 of the decoded HTML. Different biennia can reuse a number. Existing bill-number-first folders are readable offline and move to the new layout on the next sync.

**Sync all bills** loads the selected biennium’s official Bills catalog and archives every numbered bill document, including substitutes and final versions. Sync ignores the search profile. A first full download can take time. Progress and individual retrieval failures appear in Activity. Repeat the command to check for revisions.


Only one sync can write an archive at a time. Local searches read the last published index while sync is running. Partial retrievals are reported in Activity and at the CLI. Previously saved versions survive an empty feed or a retrieval failure. If a run is interrupted, the next sync recovers completed copies before publishing the index.

## Command line

Run these from the extracted folder. In PowerShell prefix the launcher with .\ as shown.

```powershell
.\WALeg.cmd sync-all --biennium 2025-26
.\WALeg.cmd archive --bill 1386 --browse
.\WALeg.cmd hearings --days 14 --settings ".\my-settings.json"
.\WALeg.cmd all --biennium 2025-26
.\WALeg.cmd all --biennium 2025-26 --bill 1386
.\WALeg.cmd hearings --biennium 2025-26 --from 2025-01-20 --days 1 --bill 5062 --browse
.\WALeg.cmd all --bill 1386 --biennium 2025-26 --json > matches.jsonl
.\WALeg.cmd ui --settings ".\my-settings.json"
```

On macOS or Linux substitute `dotnet run/cli/WALeg.dll` for the Windows launcher. `help` lists all options. In Visual Studio open **WALeg.sln**, select **App** as the startup project, and run. Source builds use **App/settings.json**. The ready-to-run build uses **run/settings.json**. An explicit settings path is relative to your working directory.

## Reviewing a bill

The far-left column displays the shared bill note from the selected settings file. Right-click to watch or ignore a bill and enter a note. Select **Include ignored bills** to review their notes. Use **Edit lists…** to edit notes and the set’s OpenAI prompt. **Read full text** preserves official underlining and strikethrough. **View changes…** compares the displayed revision with the preceding available version. Without a predecessor it shows the official markup.

## Search behavior

- **Public hearings** defaults to the next 14 calendar days in Washington, including open written testimony windows from the previous day. It skips cancelled meetings and executive sessions. Historical date ranges are available for replay. Each result shows the committee, Pacific time, room, agenda note, and published version. A proposed substitute mentioned only in an agenda note can differ from the published bill linked in the results. Check the agenda note when reviewing hearing text.
- **All bills** queries the official Bills document class for one biennium, including original, substitute, engrossed and final versions. Search evaluates the newest published version per bill. Supply a bill number to narrow the query. The first biennium-wide search may download thousands of documents. The desktop updates the grid after filtering. Stop it in the UI or press Ctrl+C. Subsequent searches reuse texts cached by official URL and modification timestamp in your local application data folder under WALeg/text.
- **Search terms list** uses case-insensitive, literal whole words and phrases. Any one match qualifies. Whitespace can span lines. Add both singular and plural terms if needed. Each hit includes an excerpt from the document body. A blank search terms list or **--browse** includes the latest version of each eligible bill.
- **Ignore list** operates on the four-digit bill number during search and scoring. Archive sync downloads every tracked family. For example, **1386**, **HB 1386** and **SHB 1386** exclude the same bill family. Use the desktop migration to scope legacy lists and notes to one biennium.
- Retrieval failures are reported separately. The CLI returns 0 for a completed search, 2 for a failure or partial search, and 130 for keyboard cancellation. **--json** emits match, progress, warning and done records, one per line. Look at the final counts to distinguish a complete zero-match search from partial coverage.

## Search speed

**Full archive (local)** is the default desktop search scope. Select the biennium you downloaded and click **Search bills**. The first search after upgrading imports existing revisions into **Bills/search-sqlite/<biennium>.sqlite3** on your machine. Progress appears during import. Future syncs index new revisions automatically. SQLite FTS5 finds candidates for new words and phrases, and WALeg verifies exact matches and builds excerpts from the indexed text. Terms with punctuation or non-ASCII characters use the same exact matcher over stored text. To browse all eligible revisions, choose **All Bills**. The original revision folders remain available for full text and export.

**All bills (online)** still asks the Legislature for its current catalog. For documents with a matching official URL and modification timestamp it reuses the synced copy. Broad online searches can also reuse saved match results for versioned text. Downloading previously unseen bills still depends on the Legislature’s response time.

## Named lists and HTML export

Choose **School Legislation** for Washington K–12 duties, funding, board authority and deadlines. Use **Columns…** above the desktop grid to choose which columns to display and copy to Excel. Drag a column header to change its position. The selected settings file remembers both column order and visibility across restarts.

Choose **Gender**, **Sheriff**, **Firearms / 2A**, **Local Government**, **Parental Rights**, **Taxes**, **Law Offices**, **Constitutional Review**, or **Default** in the list set dropdown. There are 24 editable starter sets in total. Use **New set** to create another topic. **Edit lists** lets you rename the set and edit search terms, ignored bill numbers and watched bill numbers. The desktop saves changes into the currently selected settings file. Older single-list settings open as a Default set.

**Law Offices** looks for potential compliance changes for firms, lawyers and staff, including employer obligations. Verify effective dates and enacted text before relying on a result. This bill search does not monitor separate court rules, bar notices or agency rulemaking.

**Constitutional Review** checks for proposed Washington amendments and possible state and federal conflicts. Its bad-faith scenario tests how an official might abuse a power. The assessment separately considers defenses and safeguards. Both sets start with keyword matches. To review every available measure, select **All Bills** and clear other filters before searching. Scoring is optional and uses paid API requests.

Right-click a result to **Add to Ignore list** or **Add to Watch list** for the active set. Classification applies to the bill number within the selected biennium. Moving a bill to one list removes it from the opposite list in that set. Watch and ignore membership remains independent in each set. Bill notes are shared across sets, and selecting a set reruns the current search. Watched bills normally qualify even without a search term match. Changed text only still requires a match in altered text when a set has keywords. **Watched bills only** narrows results to just those numbers in the selected search scope. Sync still archives all eligible bills.

Choose **Export notes only…** to export the latest locally archived version of each annotated bill in the selected biennium, including ignored bills. The CLI equivalent is `WALeg.cmd export-notes --biennium 2025-26 --html Reports`. Each note appears on the HTML list and its bill page.

After a search, click **Export results…** and choose a destination. A new folder contains **index.html** and a local detail page for each bill in each biennium. The index and detail pages link to the official Legislature bill summary. Each exported version links to its official text. The desktop defaults to all search results, including bills without notes. You can choose visible dashboard rows only. Matching saved AI scores and rationales appear in the index. Each detail page adds analysis, supporting quotes, the model and review time. No API call is made. Desktop notes-only reports include public assignment notes as well as shared bill notes. Private review notes are excluded. To share it, send the whole folder. The browser interface downloads the same report as a ZIP. Example CLI command:

```powershell
.\WALeg.cmd archive --biennium 2025-26 --set "Local Government" --watch-only --html ".\Reports"
```

## WPF bill details and saved prompts

Select a result to see its matched excerpts. Check **Read full text** to see that revision’s complete text. Uncheck it to restore the excerpts. **Copy bill to clipboard** copies the full text of the selected revision in either view.

Each built-in set has an editable prompt in **Edit lists…**. Switching sets loads that prompt. Opening an older profile upgrades the original generic wording and keeps custom prompts. All built-in prompts ask for section references, supporting quotes and a 0–100 attention score.

In **Attention score**, select a saved prompt from the dropdown or choose **New prompt**. Enter a name and text, then click **Save prompt**. Select a saved prompt, edit its text, and save under the same name to update it. A different name saves a separate copy. The editable text shown in the window is used when scoring. Named prompts are shared across desktop profiles in **%LOCALAPPDATA%/WALeg/prompts.json**; the settings profile supplies its own default.

## Optional attention scoring
 
The Windows and browser interfaces ask for confirmation before sending a scoring request estimated above $0.10 USD. No is the default. The desktop batch checks pending bills together and retains the usual batch confirmation. GPT-6 Luna estimates use local o200k_base token counts, a 5% margin plus 128 tokens, standard uncached pricing and the full 4,096-token output limit per assessment, including reasoning. For large batches the response allowance alone can trigger the warning. Actual charges can vary. Other models trigger confirmation because their pricing is unknown. The CLI has no interactive cost prompt.

**Score all bills** in the desktop app reviews the current results. Choose an unfiltered archive search to include the whole biennium. Confirm the bill count before making paid requests. Stop and resume at any time. Each completed report saves in %LOCALAPPDATA%/WALeg/Bills/scores.sqlite3. Searches restore the latest matching report by search set, bill revision, model and prompt. Ignored bills and saved results are skipped in batches. Single scoring requests a fresh review.

Sort by **Attention** to find consequential changes of either sign. **Effect** shows Beneficial, Harmful, Mixed, Neutral or Unclear. Select a row and open **Attention score** for reasoning and quotes. The prompts separate constitutional questions from natural law judgments.

The default scoring model is **gpt-6-luna**. Older profiles using **gpt-4.1-mini** switch to Luna when loaded. The next profile save records the upgrade.

Set **OPENAI_API_KEY** in the environment of the process that starts WALeg. Use an OpenAI API account with access to the model in settings. An API request may incur charges. Searching the Legislature works independently of scoring.

Click **Send to OpenAI for score** on a specific result, or run the score command. The prompt and the marked-up text of the named version are sent to the OpenAI Responses API with store set to false. The app requests a score from 0 to 100, a rationale and short supporting quotes. The score reflects the chosen prompt. Consult the linked official text for amendment typography and to verify quotations. An API error, including an overlong bill for the selected model, is reported without silently shortening the text.

```powershell
.\WALeg.cmd score --biennium 2025-26 --bill 1386 --version 1386 --prompt "Assess fiscal exposure for a small Washington city." > HB1386-review.json
```

To score a saved copy, add **--revision** followed by the exact archive revision ID in the search JSON (document.revision). The assessment uses that archived text. Copy the version name from search output, such as **1386** or **5062-S**. The JSON report identifies the document, URL, prompt, model and review time. Use **Download assessment** in the UI or redirect CLI output to keep a copy. The API key belongs in the environment and is never written into the profile or report.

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
dotnet test Tests -c Release
dotnet run --project Checks -c Release
dotnet run --project App -- ui
```

Checks use a deterministic HTTP fixture for full-text matches, ignore-list enforcement, caching, hearing selection, a status-history overload, and the OpenAI request and response path. No API key is required for these checks.

Run **Test-WALeg.cmd** on Windows with the .NET 10 SDK to build and run both suites. The Windows build includes a WPF DataGrid selection test running on an STA thread. Tests use synthetic data and temporary databases.

### Signing the Windows desktop release

1. Create an Azure Artifact Signing account, complete identity validation and create a Public Trust certificate profile.
2. In GitHub repository settings, create the `release` environment and restrict deployment branches to `main`. In Microsoft Entra, configure a federated credential on the app registration for this repository and environment. The subject is `repo:gjacobs8/Leg.WA.Explorer:environment:release` and the audience is `api://AzureADTokenExchange`. Grant that identity the **Artifact Signing Certificate Profile Signer** role on the profile.
3. In the GitHub environment, set the variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `SIGNING_ENDPOINT` (the account's regional URL), `SIGNING_ACCOUNT` and `SIGNING_PROFILE`.
4. Open **Actions → Windows desktop build → Run workflow**, choose **main**, and check **Sign the Windows executable**. Download **WALeg-Desktop-win-x64-signed** from the completed run. The job verifies the signature and timestamp before uploading the signed app. Pull requests and routine builds produce the existing unsigned test artifact.
