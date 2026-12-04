// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetLegislationAffectingRcwCiteAsync(string biennium, string rcwCite, CancellationToken cancellation = default)
        => GetAsync("RcwCiteAffectedService.asmx/GetLegislationAffectingRcwCite", cancellation, ("biennium", biennium), ("rcwCite", rcwCite));

    public Task<XDocument> GetLegislationAffectingRcwAsync(string biennium, string rcwCite, CancellationToken cancellation = default)
        => GetAsync("RcwCiteAffectedService.asmx/GetLegislationAffectingRcw", cancellation, ("biennium", biennium), ("rcwCite", rcwCite));

}
