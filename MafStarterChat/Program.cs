using MafStarterChat.Agents;
using MafStarterChat.Configuration;
using MafStarterChat.Services;
using Microsoft.Extensions.Configuration;

try
{	
	// Explicit order (later wins): non-secret JSON defaults -> user secrets (API key) -> environment -> command line.
	// Host.CreateApplicationBuilder only adds user secrets in the Development environment, so the order is spelled out here.
	IConfiguration configuration = new ConfigurationBuilder()
		.SetBasePath(AppContext.BaseDirectory)
		.AddJsonFile("appsettings.json", optional: false)
		.AddUserSecrets<Program>(optional: true)
		.AddEnvironmentVariables()
		.AddCommandLine(args)
		.Build();

	AISettings settings;
	try
	{
		settings = AISettings.FromConfiguration(configuration);
	}
	catch (InvalidOperationException exception)
	{
		Console.Error.WriteLine($"Configuration error: {exception.Message}");
		Environment.ExitCode = 1;
		return;
	}

	var agent = new ChatAgentFactory(settings).Create();
	var session = await agent.CreateSessionAsync();
	var chat = new ChatService(agent, session);

	Console.WriteLine("MAF Starter Chat. Type exit to quit.");
	while (true)
	{
		Console.Write("User: ");
		string? message = Console.ReadLine();
		if (message is null || message.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
		{
			break;
		}

		if (string.IsNullOrWhiteSpace(message))
		{
			continue;
		}

		try
		{
			string response = await chat.SendAsync(message);
			Console.WriteLine($"Assistant: {response}");
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex.ToString(), "The request failed. Check your connection, API key, model access, and OpenRouter credits, then try again.");
		}
	}
}
catch (Exception)
{
	Console.Error.WriteLine("Unable to start the chat application. Check the configuration and try again.");
	Environment.ExitCode = 1;
}