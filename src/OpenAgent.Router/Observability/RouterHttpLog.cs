using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;

namespace OpenAgent.Router.Observability;

/// <summary>
/// Formats HTTP request and response headers and bodies for diagnostic logging.
/// </summary>
/// <remarks>
/// Sensitive header values are redacted, carriage returns and line feeds are escaped,
/// and oversized header values and bodies are truncated before they reach a log sink.
/// </remarks>
internal static class RouterHttpLog
{
    private const int MaxHeaderValueLength = 512;
    private const int MaxBodyLength = 16 * 1024;
    private const string RedactedMarker = "[REDACTED]";
    private const string AuthorizationHeader = "Authorization";
    private const string ProxyAuthorizationHeader = "Proxy-Authorization";
    private const string CookieHeader = "Cookie";
    private const string SetCookieHeader = "Set-Cookie";
    private const string ApiKeyKeyword = "api-key";
    private const string ApiKeyCompactKeyword = "apikey";
    private const string SecretKeyword = "secret";
    private const string PasswordKeyword = "password";
    private const string TokenKeyword = "token";

    internal static string FormatRequestHeaders(HttpRequestMessage request)
    {
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers = request.Headers;
        if (request.Content != null)
        {
            headers = headers.Concat(request.Content.Headers);
        }

        return FormatHeaders(headers);
    }

    internal static string FormatResponseHeaders(HttpResponseMessage response)
    {
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers = response.Headers;
        if (response.Content != null)
        {
            headers = headers.Concat(response.Content.Headers);
        }

        return FormatHeaders(headers);
    }

    internal static string FormatResponseHeaders(IHeaderDictionary headers) =>
        FormatHeaders(headers.Select(header =>
            new KeyValuePair<string, IEnumerable<string>>(
                header.Key,
                header.Value.Select(value => value ?? string.Empty).ToArray())));

    internal static string FormatBody(string body)
    {
        string sanitized = body
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        return sanitized.Length <= MaxBodyLength
            ? sanitized
            : $"{sanitized[..MaxBodyLength]}... [truncated]";
    }

    private static string FormatHeaders(
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers) =>
        string.Join(
            "; ",
            headers
                .OrderBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                .Select(header =>
                    $"{header.Key}={string.Join(",", header.Value.Select(value => FormatHeaderValue(header.Key, value)))}"));

    private static string FormatHeaderValue(string name, string value)
    {
        if (IsSensitiveHeader(name))
        {
            return RedactedMarker;
        }

        string sanitized = value
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        return sanitized.Length <= MaxHeaderValueLength
            ? sanitized
            : $"{sanitized[..MaxHeaderValueLength]}... [truncated]";
    }

    private static bool IsSensitiveHeader(string name) =>
        name.Equals(AuthorizationHeader, StringComparison.OrdinalIgnoreCase)
        || name.Equals(ProxyAuthorizationHeader, StringComparison.OrdinalIgnoreCase)
        || name.Equals(CookieHeader, StringComparison.OrdinalIgnoreCase)
        || name.Equals(SetCookieHeader, StringComparison.OrdinalIgnoreCase)
        || name.Contains(ApiKeyKeyword, StringComparison.OrdinalIgnoreCase)
        || name.Contains(ApiKeyCompactKeyword, StringComparison.OrdinalIgnoreCase)
        || name.Contains(SecretKeyword, StringComparison.OrdinalIgnoreCase)
        || name.Contains(PasswordKeyword, StringComparison.OrdinalIgnoreCase)
        || name.Contains(TokenKeyword, StringComparison.OrdinalIgnoreCase);
}
