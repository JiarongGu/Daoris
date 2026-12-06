using System.Threading.Channels;

namespace Daoris.Agents;

/// <summary>One started agent. It records its own facts into Accounts before it hands them on, and Facts is read once, by whoever
/// started the run: the starter is the run's single reader. A permission does not reach a second reader as a fact, it arrives through
/// the request's <c>AskPermission</c> callback; and a window reads the judged rows (Accounts), never the run's facts.
/// <c>FinishAsync</c> in the middle of a turn waits for the turn's end, then ends the run Done.</summary>
public sealed class Run
{
    readonly Func<string, CancellationToken, Task> say;
    readonly Func<Task> cancel;
    readonly Func<Task> finish;
    readonly ChannelReader<RunFact> facts;
    int read;

    readonly Func<bool>? ended;

    internal Run(AccountId account, string conversation, ChannelReader<RunFact> facts, Func<string, CancellationToken, Task> say,
        Func<Task> cancel, Func<Task> finish, ModeRan? mode = null, Func<bool>? ended = null)
    {
        this.ended = ended;
        Account = account;
        Mode = mode;
        Conversation = conversation;
        this.facts = facts;
        this.say = say;
        this.cancel = cancel;
        this.finish = finish;
    }

    public AccountId Account { get; }
    public string Conversation { get; }
    /// <summary>The mode the agent reported running in once open (a later one is a <see cref="ModeChanged"/> fact); null where it named none or the open failed.</summary>
    public ModeRan? Mode { get; }
    /// <summary>Whether the run has ended: read once the open returned, true where it ended at its open (a resume refused, an agent that would not start), so it took no prompt; a run that ends after its prompt went, however soon, is not.</summary>
    public bool Ended => ended?.Invoke() ?? false;

    public IAsyncEnumerable<RunFact> Facts =>
        Interlocked.Exchange(ref read, 1) == 0 ? facts.ReadAllAsync() : throw new InvalidOperationException("the facts of a run are read once");

    public Task SayAsync(string words, CancellationToken ct) => say(words, ct);
    public Task CancelAsync() => cancel();
    public Task FinishAsync() => finish();
}
