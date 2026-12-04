// Generated from the official HTTP GET binding. Responses retain the complete XML schema.
using System.Xml.Linq;

namespace Washington.Legislature;

public sealed partial class LegislatureClient
{
    public Task<XDocument> GetDocumentsByClassAsync(string biennium, string documentClass, string namedLike, CancellationToken cancellation = default)
        => GetAsync("LegislativeDocumentService.asmx/GetDocumentsByClass", cancellation, ("biennium", biennium), ("documentClass", documentClass), ("namedLike", namedLike));

    public Task<XDocument> GetDocumentsAsync(string biennium, string namedLike, CancellationToken cancellation = default)
        => GetAsync("LegislativeDocumentService.asmx/GetDocuments", cancellation, ("biennium", biennium), ("namedLike", namedLike));

    public Task<XDocument> GetDocumentClassesAsync(string biennium, CancellationToken cancellation = default)
        => GetAsync("LegislativeDocumentService.asmx/GetDocumentClasses", cancellation, ("biennium", biennium));

    public Task<XDocument> GetAllDocumentsByClassAsync(string biennium, string documentClass, CancellationToken cancellation = default)
        => GetAsync("LegislativeDocumentService.asmx/GetAllDocumentsByClass", cancellation, ("biennium", biennium), ("documentClass", documentClass));

}
