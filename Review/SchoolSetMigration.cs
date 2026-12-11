namespace WALeg.Review;

internal static class SchoolSetMigration
{
    private static readonly string[] EducationTerms =
        ["school district", "public schools", "school board", "curriculum", "education", "student", "students", "teacher", "superintendent"];
    private const string EducationIntro = "Compare effects on learners, families, teachers, local boards, funding and accountability.";

    internal static ListSettings Apply(ListSettings book, ListSettings defaults)
    {
        var education = book.ListSets.FirstOrDefault(s => s.Name == "Education");
        var school = book.ListSets.FirstOrDefault(s => s.Name == "School Legislation");
        if (education == null || school == null) return book;

        var standard = defaults.Find(school.Name);
        var comparer = StringComparer.OrdinalIgnoreCase;
        if (education.Prompt?.ReplaceLineEndings("\n") != EducationIntro + "\n\n" + defaults.Prompt ||
            !EducationTerms.ToHashSet(comparer).SetEquals(education.SearchTerms) ||
            school.Prompt != standard.Prompt) return book;

        var originalSchoolTerms = standard.SearchTerms.Except(new[] { "curriculum", "education", "student", "students", "teacher", "superintendent" }, comparer);
        var terms = school.SearchTerms.ToHashSet(comparer);
        if (!terms.SetEquals(originalSchoolTerms) && !terms.SetEquals(standard.SearchTerms)) return book;

        string[] Combine(IEnumerable<string> first, IEnumerable<string> second) =>
            first.Concat(second).Select(Settings.BillNumber).Distinct().ToArray();

        var watched = Combine(school.WatchList, education.WatchList);
        var ignored = Combine(school.IgnoreList, education.IgnoreList);
        if (watched.Intersect(ignored).Any()) return book;

        Dictionary<string,string[]> Merge(Dictionary<string,string[]> source)
        {
            var result = new Dictionary<string,string[]>(source);
            if (result.Remove(education.Name, out var previous))
                result[school.Name] = Combine(result.GetValueOrDefault(school.Name) ?? [], previous);
            return result;
        }

        var periods = new Dictionary<string,PeriodData>();
        foreach (var (period, data) in book.Periods)
        {
            var watch = Merge(data.Watch);
            var ignore = Merge(data.Ignore);
            if ((watch.GetValueOrDefault(school.Name) ?? []).Intersect(ignore.GetValueOrDefault(school.Name) ?? []).Any())
                return book;
            periods[period] = data with { Watch = watch, Ignore = ignore };
        }

        var combined = school with { SearchTerms = standard.SearchTerms, WatchList = watched, IgnoreList = ignored };
        return book with {
            ActiveSet = comparer.Equals(book.ActiveSet, education.Name) ? school.Name : book.ActiveSet,
            ListSets = book.ListSets.Where(s => s != education).Select(s => s == school ? combined : s).ToArray(),
            Periods = periods
        };
    }
}
