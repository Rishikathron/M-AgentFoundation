using System.Runtime.CompilerServices;
using MafStarterChat.Configuration;
using MafStarterChat.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

var missingKeyConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["AI:Endpoint"] = "https://openrouter.ai/api/v1",
    ["AI:Model"] = "openai/gpt-4o-mini"
}).Build();

try
{
    AISettings.FromConfiguration(missingKeyConfiguration);
    throw new Exception("Missing API key was accepted.");
}
catch (InvalidOperationException exception) when (exception.Message.Contains("OPENROUTER_API_KEY"))
{
}

var client = new RecordingChatClient();
var agent = client.AsAIAgent(instructions: "Be helpful.");
var session = await agent.CreateSessionAsync();
var chat = new ChatService(agent, session);

await chat.SendAsync("Hi, my name is Rishi.");
string response = await chat.SendAsync("What is my name?");

if (response != "Your name is Rishi." || client.Requests.Count != 2 ||
    !client.Requests[1].Any(message => message.Role == ChatRole.User && message.Text.Contains("my name is Rishi")) ||
    !client.Requests[1].Any(message => message.Role == ChatRole.Assistant && message.Text.Contains("Hello Rishi")))
{
    throw new Exception("Conversation history was not sent with the second request.");
}

Console.WriteLine("Passed: missing-key validation and two-turn session history.");

sealed class RecordingChatClient : IChatClient
{
    public List<List<ChatMessage>> Requests { get; } = [];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Requests.Add(messages.ToList());
        string text = Requests.Count == 1 ? "Hello Rishi!" : "Your name is Rishi.";
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        throw new NotSupportedException();
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}