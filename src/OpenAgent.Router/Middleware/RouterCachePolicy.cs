using System.Text.Json;

namespace OpenAgent.Router.Middleware;

internal static class RouterCachePolicy
{
    private const string EventStreamContentType = "text/event-stream";
    private const string NewLineDelimitedJsonContentType = "application/x-ndjson";
    internal const string ConversationHeader = "X-Conversation-Id";
    private const string StreamProperty = "stream";

    /// <summary>The standard chat protocols ask for a stream with <c>"stream": true</c> in the body.</summary>
    internal static bool IsStreamingRequest(HttpRequest request, RequestBodySnapshot snapshot)
    {
        if (request.Headers.Accept.Any(value =>
            value?.Contains(EventStreamContentType, StringComparison.OrdinalIgnoreCase) == true))
        {
            return true;
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(snapshot.CanonicalBody);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(StreamProperty, out JsonElement stream)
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
            EventStreamContentType,
            StringComparison.OrdinalIgnoreCase) == true
            || contentType?.StartsWith(
                NewLineDelimitedJsonContentType,
                StringComparison.OrdinalIgnoreCase) == true;
    }

    internal static bool IsSuccessful(int statusCode) => statusCode is >= 200 and < 300;
}
