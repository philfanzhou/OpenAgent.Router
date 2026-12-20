namespace OpenAgent.Contracts.Conversation;

public sealed class ConversationStoreOptions
{
    public const string SectionName = "ConversationStore";

    /// <summary>
    /// 会话标题截取的最大字符数。首轮用户消息截取前 N 个字符作为初始标题。默认 50。
    /// </summary>
    public int TitleTruncateLength { get; set; } = 50;
}
