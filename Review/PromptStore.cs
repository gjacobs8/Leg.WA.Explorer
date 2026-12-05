using System.Text.Json;

namespace WALeg.Review;

/// <summary>Named desktop scoring prompts shared across settings profiles.</summary>
public sealed class PromptStore(string path)
{
    public SortedDictionary<string,string> Read()
    {
        var prompts = new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return prompts;
        using var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
        var saved = JsonSerializer.Deserialize<Dictionary<string,string>>(file)
            ?? throw new InvalidDataException("Invalid saved prompts file.");
        foreach (var pair in saved) prompts.Add(pair.Key,pair.Value);
        return prompts;
    }

    public void Save(string name,string body)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(body))
            throw new ArgumentException("Enter a prompt name and prompt text.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var prompts=Read();
        prompts[name.Trim()]=body;
        string temp=path+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(prompts,Settings.Json));
            File.Move(temp,path,true);
        }
        finally { File.Delete(temp); }
    }
}
