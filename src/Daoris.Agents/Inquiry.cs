using System.Text;
using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>A question put to an agent that may read and change nothing: the agent (under the account, or any ready one), where it reads, the
/// words, and when the run is ended whatever it is doing.</summary>
public sealed record Inquiry(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt, TimeSpan Deadline);

/// <summary>What came of it. Outcome is Pass when the run ended Done; LastMessage is the agent's last message as said (never interpreted
/// here); Tier is what ran; Raw is the agent's or the mechanism's words when the outcome is not Pass.</summary>
public sealed record InquiryAnswer(Outcome Outcome, string LastMessage, string? Tier, string Raw);

/// <summary>The one way to ask an agent a question: a Read-mode run with every permission ask denied, ended at the deadline.</summary>
public static class Inquiries
{
    public static async Task<InquiryAnswer> AskAsync(IAgents agents, Inquiry inquiry, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(inquiry.Deadline);

        Run reading;
        try
        {
            reading = await agents.StartAsync(new StartRequest(inquiry.Agent, inquiry.Account, inquiry.WorkingDirectory, inquiry.Prompt, null, null, null, [],
                (_, _) => Task.FromResult(PermissionVerdict.Deny("an inquiry reads and changes nothing")), RunMode.Read), deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new InquiryAnswer(Outcome.TimedOut, "", null, "the agent did not start in time"); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return new InquiryAnswer(Outcome.Refused, "", null, e.Message); }

        var said = new StringBuilder();
        string? tier = null;
        Ended? end = null;
        try
        {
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
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new InquiryAnswer(Outcome.TimedOut, said.ToString(), tier, "the agent did not answer in time"); }
        finally { if (end is null) await reading.CancelAsync(); }

        var last = said.ToString();
        return end switch
        {
            { Kind: EndKind.Done } => new InquiryAnswer(Outcome.Pass, last, tier, ""),
            { Kind: EndKind.Limit or EndKind.Access } => new InquiryAnswer(Outcome.Refused, last, tier, end.Raw ?? ""),
            { Kind: EndKind.Fatal } when end.Raw?.Contains("refusal", StringComparison.OrdinalIgnoreCase) == true => new InquiryAnswer(Outcome.Refused, last, tier, end.Raw),
            _ => new InquiryAnswer(Outcome.Broken, last, tier, end?.Raw ?? "the agent ended without a word"),
        };
    }
}
