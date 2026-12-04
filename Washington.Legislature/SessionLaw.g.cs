// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetSessionLawByBillAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("SessionLawService.asmx/GetSessionLawByBill", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetBillByChapterNumberAsync(string year, string session, string chapterNumber, CancellationToken cancellation = default)
        => GetAsync("SessionLawService.asmx/GetBillByChapterNumber", cancellation, ("year", year), ("session", session), ("chapterNumber", chapterNumber));

    public Task<XDocument> GetChapterNumbersByYearAsync(string year, CancellationToken cancellation = default)
        => GetAsync("SessionLawService.asmx/GetChapterNumbersByYear", cancellation, ("year", year));

    public Task<XDocument> GetSessionLawByBillIdAsync(string biennium, string billId, CancellationToken cancellation = default)
        => GetAsync("SessionLawService.asmx/GetSessionLawByBillId", cancellation, ("biennium", biennium), ("billId", billId));

    public Task<XDocument> GetSessionLawByInitiativeNumberAsync(string initiativeNumber, CancellationToken cancellation = default)
        => GetAsync("SessionLawService.asmx/GetSessionLawByInitiativeNumber", cancellation, ("initiativeNumber", initiativeNumber));

}
