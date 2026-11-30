using Microsoft.Agents.AI;

namespace MafStarterChat.Services;

public sealed class ChatService(AIAgent agent, AgentSession session)
{
    public async Task<string> SendAsync(string message, CancellationToken cancellationToken = default)
    {
        AgentResponse response = await agent.RunAsync(message, session, cancellationToken: cancellationToken);
        return response.Text;
    }
}