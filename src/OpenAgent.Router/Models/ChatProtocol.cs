namespace OpenAgent.Router.Models;

/// <summary>The standard chat wire protocols Router accepts and forwards unchanged.</summary>
public enum ChatProtocol
{
    ChatCompletions,
    Responses,
    Messages
}

public static class ChatProtocols
{
    private const string ChatCompletionsPath = "/v1/chat/completions";
    private const string ResponsesPath = "/v1/responses";
    private const string MessagesPath = "/v1/messages";

    private const string ChatCompletionsIdPrefix = "chatcmpl-";
    private const string ResponsesIdPrefix = "resp_";
    private const string MessagesIdPrefix = "msg_";

    public static string Path(ChatProtocol protocol) => Describe(protocol).Path;

    /// <summary>Prefix of the Router-issued chat ID, matching each protocol's own response ID style.</summary>
    public static string ChatIdPrefix(ChatProtocol protocol) => Describe(protocol).IdPrefix;

    public static bool IsChatPath(PathString path) =>
        Enum.GetValues<ChatProtocol>().Any(protocol => path.Equals(Path(protocol), StringComparison.OrdinalIgnoreCase));

    /// <summary>The endpoint path and issued-ID prefix of one protocol, resolved by a single dispatch.</summary>
    private static (string Path, string IdPrefix) Describe(ChatProtocol protocol) => protocol switch
    {
        ChatProtocol.ChatCompletions => (ChatCompletionsPath, ChatCompletionsIdPrefix),
        ChatProtocol.Responses => (ResponsesPath, ResponsesIdPrefix),
        ChatProtocol.Messages => (MessagesPath, MessagesIdPrefix),
        _ => throw new ArgumentOutOfRangeException(nameof(protocol))
    };
}
