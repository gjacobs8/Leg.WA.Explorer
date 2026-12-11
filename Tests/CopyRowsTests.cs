using WALeg.Desktop;
using Xunit;

namespace WALeg.Tests;

public class CopyRowsTests
{
    [Fact]
    public void ExcelClipboardKeepsEmptyColumnsUnicodeAndRowBoundaries()
    {
        string[][] rows = [["HB 1001", "", "Résumé\r\nFollow\tup"], ["SB 5029", "\"Quoted\"", ""]];
        Assert.Equal("HB 1001\t\tRésumé Follow up\r\nSB 5029\t\"\"\"Quoted\"\"\"\t", SpreadsheetRows.Format(rows));
    }
}
