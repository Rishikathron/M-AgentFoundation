using System.ClientModel;
using MafStarterChat.Configuration;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

namespace MafStarterChat.Agents;

public sealed class ChatAgentFactory(AISettings settings)
{
    public AIAgent Create()
    {
        var client = new OpenAIClient(
            new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions { Endpoint = settings.Endpoint });

        IChatClient chatClient = client.GetChatClient(settings.Model).AsIChatClient();
        return chatClient.AsAIAgent(
            name: "StarterAssistant",
            instructions: "You are a helpful, friendly assistant. Answer clearly and concisely.");
    }
}