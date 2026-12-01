using System.Text.Json;

namespace OpenAgent.Router.Middleware;

internal static class RouterCachePolicy
{
    /// <summary>The standard chat protocols ask for a stream with <c>"stream": true</c> in the body.</summary>
    internal static bool IsStreamingRequest(HttpRequest request, RequestBodySnapshot snapshot)
    {
        if (request.Headers.Accept.Any(value =>
            value?.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase) == true))
        {
            return true;
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(snapshot.CanonicalBody);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("stream", out JsonElement stream)
                && stream.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static bool IsStreamingContentType(string? contentType)
    {
        return contentType?.StartsWith(
            "text/event-stream",
            StringComparison.OrdinalIgnoreCase) == true
            || contentType?.StartsWith(
                "application/x-ndjson",
                StringComparison.OrdinalIgnoreCase) == true;
    }

    internal static bool IsSuccessful(int statusCode) => statusCode is >= 200 and < 300;
}
