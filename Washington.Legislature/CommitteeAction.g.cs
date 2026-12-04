// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetDoPassByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetDoPassByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetDoPassWithAmendmentsByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetDoPassWithAmendmentsByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetDoPassWithAmendmentsToSubByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetDoPassWithAmendmentsToSubByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetInCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetInCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetMajorityReportByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetMajorityReportByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetMinorityReportByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetMinorityReportByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetReReferralByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetReReferralByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetReferredToAnotherCommitteeByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetReferredToAnotherCommitteeByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetReferredToCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetReferredToCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetCommitteeReferralsByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetCommitteeReferralsByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetCommitteeReferralsByBillAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetCommitteeReferralsByBill", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetRemovedFromCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetRemovedFromCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetDoPassSubstituteByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetDoPassSubstituteByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetWithoutRecommendationByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetWithoutRecommendationByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

    public Task<XDocument> GetCommitteeExecutiveActionsByBillAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetCommitteeExecutiveActionsByBill", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetLegislationReportedOutOfCommitteeAsync(string committeeName, string agency, string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetLegislationReportedOutOfCommittee", cancellation, ("committeeName", committeeName), ("agency", agency), ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationScheduledHearingsByCommitteeAsync(string biennium, string agency, string committeeName, CancellationToken cancellation = default)
        => GetAsync("CommitteeActionService.asmx/GetLegislationScheduledHearingsByCommittee", cancellation, ("biennium", biennium), ("agency", agency), ("committeeName", committeeName));

}
