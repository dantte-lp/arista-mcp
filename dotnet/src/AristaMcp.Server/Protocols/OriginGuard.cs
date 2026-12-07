using System.Net;

namespace AristaMcp.Server.Protocols;

public static class OriginGuard
{
    public static bool IsLocalOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) { return true; }
        if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out Uri? uri)) { return false; }
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) { return false; }
        string host = uri.Host;
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) { return true; }
        return IPAddress.TryParse(host, out IPAddress? ip) && IPAddress.IsLoopback(ip);
    }
}
