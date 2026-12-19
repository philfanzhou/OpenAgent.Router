namespace OpenAgent.Contracts.Conversation;

public interface ILlmInteractionStore
{
    /// <summary>
    /// 按租户和会话分页读取历史交互日志，按 StartedAt、CallIndex 升序返回。
    /// </summary>
    Task<IReadOnlyList<LlmInteractionRecord>> ListAsync(
        string tenantId,
        string conversationId,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
