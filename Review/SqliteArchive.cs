using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace WALeg.Review;

internal sealed class SqliteArchive : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly string biennium;
    private static readonly Regex Separators = new("[^a-z0-9]+", RegexOptions.Compiled);

    public SqliteArchive(string root, string period)
    {
        if (period.Length != 7 || !int.TryParse(period[..4], out int year) || Settings.Biennium(year) != period)
            throw new ArgumentException("Invalid biennium.");
        biennium = period;
        string folder = Path.Combine(root, "search-sqlite");
        Directory.CreateDirectory(folder);
        connection = new(new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(folder, period + ".sqlite3"), Pooling = false
        }.ToString());
        connection.Open();
        try
        {
            using var setup = Command("""
                PRAGMA journal_mode=WAL;
                CREATE TABLE IF NOT EXISTS versions(
                    id INTEGER PRIMARY KEY, revision TEXT UNIQUE, number TEXT, document TEXT, title TEXT,
                    body TEXT, ordinal INTEGER);
                CREATE INDEX IF NOT EXISTS by_ordinal ON versions(ordinal);
                CREATE INDEX IF NOT EXISTS by_number ON versions(number);
                CREATE VIRTUAL TABLE IF NOT EXISTS words USING fts5(tokens, content='');
                CREATE TABLE IF NOT EXISTS prefiled(number TEXT PRIMARY KEY);
                CREATE TABLE IF NOT EXISTS state(id INTEGER PRIMARY KEY, stamp TEXT);
                """);
            setup.ExecuteNonQuery();
        }
        catch { connection.Dispose(); throw; }
    }

    internal static string? CachedBody(string root,Document doc)
    {
        string path=Path.Combine(root,"search-sqlite",doc.Biennium+".sqlite3");
        if(!File.Exists(path))return null;
        using var db=new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource=path,Mode=SqliteOpenMode.ReadOnly,Pooling=false
        }.ToString());
        db.Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT body FROM versions WHERE revision=$revision AND number=$number";
        cmd.Parameters.AddWithValue("$revision",doc.Revision!);
        cmd.Parameters.AddWithValue("$number",Settings.BillNumber(doc.BillId));
        return cmd.ExecuteScalar() as string;
    }

    public void Dispose() => connection.Dispose();

    private SqliteCommand Command(string sql, SqliteTransaction? tx = null)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        return cmd;
    }

    private bool Current(string stamp, SqliteTransaction? tx = null)
    {
        using var cmd = Command("SELECT stamp FROM state WHERE id=1", tx);
        return Equals(cmd.ExecuteScalar(), stamp);
    }

    // Published snapshots are immutable and index.json is atomically replaced after sync.
    public async IAsyncEnumerable<Update> Refresh(BillText texts, Func<CancellationToken,Task<ArchiveIndex>> read,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var manifest = new FileInfo(Path.Combine(texts.ArchiveRoot, "index.json"));
        // Check previously indexed snapshots once after upgrading to archive repair.
        string stamp = $"repair1:{manifest.LastWriteTimeUtc.Ticks}:{manifest.Length}";
        if (Current(stamp)) yield break;
        using var pending=Command("SELECT stamp FROM state WHERE id=2");
        if(pending.ExecuteScalar() is string retry && retry.StartsWith(stamp+"|",StringComparison.Ordinal)
            && long.TryParse(retry.Split('|')[1],out long until) && DateTime.UtcNow.Ticks<until)
        {
            yield return new("warning","Some archived revisions could not be recovered. WALeg will retry in 15 minutes or on the next sync.");
            yield break;
        }
        yield return new("progress", $"Updating the SQLite search index for {biennium}…");
        using var tx = connection.BeginTransaction();
        if (Current(stamp, tx)) yield break;
        var index = await read(ct).ConfigureAwait(false);
        using var existing = Command("SELECT revision FROM versions", tx);
        var known = new HashSet<string>();
        using (var rows = existing.ExecuteReader())
            while (rows.Read()) known.Add(rows.GetString(0));
        var entries = index.Entries.Where(e => e.Doc.Biennium == biennium).ToArray();
        if (!known.IsSubsetOf(entries.Select(e => e.Doc.Revision!)))
        {
            // A restored or replaced archive can have a different set of revisions.
            using var reset = Command("DELETE FROM versions; INSERT INTO words(words) VALUES('delete-all')",tx);
            reset.ExecuteNonQuery();
            known.Clear();
        }
        using var insert = Command("""
            INSERT INTO versions(revision,number,document,title,body,ordinal)
            VALUES($revision,$number,$document,$title,$body,$ordinal);
            SELECT last_insert_rowid();
            """, tx);
        foreach (string key in new[]{"revision","number","document","title","body"})
            insert.Parameters.Add("$"+key, SqliteType.Text);
        insert.Parameters.Add("$ordinal", SqliteType.Integer);
        using var fts = Command("INSERT INTO words(rowid,tokens) VALUES($id,$tokens)", tx);
        fts.Parameters.Add("$id", SqliteType.Integer);
        fts.Parameters.Add("$tokens", SqliteType.Text);
        int failures = 0;
        for (int i=0; i<entries.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var doc = entries[i].Doc;
            bool indexed=known.Contains(doc.Revision!);
            string body = "", error = "";
            bool missing=!texts.ArchivedTextFile(doc).Exists;
            if(indexed && !missing)continue;
            if(missing)yield return new("progress",$"Restoring {doc.BillId} ({doc.Name})…");
            try
            {
                if(missing)await texts.RepairAsync(entries[i],ct).ConfigureAwait(false);
                if(indexed)continue;
                body = await texts.ReadAsync(doc,ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error = ex.Message; }
            if (error.Length != 0)
            {
                failures++;
                yield return new("warning", $"{doc.BillId} ({doc.Name}): {error}");
                continue;
            }
            insert.Parameters["$revision"].Value = doc.Revision!;
            insert.Parameters["$number"].Value = Settings.BillNumber(doc.BillId);
            insert.Parameters["$document"].Value = JsonSerializer.Serialize(doc);
            insert.Parameters["$title"].Value = Reviewer.Title(body, doc);
            insert.Parameters["$body"].Value = body;
            insert.Parameters["$ordinal"].Value = i;
            fts.Parameters["$id"].Value = insert.ExecuteScalar()!;
            // Use simple token boundaries to produce a superset of exact phrase matches.
            fts.Parameters["$tokens"].Value = Separators.Replace(body.ToLowerInvariant()," ");
            fts.ExecuteNonQuery();
            if ((i+1)%100==0) yield return new("progress",$"Indexing {biennium}: {i+1} of {entries.Length} revisions.");
        }
        using var clear = Command("DELETE FROM prefiled", tx);
        clear.ExecuteNonQuery();
        using var membership = Command("INSERT OR IGNORE INTO prefiled VALUES($n)", tx);
        membership.Parameters.Add("$n", SqliteType.Text);
        foreach (var bill in index.Current.Where(b => b.Biennium == biennium))
        {
            membership.Parameters[0].Value = bill.Number;
            membership.ExecuteNonQuery();
        }
        using var finish = Command("INSERT OR REPLACE INTO state VALUES(1,$stamp)",tx);
        finish.Parameters.AddWithValue("$stamp", failures==0 ? stamp : "");
        finish.ExecuteNonQuery();
        using var schedule=Command("INSERT OR REPLACE INTO state VALUES(2,$retry)",tx);
        schedule.Parameters.AddWithValue("$retry",failures==0 ? "" : $"{stamp}|{DateTime.UtcNow.AddMinutes(15).Ticks}");
        schedule.ExecuteNonQuery();
        ct.ThrowIfCancellationRequested();
        tx.Commit();
    }

    public IEnumerable<Update> Search(Search query, Settings profile, CancellationToken ct)
    {
        string[] terms = profile.Whitelist;
        var matcher = new TermMatcher(terms);
        // Punctuation, non-ASCII terms and very long lists use the exact matcher directly.
        bool indexed = terms.Length is >0 and <=128 && terms.All(t => Regex.IsMatch(t, @"^[A-Za-z0-9]+(?: [A-Za-z0-9]+)*$"));
        string candidates = indexed ? "SELECT rowid FROM words WHERE words MATCH $terms" : "SELECT id FROM versions";
        using var cmd = Command($"""
            WITH candidates AS ({candidates}), ranked AS (
              SELECT id,row_number() OVER (PARTITION BY number ORDER BY
                coalesce(nullif(json_extract(document,'$.Created'),''),json_extract(document,'$.Modified')) DESC,
                (json_extract(document,'$.Name') LIKE '%.SL') DESC,(json_extract(document,'$.Name') LIKE '%.PL') DESC,json_extract(document,'$.Modified') DESC,
                json_extract(document,'$.Name') DESC,revision DESC) AS position
              FROM versions WHERE ($only IS NULL OR number=$only) AND ($revision IS NULL OR revision=$revision))

            SELECT document,title,CASE WHEN $hasTerms AND id IN candidates THEN body END, CASE WHEN $sponsors THEN substr(body,1,6000) END
            FROM versions
            WHERE id IN (SELECT id FROM ranked WHERE position=1)
              AND ($includeIgnored OR number NOT IN (SELECT value FROM json_each($ignored)))
              AND (NOT $watchOnly OR number IN (SELECT value FROM json_each($watched)))
              AND (NOT $prefiled OR number IN prefiled)
              AND ($browse OR NOT $hasTerms OR id IN candidates OR number IN (SELECT value FROM json_each($watched)))
            ORDER BY ordinal DESC
            """);
        if (indexed) cmd.Parameters.AddWithValue("$terms",string.Join(" OR ",terms.Select(t=>"\""+t.ToLowerInvariant()+"\"")));
        cmd.Parameters.AddWithValue("$only", query.Bill==null ? DBNull.Value : Settings.BillNumber(query.Bill));
        cmd.Parameters.AddWithValue("$includeIgnored",query.IncludeIgnored);
        cmd.Parameters.AddWithValue("$revision",(object?)query.ExactRevision??DBNull.Value);
        cmd.Parameters.AddWithValue("$ignored",JsonSerializer.Serialize(profile.Blacklist.Select(Settings.BillNumber)));
        var watched = profile.WatchList.Select(Settings.BillNumber).ToHashSet();
        cmd.Parameters.AddWithValue("$watched",JsonSerializer.Serialize(watched));
        cmd.Parameters.AddWithValue("$watchOnly",query.WatchOnly);
        cmd.Parameters.AddWithValue("$prefiled",query.Mode=="prefiled");
        cmd.Parameters.AddWithValue("$sponsors",query.ShowSponsors);
        cmd.Parameters.AddWithValue("$browse",query.Browse);
        cmd.Parameters.AddWithValue("$hasTerms",terms.Length!=0);
        int count=0;
        using var reader=cmd.ExecuteReader();
        while(reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            var doc=JsonSerializer.Deserialize<Document>(reader.GetString(0))!;
            List<Hit> hits=reader.IsDBNull(2) ? [] : matcher.Find(reader.GetString(2));
            if(!query.Browse && terms.Length!=0 && hits.Count==0 && !watched.Contains(Settings.BillNumber(doc.BillId))) continue;
            count++;
            yield return new("match",doc.BillId,new(doc,reader.GetString(1),hits,[],profile.Notes.GetValueOrDefault(Settings.BillNumber(doc.BillId),"")){Header=reader.IsDBNull(3)?null:reader.GetString(3)});
        }
        reader.Close();
        using var total=Command("SELECT COUNT(*) FROM versions");
        long archived=(long)total.ExecuteScalar()!;
        string summary = archived==0 ? $"No archived revisions for {biennium}. Select a synced biennium or sync all bills for {biennium}."
            : $"{count} matching revisions from {archived} archived in {biennium}.";
        if (count==0 && archived>0) summary += query.Mode=="prefiled" ? " Try Full archive to include introduced bills." : " Check the active list and filters, or include bills without a search term match.";
        yield return new("done",summary);
    }
}
