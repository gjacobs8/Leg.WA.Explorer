// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetCommitteeMeetingsAsync(string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("CommitteeMeetingService.asmx/GetCommitteeMeetings", cancellation, ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetRevisedCommitteeMeetingsAsync(string changedSinceDate, CancellationToken cancellation = default)
        => GetAsync("CommitteeMeetingService.asmx/GetRevisedCommitteeMeetings", cancellation, ("changedSinceDate", changedSinceDate));

    public Task<XDocument> GetCommitteeMeetingItemsAsync(string agendaId, CancellationToken cancellation = default)
        => GetAsync("CommitteeMeetingService.asmx/GetCommitteeMeetingItems", cancellation, ("agendaId", agendaId));

}
