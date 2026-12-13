using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: where its runs report, its verbs come and its
/// turn for a run is told, read in order, and the token its runs' calls take, which the runtime's stop cancels. The runtime waits on what is reported, never
/// on a call returning: a call that fails is read as the next report, and one that stalls holds nothing up. One verb is carried out at a time; one that comes
/// while another is in hand waits behind it, in its order.</summary>
sealed class Life(CancellationToken stopping) : IRunSink, IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly Queue<Asked> behind = [];
    readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);

    public CancellationToken Token => stop.Token;

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    /// <summary>The verb being carried out, answered once it is.</summary>
    public Asked? InHand { get; set; }

    public void Report(Report report) => inbox.Writer.TryWrite(report);

    /// <summary>A verb for the session; false once its life has ended.</summary>
    public bool Ask(Asked asked) => inbox.Writer.TryWrite(asked);

    /// <summary>The session's turn for a run has come.</summary>
    public void Admit() => inbox.Writer.TryWrite(new Admitted());

    /// <summary>A call of the run's, which no one waits on: if it fails, its failure is read next.</summary>
    public void Calling(Task call) =>
        call.ContinueWith(c => inbox.Writer.TryWrite(new Failed(c.Exception!.InnerException!)), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

    /// <summary>The next report, verb or admission, or the failure of a call, thrown; where <paramref name="verbs"/>, as a stopped session reads, only the next
    /// verb, what its closed run left being passed over.</summary>
    public async Task<object> Next(bool verbs = false)
    {
        while (true)
        {
            if (InHand is null && behind.TryDequeue(out var waited)) return waited;
            var next = await inbox.Reader.ReadAsync(Token).ConfigureAwait(false);
            if (next is Asked asked && InHand is not null) behind.Enqueue(asked);
            else if (next is Asked || !verbs)
            {
                if (next is Failed failed) ExceptionDispatchInfo.Throw(failed.Error);
                return next;
            }
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public IEnumerable<Asked> Left()
    {
        inbox.Writer.TryComplete();
        if (InHand is { } held) yield return held;
        foreach (var waited in behind) yield return waited;
        while (inbox.Reader.TryRead(out var next))
            if (next is Asked asked) yield return asked;
    }

    public void Dispose() => stop.Dispose();

    public sealed record Admitted;

    sealed record Failed(Exception Error);
}

/// <summary>A verb the person asked, as its request was read.</summary>
sealed record Asked(Read Read, Verb Verb);
