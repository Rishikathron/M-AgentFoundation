// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 05 — HUMAN IN THE LOOP (tool approvals)                             ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    An IAutoFunctionInvocationFilter that asks the user, then either calls     ║
// ║    next(context) or sets context.Terminate / a custom result.                 ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • Wrap a sensitive tool: new ApprovalRequiredAIFunction(tool).             ║
// ║    • When the model wants to call it, the run STOPS and the response contains ║
// ║      a ToolApprovalRequestContent (what tool, which arguments).               ║
// ║    • Your app asks a human (UI, Teams, email...). Then you send               ║
// ║      request.CreateResponse(approved, reason) back in the SAME session.      ║
// ║    • Works across processes: serialize the session while waiting.             ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. The agent asks for approval before transferring money                   ║
// ║    2. A (simulated) human approves → the agent completes the task             ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 2 · 05 — Human in the loop");

var bank = new Bank();

AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
    name: "BankAssistant",
    instructions: "You help with banking. Use the tools. Answer in one sentence.",
    tools:
    [
        AIFunctionFactory.Create(bank.GetBalance),                                   // safe → runs automatically
        new ApprovalRequiredAIFunction(AIFunctionFactory.Create(bank.TransferMoney)), // sensitive → needs a human
    ]);

AgentSession session = await agent.CreateSessionAsync();
List<ToolApprovalRequestContent> pending = [];

await Ui.RunDemosAsync(
    ("Demo 1: The run pauses with an approval request", RequestAsync),
    ("Demo 2: The human decides → the run continues", ApproveAsync));

async Task RequestAsync()
{
    const string message = "Please transfer 250 dollars to Alice.";
    Ui.User(message);
    AgentResponse response = await agent.RunAsync(message, session);

    // Approval requests are ordinary content items inside the response messages.
    pending = response.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>().ToList();
    if (pending.Count == 0)
    {
        Ui.Agent(agent.Name!, response.Text);
        throw new InvalidOperationException("The model did not try to call the transfer tool.");
    }

    foreach (var request in pending)
    {
        var call = (FunctionCallContent)request.ToolCall;
        Ui.Warn($"APPROVAL NEEDED → {call.Name}({string.Join(", ", call.Arguments!.Select(a => $"{a.Key}={a.Value}"))})");
    }
    Ui.Info($"Money moved so far: {bank.Transfers.Count} transfer(s) — nothing happens without approval.");
}

async Task ApproveAsync()
{
    if (pending.Count == 0) throw new InvalidOperationException("Demo 1 must produce an approval request first.");

    // In a real app this is a button in a UI. Here a policy plays the human: approve ≤ 1000.
    List<AIContent> decisions = [];
    foreach (var request in pending)
    {
        var call = (FunctionCallContent)request.ToolCall;
        decimal amount = Convert.ToDecimal(call.Arguments!["amount"]?.ToString());
        bool approved = amount <= 1000;
        Ui.Info($"👩 Human reviewer: {(approved ? "APPROVED" : "REJECTED")} transfer of {amount}");
        decisions.Add(request.CreateResponse(approved, approved ? "Within limit" : "Over the 1000 limit"));
    }

    // Send the decisions back in the SAME session; the agent resumes where it paused.
    AgentResponse response = await agent.RunAsync(new ChatMessage(ChatRole.User, decisions), session);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(agent.Name!, response.Text);
    Ui.Info($"Transfers executed: {string.Join(", ", bank.Transfers)}");
}

public sealed class Bank
{
    public decimal Balance { get; private set; } = 5_000m;
    public List<string> Transfers { get; } = [];

    [Description("Gets the current account balance in dollars.")]
    public decimal GetBalance() => Balance;

    [Description("Transfers money to a person. Requires human approval.")]
    public string TransferMoney([Description("Recipient name")] string recipient, [Description("Amount in dollars")] decimal amount)
    {
        Balance -= amount;
        Transfers.Add($"{amount} → {recipient}");
        return $"Transferred {amount} dollars to {recipient}. New balance: {Balance}.";
    }
}
