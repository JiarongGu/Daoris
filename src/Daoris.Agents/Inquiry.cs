using System.Text;
using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>A question put to an agent that may read and change nothing: the agent (under the account, or any ready one; the model and effort
/// when named), where it reads, the words, and when the run is ended whatever it is doing. Started is told the run's conversation as soon as
/// the run exists.</summary>
public sealed record Inquiry(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt, TimeSpan Deadline, string? Model = null, string? Effort = null,
    Func<string, Task>? Started = null, Seating? For = null);

/// <summary>What came of it. Outcome is Pass when the run ended Done; LastMessage is the agent's last message as said (never interpreted
/// here); Tier is what ran; Raw is the agent's or the mechanism's words when the outcome is not Pass; Session is the run's conversation, when
/// one started.</summary>
public sealed record InquiryAnswer(Outcome Outcome, string LastMessage, string? Tier, string Raw, string? Session = null);

/// <summary>The one way to ask an agent a question: a Read-mode run with every permission ask denied, ended at the deadline.</summary>
public static class Inquiries
{
    public static async Task<InquiryAnswer> AskAsync(IAgents agents, Inquiry inquiry, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);

        Run reading;
        try
        {
            var asked = new StartRequest(inquiry.Agent, inquiry.Account, inquiry.WorkingDirectory, inquiry.Prompt, inquiry.Model, inquiry.Effort, null, [],
                (_, _) => Task.FromResult(PermissionVerdict.Deny("an inquiry reads and changes nothing")), RunMode.Read, OneShot: true);
            if (inquiry.For is { } seat && agents.Admit(asked, seat) is { } ticket) asked = asked with { Admitted = await ticket.GrantedAsync(ct) };   // a one-shot run awaits its place, its patience its own; the run's deadline starts at the grant
            deadline.CancelAfter(inquiry.Deadline);
            reading = await agents.StartAsync(asked, deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new InquiryAnswer(Outcome.TimedOut, "", null, "the agent did not start in time"); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return new InquiryAnswer(Outcome.Refused, "", null, e.Message); }

        var session = reading.Conversation.Length > 0 ? reading.Conversation : null;   // a run that failed to open has none, and is given none
        var said = new StringBuilder();
        string? tier = null;
        Ended? end = null;
        try
        {
            if (session is not null && inquiry.Started is { } started) await started(session);
            await foreach (var fact in reading.Facts.WithCancellation(deadline.Token))
            {
                switch (fact)
                {
                    case Said s: said.Append(s.Text); break;
                    case MessageEnded: said.Clear(); break;   // only the last message is the answer
                    case TierRan t: tier = t.Ran ?? t.Acknowledged ?? t.Asked; break;
                    case TurnEnded: await reading.FinishAsync(); break;   // one turn is the whole inquiry
                    case Ended e: end = e; break;
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new InquiryAnswer(Outcome.TimedOut, said.ToString(), tier, "the agent did not answer in time", session); }
        finally { if (end is null) await reading.CancelAsync(); }

        var last = said.ToString();
        return end switch
        {
            { Kind: EndKind.Done } => new InquiryAnswer(Outcome.Pass, last, tier, "", session),
            { Kind: EndKind.Limit or EndKind.Access } => new InquiryAnswer(Outcome.Refused, last, tier, end.Raw ?? "", session),
            { Kind: EndKind.Fatal } when end.Raw?.Contains("refusal", StringComparison.OrdinalIgnoreCase) == true => new InquiryAnswer(Outcome.Refused, last, tier, end.Raw, session),
            _ => new InquiryAnswer(Outcome.Broken, last, tier, end?.Raw ?? "the agent ended without a word", session),
        };
    }
}
