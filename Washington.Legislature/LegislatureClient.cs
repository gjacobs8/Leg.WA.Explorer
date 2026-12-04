using System.Xml.Linq;

namespace Washington.Legislature;

/// <summary>WA Legislative Web Services HTTP GET client. The caller owns the HttpClient.</summary>
public sealed partial class LegislatureClient(HttpClient http)
{
    public static readonly XNamespace Namespace = "http://WSLWebServices.leg.wa.gov/";
    public static Uri Endpoint { get; } = new("https://wslwebservices.leg.wa.gov/");

    private async Task<XDocument> GetAsync(string path, CancellationToken cancellation,
                                          params (string Key, string Value)[] parameters)
    {
        string query = string.Join("&", parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
        var url = new Uri(Endpoint, path + (query.Length == 0 ? "" : "?" + query));
        using var response = await http.GetAsync(url, cancellation);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        return await XDocument.LoadAsync(stream, LoadOptions.None, cancellation);
    }
}
