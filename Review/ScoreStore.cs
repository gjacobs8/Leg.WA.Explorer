using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace WALeg.Review;

// Assessments are user data. Keep them independent of the rebuildable search index.
public sealed class ScoreStore(string root)
{
    private string PathName => Path.Combine(root,"scores.sqlite3");

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(root);
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=PathName,Pooling=false}.ToString());
        try
        {
            db.Open();
            using var cmd=db.CreateCommand();
            cmd.CommandText="""
                CREATE TABLE IF NOT EXISTS scores(
                    biennium TEXT NOT NULL, rubric TEXT NOT NULL, document TEXT NOT NULL, report TEXT NOT NULL,
                    PRIMARY KEY(biennium,rubric,document))
                """;
            cmd.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    private static string Rubric(Settings settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("attention-markup-v2\n"+settings.Model+"\n"+settings.Prompt.ReplaceLineEndings("\n"))));

    public static string Key(Document doc) =>
        JsonSerializer.Serialize(new[]{doc.Biennium,doc.BillId,doc.Name,doc.Url,doc.Modified,doc.Revision});

    public Dictionary<string,Report> Load(string biennium,Settings settings)
    {
        var saved=new Dictionary<string,Report>();
        if(!File.Exists(PathName))return saved;
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT document, report FROM scores WHERE biennium=$period AND rubric=$rubric";
        cmd.Parameters.AddWithValue("$period",biennium);
        cmd.Parameters.AddWithValue("$rubric",Rubric(settings));
        using var reader=cmd.ExecuteReader();
        while(reader.Read())
            saved[reader.GetString(0)]=JsonSerializer.Deserialize<Report>(reader.GetString(1))!;
        return saved;
    }

    internal void Save(Report report,Settings settings)
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="INSERT OR REPLACE INTO scores(biennium,rubric,document,report) VALUES($period,$rubric,$doc,$report)";
        cmd.Parameters.AddWithValue("$period",report.Document.Biennium);
        cmd.Parameters.AddWithValue("$rubric",Rubric(settings));
        cmd.Parameters.AddWithValue("$doc",Key(report.Document));
        cmd.Parameters.AddWithValue("$report",JsonSerializer.Serialize(report));
        cmd.ExecuteNonQuery();
    }

    public static IEnumerable<Result> Pending(IEnumerable<Result> rows,Settings settings,IReadOnlyDictionary<string,Report> saved)
    {
        var ignored=settings.Blacklist.Select(Settings.BillNumber).ToHashSet();
        return rows.Where(row=>!ignored.Contains(Settings.BillNumber(row.Document.BillId)) &&
            !saved.ContainsKey(Key(row.Document))).DistinctBy(row=>Key(row.Document));
    }
}
