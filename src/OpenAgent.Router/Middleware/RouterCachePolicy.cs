using System.Text.Json;

namespace OpenAgent.Router.Middleware;

internal static class RouterCachePolicy
{
    private const string EventStreamContentType = "text/event-stream";
    private const string NewLineDelimitedJsonContentType = "application/x-ndjson";
    private const string JsonContentType = "application/json";
    private const string NoStoreDirective = "no-store";
    private const string NoCacheDirective = "no-cache";
    private const string PublicDirective = "public";
    private const string PrivateDirective = "private";
    private const string VaryAuthorization = "authorization";
    private const string VaryCookie = "cookie";
    private const string VaryUserId = "x-user-id";
    private const string VaryConversationId = "x-conversation-id";
    internal const string ConversationHeader = "X-Conversation-Id";
    private const string StreamProperty = "stream";
    private const string FileIdsProperty = "fileIds";
    private const string ContextProperty = "context";
    private const string AgentIdProperty = "agentId";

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

    internal static bool IsQueryRequestCacheable(
        HttpRequest request,
        RequestBodySnapshot snapshot)
    {
        if (snapshot.IsOversized
            || snapshot.Digest.Length == 0
            || request.Headers[ConversationHeader].Count > 0
            || HasDirective(request.Headers.CacheControl, NoStoreDirective)
            || HasDirective(request.Headers.CacheControl, NoCacheDirective))
        {
            return false;
        }

        using JsonDocument document = JsonDocument.Parse(snapshot.CanonicalBody);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (root.TryGetProperty(FileIdsProperty, out JsonElement fileIds)
            && fileIds.ValueKind == JsonValueKind.Array
            && fileIds.GetArrayLength() > 0)
        {
            return false;
        }

        if (!root.TryGetProperty(ContextProperty, out JsonElement context)
            || context.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return true;
        }

        if (context.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (JsonProperty property in context.EnumerateObject())
        {
            if (!property.Name.Equals(AgentIdProperty, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsQueryResponseCacheable(HttpResponse response)
    {
        if (!IsSuccessful(response.StatusCode)
            || IsStreamingContentType(response.ContentType)
            || response.ContentType?.StartsWith(
                JsonContentType,
                StringComparison.OrdinalIgnoreCase) != true
            || response.Headers.SetCookie.Count > 0
            || !HasDirective(response.Headers.CacheControl, PublicDirective)
            || HasDirective(response.Headers.CacheControl, PrivateDirective)
            || HasDirective(response.Headers.CacheControl, NoStoreDirective)
            || HasDirective(response.Headers.CacheControl, NoCacheDirective))
        {
            return false;
        }

        string vary = response.Headers.Vary.ToString();
        return !vary.Contains(VaryAuthorization, StringComparison.OrdinalIgnoreCase)
            && !vary.Contains(VaryCookie, StringComparison.OrdinalIgnoreCase)
            && !vary.Contains(VaryUserId, StringComparison.OrdinalIgnoreCase)
            && !vary.Contains(VaryConversationId, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasDirective(string? values, string directive)
    {
        if (string.IsNullOrWhiteSpace(values))
        {
            return false;
        }

        return values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(value => value.Equals(directive, StringComparison.OrdinalIgnoreCase)
                || value.StartsWith(directive + "=", StringComparison.OrdinalIgnoreCase));
    }
}
