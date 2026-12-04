namespace Daoris.Kernel;

/// <summary>A question put to an agent that reads and changes nothing: the agent kind, the account (null: any ready one), the model and
/// effort when named, where it reads, the words, and when the run is ended whatever it is doing, counted from its admission. The session and repository it is asked for and its role are what
/// the scheduler's fairness counts it under; Patience is how long it may wait for the machine before it is admitted squeezed (its deadline where none).</summary>
public sealed record InquiryAsk(string Agent, string? Account, string? Model, string? Effort, string WorkingDirectory, string Prompt, TimeSpan Deadline, string Session = "", string Repo = "", string Role = "reader",
    TimeSpan? Patience = null);

/// <summary>What came of it. Outcome is Pass when the run ended well; LastMessage is the agent's last message as said; Tier is what ran; Raw
/// is the agent's or the mechanism's words when the outcome is not Pass; Session is the run's session, when one started.</summary>
public sealed record InquiryReply(Outcome Outcome, string LastMessage, string? Tier, string Raw, string? Session);

/// <summary>What Work needs of the agents: one way to ask one a question. Agents implements it; the composition wires it into Work.</summary>
public interface IInquirer
{
    /// <summary>Starts the run read-only and ends it at the deadline. <paramref name="started"/> is told the run's session as soon as it exists,
    /// before the run is read, so the caller can bind it; it is not called when no run started. Nothing is read of the words.</summary>
    Task<InquiryReply> InquireAsync(InquiryAsk ask, Func<string, Task> started, CancellationToken ct);
}
