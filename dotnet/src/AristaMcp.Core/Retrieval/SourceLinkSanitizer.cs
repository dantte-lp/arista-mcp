namespace AristaMcp.Core.Retrieval;

/// <summary>
/// Normalizes document source links to valid public HTTP/HTTPS addresses and drops
/// non-public schemes (e.g. <c>file://</c>, <c>repo://</c>, or local paths).
/// </summary>
public static class SourceLinkSanitizer
{
    public static string? NormalizePublicLink(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string candidate = raw.Trim();
        if (candidate.StartsWith("https:/", StringComparison.OrdinalIgnoreCase)
            && !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            candidate = string.Concat("https://", candidate.AsSpan(7));
        }
        else if (candidate.StartsWith("http:/", StringComparison.OrdinalIgnoreCase)
            && !candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            candidate = string.Concat("http://", candidate.AsSpan(6));
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        bool isHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttp || string.IsNullOrWhiteSpace(uri.Host) || uri.IsLoopback)
        {
            return null;
        }

        return uri.AbsoluteUri;
    }
}
