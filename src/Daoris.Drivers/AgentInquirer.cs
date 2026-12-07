using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>Work's port over the agents: an ask by agent kind and account (its id) becomes the one inquiry, and its answer goes back as the
/// kernel's words.</summary>
public sealed class AgentInquirer(IAgents agents) : IInquirer
{
    public async Task<InquiryReply> InquireAsync(InquiryAsk ask, Func<string, Task> started, CancellationToken ct)
    {
        var answer = await Inquiries.AskAsync(agents, new Inquiry(new AgentId(ask.Agent), ask.Account is { } account ? new AccountId(account) : null,
            ask.WorkingDirectory, ask.Prompt, ask.Deadline, ask.Model, ask.Effort, started, new Seating(ask.Session, ask.Repo, ask.Role, ask.Patience ?? ask.Deadline)), ct);
        return new InquiryReply(answer.Outcome, answer.LastMessage, answer.Tier, answer.Raw, answer.Session);
    }
}
