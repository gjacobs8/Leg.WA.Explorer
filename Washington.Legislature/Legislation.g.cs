// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetAmendmentsForYearAsync(string year, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetAmendmentsForYear", cancellation, ("year", year), ("billNumber", billNumber));

    public Task<XDocument> GetAmendmentsForBienniumAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetAmendmentsForBiennium", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetHearingsAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetHearings", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetLegislationByRequestNumberAsync(string biennium, string requestNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationByRequestNumber", cancellation, ("biennium", biennium), ("requestNumber", requestNumber));

    public Task<XDocument> GetRcwCitesAffectedAsync(string biennium, string billId, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetRcwCitesAffected", cancellation, ("biennium", biennium), ("billId", billId));

    public Task<XDocument> GetSessionLawChapterAsync(string biennium, string billId, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetSessionLawChapter", cancellation, ("biennium", biennium), ("billId", billId));

    public Task<XDocument> LegislationGetSponsorsAsync(string biennium, string billId, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetSponsors", cancellation, ("biennium", biennium), ("billId", billId));

    public Task<XDocument> GetRollCallsAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetRollCalls", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetCurrentStatusAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetCurrentStatus", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetLegislationTypesAsync(CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationTypes", cancellation);

    public Task<XDocument> GetTotalLegislationIntroducedByDateRangeAsync(string beginDate, string endDate, string legTypeId, string agencyId, string allVersions, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetTotalLegislationIntroducedByDateRange", cancellation, ("beginDate", beginDate), ("endDate", endDate), ("legTypeId", legTypeId), ("agencyId", agencyId), ("allVersions", allVersions));

    public Task<XDocument> GetLegislationAsync(string biennium, string billNumber, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislation", cancellation, ("biennium", biennium), ("billNumber", billNumber));

    public Task<XDocument> GetLegislationIntroducedSinceAsync(string sinceDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationIntroducedSince", cancellation, ("sinceDate", sinceDate));

    public Task<XDocument> GetPrefiledLegislationAsync(CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetPrefiledLegislation", cancellation);

    public Task<XDocument> GetLegislativeStatusChangesByBillNumberAsync(string biennium, string billNumber, string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislativeStatusChangesByBillNumber", cancellation, ("biennium", biennium), ("billNumber", billNumber), ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislativeStatusChangesByBillIdAsync(string biennium, string billId, string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislativeStatusChangesByBillId", cancellation, ("biennium", biennium), ("billId", billId), ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationHistoricalRecapCategoriesByLegislationNumberAsync(string biennium, string billNumber, string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationHistoricalRecapCategoriesByLegislationNumber", cancellation, ("biennium", biennium), ("billNumber", billNumber), ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislativeStatusChangesByDateRangeAsync(string biennium, string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislativeStatusChangesByDateRange", cancellation, ("biennium", biennium), ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationByYearAsync(string year, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationByYear", cancellation, ("year", year));

    public Task<XDocument> GetLegislationInfoIntroducedSinceAsync(string sinceDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationInfoIntroducedSince", cancellation, ("sinceDate", sinceDate));

    public Task<XDocument> GetPreFiledLegislationInfoAsync(CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetPreFiledLegislationInfo", cancellation);

    public Task<XDocument> GetHouseLegislationPassedHouseAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetHouseLegislationPassedHouse", cancellation, ("biennium", biennium));

    public Task<XDocument> GetHouseLegislationPassedSenateAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetHouseLegislationPassedSenate", cancellation, ("biennium", biennium));

    public Task<XDocument> GetSenateLegislationPassedSenateAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetSenateLegislationPassedSenate", cancellation, ("biennium", biennium));

    public Task<XDocument> GetSenateLegislationPassedHouseAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetSenateLegislationPassedHouse", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationPassedLegislatureAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedLegislature", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationPassedLegislatureWithinTimeFrameAsync(string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedLegislatureWithinTimeFrame", cancellation, ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationPassedHouseAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedHouse", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationPassedSenateAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedSenate", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationGovernorSignedAsync(string biennium, string agency, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationGovernorSigned", cancellation, ("biennium", biennium), ("agency", agency));

    public Task<XDocument> GetLegislationGovernorVetoAsync(string biennium, string agency, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationGovernorVeto", cancellation, ("biennium", biennium), ("agency", agency));

    public Task<XDocument> GetLegislationGovernorPartialVetoAsync(string biennium, string agency, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationGovernorPartialVeto", cancellation, ("biennium", biennium), ("agency", agency));

    public Task<XDocument> GetPublishedEnrolledLegislationAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetPublishedEnrolledLegislation", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationPassedHouseWithinTimeFrameAsync(string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedHouseWithinTimeFrame", cancellation, ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationPassedSenateWithinTimeFrameAsync(string beginDate, string endDate, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedSenateWithinTimeFrame", cancellation, ("beginDate", beginDate), ("endDate", endDate));

    public Task<XDocument> GetLegislationNotYetIntroducedInHouseOfOriginAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationNotYetIntroducedInHouseOfOrigin", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislationPassedOriginalBodyAndNotIntroducedInOppositeBodyAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislationPassedOriginalBodyAndNotIntroducedInOppositeBody", cancellation, ("biennium", biennium));

    public Task<XDocument> GetLegislativeBillListFeatureDataAsync(CancellationToken cancellation = default)
        => GetAsync("LegislationService.asmx/GetLegislativeBillListFeatureData", cancellation);

}
