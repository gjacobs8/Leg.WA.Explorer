// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetCommitteesAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetCommittees", cancellation, ("biennium", biennium));

    public Task<XDocument> GetHouseCommitteesAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetHouseCommittees", cancellation, ("biennium", biennium));

    public Task<XDocument> GetSenateCommitteesAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetSenateCommittees", cancellation, ("biennium", biennium));

    public Task<XDocument> GetCommitteeMembersAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetCommitteeMembers", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetActiveCommitteesAsync(CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetActiveCommittees", cancellation);

    public Task<XDocument> GetActiveHouseCommitteesAsync(CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetActiveHouseCommittees", cancellation);

    public Task<XDocument> GetActiveSenateCommitteesAsync(CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetActiveSenateCommittees", cancellation);

    public Task<XDocument> GetActiveCommitteeMembersAsync(string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeService.asmx/GetActiveCommitteeMembers", cancellation, ("agency", agency), ("committeeName", committeeName));

}
