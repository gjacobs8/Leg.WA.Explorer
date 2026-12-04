// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> SponsorGetSponsorsAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("SponsorService.asmx/GetSponsors", cancellation, ("biennium", biennium));

    public Task<XDocument> GetHouseSponsorsAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("SponsorService.asmx/GetHouseSponsors", cancellation, ("biennium", biennium));

    public Task<XDocument> GetSenateSponsorsAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("SponsorService.asmx/GetSenateSponsors", cancellation, ("biennium", biennium));

    public Task<XDocument> GetRequestersAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("SponsorService.asmx/GetRequesters", cancellation, ("biennium", biennium));

}
