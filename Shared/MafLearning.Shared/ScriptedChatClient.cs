using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace MafLearning.Shared;

/// <summary>
/// A FAKE LLM: an <see cref="IChatClient"/> whose answers come from your own C# function.
///
/// Why it exists (this is how real teams test and demo agents):
///   • deterministic  → the same input always gives the same output (unit tests, CI)
///   • free / offline → no API key, no quota, no network
///   • controllable   → you can force a tool call, a failure, a slow answer or a token count
///
/// The agent cannot tell the difference: ChatClientAgent only talks to IChatClient.
///
///   var llm = new ScriptedChatClient((messages, options) =>
///       ScriptedChatClient.Reply("Hello!", inputTokens: 10, outputTokens: 3));
///   AIAgent agent = llm.AsAIAgent(instructions: "...");
/// </summary>
public sealed class ScriptedChatClient : IChatClient
{
    private readonly Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> _responder;
    private readonly List<IReadOnlyList<ChatMessage>> _requests = [];
    private readonly Lock _gate = new();

    public ScriptedChatClient(Func<IReadOnlyList<ChatMessage>, ChatOptions?, ChatResponse> responder, string modelId = "scripted-model")
        : this((m, o, _) => Task.FromResult(responder(m, o)), modelId) { }

    public ScriptedChatClient(Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> responder, string modelId = "scripted-model")
    {
        _responder = responder;
        ModelId = modelId;
    }

    public string ModelId { get; }

    /// <summary>Number of requests the "model" received.</summary>
    public int CallCount { get { lock (_gate) return _requests.Count; } }

    /// <summary>Every request the "model" received — assert on these in tests.</summary>
    public IReadOnlyList<IReadOnlyList<ChatMessage>> Requests { get { lock (_gate) return [.. _requests]; } }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChatMessage> snapshot = [.. messages];
        lock (_gate) _requests.Add(snapshot);
        ChatResponse response = await _responder(snapshot, options, cancellationToken);
        response.ModelId ??= ModelId;
        return response;
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ChatResponse response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (ChatResponseUpdate update in response.ToChatResponseUpdates()) yield return update;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata("scripted", null, ModelId)
        : serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }

    // ── Helpers to build fake model answers ──────────────────────────────────────────────

    /// <summary>A plain text answer with (fake) token usage.</summary>
    public static ChatResponse Reply(string text, int inputTokens = 0, int outputTokens = 0) =>
        new(new ChatMessage(ChatRole.Assistant, text))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = inputTokens, OutputTokenCount = outputTokens, TotalTokenCount = inputTokens + outputTokens },
        };

    /// <summary>An answer in which the "model" asks to call a tool.</summary>
    public static ChatResponse CallTool(string toolName, IDictionary<string, object?>? arguments = null, string? callId = null) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(callId ?? $"call_{Guid.NewGuid():N}"[..13], toolName, arguments)]))
        {
            FinishReason = ChatFinishReason.ToolCalls,
        };

    /// <summary>The newest tool result in the conversation, or null if no tool has run yet.</summary>
    public static FunctionResultContent? LastToolResult(IReadOnlyList<ChatMessage> messages) =>
        messages.LastOrDefault() is { Role: var r } last && r == ChatRole.Tool
            ? last.Contents.OfType<FunctionResultContent>().LastOrDefault()
            : null;

    /// <summary>The newest user text in the conversation.</summary>
    public static string LastUserText(IReadOnlyList<ChatMessage> messages) =>
        messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
}
