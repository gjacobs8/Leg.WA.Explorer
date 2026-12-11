namespace WALeg.Desktop;

internal static class SpreadsheetRows
{
    internal static string Format(IEnumerable<IEnumerable<string>> rows) =>
        string.Join("\r\n", rows.Select(row => string.Join("\t", row.Select(Cell))));

    private static string Cell(string value)
    {
        // Keep the grid's one-cell-per-column shape when a note contains pasted text.
        var singleLine = value.ReplaceLineEndings(" ").Replace('\t', ' ').Replace("\0", "");
        return singleLine.StartsWith('"') ? "\"" + singleLine.Replace("\"", "\"\"") + "\"" : singleLine;
    }
}
