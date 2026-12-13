using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it: where its run reports, read in order, and the token its run's calls take, which the runtime's stop
/// cancels. The runtime waits on what is reported, never on a call returning: a call that fails is read as the next report, and one that stalls holds
/// nothing up. Slice 2's verbs reach a session here while its turn runs.</summary>
sealed class Life(CancellationToken stopping) : IRunSink, IDisposable
{
    readonly Channel<Report> inbox = Channel.CreateUnbounded<Report>();
    readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);

    public CancellationToken Token => stop.Token;

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    public void Report(Report report) => inbox.Writer.TryWrite(report);

    /// <summary>A call of the run's, which no one waits on: if it fails, its failure is read next.</summary>
    public void Calling(Task call) =>
        call.ContinueWith(c => inbox.Writer.TryWrite(new Failed(c.Exception!.InnerException!)), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

    /// <summary>The next report, or the failure of a call, thrown.</summary>
    public async Task<Report> Next()
    {
        var next = await inbox.Reader.ReadAsync(Token).ConfigureAwait(false);
        if (next is Failed failed) ExceptionDispatchInfo.Throw(failed.Error);
        return next;
    }

    public void Dispose() => stop.Dispose();

    sealed record Failed(Exception Error) : Report;
}
