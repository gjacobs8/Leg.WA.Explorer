// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetAmendmentsAsync(string year, CancellationToken cancellation = default)
        => GetAsync("AmendmentService.asmx/GetAmendments", cancellation, ("year", year));

}
