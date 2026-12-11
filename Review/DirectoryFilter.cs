namespace WALeg.Review;

public static class DirectoryFilter
{
    public const string All = "ALL";

    public static string SponsorLabel(Person person)
    {
        var name = person.Name.Trim();
        var last = string.IsNullOrWhiteSpace(person.LastName) ? name.Split(' ')[^1] : person.LastName;
        var first = name.EndsWith(last,StringComparison.OrdinalIgnoreCase) ? name[..^last.Length].Trim() : "";
        var label = first.Length == 0 ? name : $"{last}, {first}";
        return label.Length == 0 ? "" : $"{label} ({SponsorIndex.PartyCode(person)})";
    }

    public static string Term(string text,bool sponsor)
    {
        text=text.Trim();
        if(text.Equals(All,StringComparison.OrdinalIgnoreCase))return "";
        if(!sponsor || !text.EndsWith(')'))return text;
        int party=text.LastIndexOf(" (",StringComparison.Ordinal);
        if(party<0)return text;
        var name=text[..party].Split(", ",2,StringSplitOptions.None);
        return name.Length==2 ? name[1]+" "+name[0] : name[0];
    }
}
