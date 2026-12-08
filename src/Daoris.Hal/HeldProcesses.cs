using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Hal;

/// <summary>The process port's real side: starts processes and keeps a record file for each while it lives, so a host that died cannot leave a stray unnoticed.</summary>
public sealed class HeldProcesses : IProcesses
{
    readonly FileStore records;

    readonly Action<string>? log;
    static int unjobbed;

    /// <param name="log">Where the one note goes that a process started with no job to hold its children (a leaked process would have that cause); none says nothing.</param>
    public HeldProcesses(string recordsFolder, Action<string>? log = null) => (records, this.log) = (new FileStore(recordsFolder), log);

    public IProcess Start(ProcessSpec spec, string owner)
    {
        var utf8 = new UTF8Encoding(false);
        var info = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            WorkingDirectory = spec.WorkingDirectory,
        };
        if (spec.ClearInherited) info.Environment.Clear();
        foreach (var (key, value) in spec.Environment)
        {
            if (value is null) info.Environment.Remove(key);
            else info.Environment[key] = value;
        }
        info.Environment.TryGetValue("PATH", out var path);
        var (file, arguments) = ProgramResolution.Resolve(spec.Program, spec.Arguments, path, spec.WorkingDirectory);
        info.FileName = file;
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        // On Windows the program is made inside its job, suspended until its record is written, so neither it nor anything it starts is ever outside the job.
        var job = JobObject.Create();
        if (job is null && OperatingSystem.IsWindows() && Interlocked.Exchange(ref unjobbed, 1) == 0) log?.Invoke("a process started with no job object to hold it: what it starts is not killed with it");
        Child child;
        try { child = OperatingSystem.IsWindows() && job is not null ? Child.StartIn(job, info) : Child.Start(info); }
        catch
        {
            job?.Dispose();
            throw;
        }
        var stdin = child.Input.BaseStream;   // the pump's, unless the spec's text is written and the input closed here
        try
        {
            Record(child, spec, owner);
            child.Resume();
            if (spec.Stdin is not null)
            {
                child.Input.Write(spec.Stdin);
                child.Input.Close();
            }
        }
        catch
        {
            job?.Terminate();
            child.Kill();
            job?.Dispose();
            records.Delete(child.Id.ToString());
            child.Dispose();
            throw;
        }
        return new HeldProcess(child, job, spec.Stdin is null ? stdin : null, spec.MaxLine, () => records.Delete(child.Id.ToString()));
    }

    /// <summary>The program each recorded process was started with, for the processes that still run (a record whose pid is another process, or
    /// none, is not one).</summary>
    public IReadOnlyList<string> LivePrograms() =>
        [.. records.Names().Select(name => records.Read<ProcessRecord>(name)).OfType<ProcessRecord>().Where(r => ProcessLiveness.IsRunning(r.Pid, r.ProcessStart)).Select(r => r.Program)];

    void Record(Child child, ProcessSpec spec, string owner) =>
        records.Write(child.Id.ToString(), new ProcessRecord(child.Id, child.Started, owner, spec.Program));
}

/// <summary>A started child: its input written through an in-memory pipe that a pump on a thread of its own copies to the child's (an anonymous pipe has no
/// asynchronous write, so only that thread waits on a child that does not read, never a writer's or a pool thread). The pipe pauses its writer at its own
/// threshold (64 KiB), so a write below it completes at once with no thread to wait for, and a writer feels a child's stall once that much more than the
/// child's own pipe holds is unread: a plugin that stops reading is still ended by its outbox's bound or by its write bound past it. Each output stream is read by
/// one line reader for its life; its exit is known the moment it exits; its job ends the tree and says what it used once it has.</summary>
sealed class HeldProcess : IProcess
{
    readonly Child child;
    readonly JobObject? job;
    readonly Pipe input = new(new PipeOptions(readerScheduler: PipeScheduler.Inline));
    readonly Task closed;   // what follows the exit: the job's usage read, the job closed, the record dropped, the pump stopped
    volatile ProcessUsage? used;   // kept when the job closes, for the cost of what ran

    /// <param name="stdin">The child's input; none where the spec's text was written and the input closed at the start.</param>
    internal HeldProcess(Child child, JobObject? job, Stream? stdin, int maxLine, Action dropRecord)
    {
        this.child = child;
        this.job = job;
        if (stdin is null) input.Writer.Complete();
        else Task.Factory.StartNew(() => Pump(input.Reader, stdin), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Lines = new LineReader(PipeReader.Create(child.Output.BaseStream), maxLine);
        ErrorLines = new LineReader(PipeReader.Create(child.Error.BaseStream), maxLine);
        Exited = child.Exited;
        closed = Task.Run(async () =>
        {
            await child.Exited;
            used = job?.Read();
            job?.Dispose();
            dropRecord();
            input.Reader.CancelPendingRead();   // the pump stops, and a write after the exit is told the input no longer reads
        });
    }

    // What is written, copied to the child's input until the child no longer reads or has ended; then the input closes and the pipe tells its writer so.
    static void Pump(PipeReader from, Stream to)
    {
        try
        {
            while (from.ReadAsync().AsTask().GetAwaiter().GetResult() is { IsCanceled: false } read)
            {
                foreach (var piece in read.Buffer) to.Write(piece.Span);
                from.AdvanceTo(read.Buffer.End);
                if (read.IsCompleted) break;
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        finally
        {
            from.Complete();
            to.Dispose();
        }
    }

    public PipeWriter Input => input.Writer;
    public IAsyncEnumerable<string> Lines { get; }
    public IAsyncEnumerable<string> ErrorLines { get; }
    public Task<int> Exited { get; }

    /// <summary>What the process and everything it started have used: the peak memory and the processor time, read from its job while it runs and kept after; null where no job is (not Windows).</summary>
    public ProcessUsage? Usage => used ?? job?.Read() ?? used;   // a job closed between the two reads kept what it held first

    /// <summary>Ends it and everything it started, then waits for its exit and what follows it (the record dropped last).</summary>
    public async Task EndTreeAsync()
    {
        if (!Exited.IsCompleted)
        {
            job?.Terminate();
            child.Kill();
        }
        await closed;
    }

    public async ValueTask DisposeAsync()
    {
        await EndTreeAsync();
        child.Dispose();
    }
}

/// <summary>What a record file says about a held process, so a later host can tell a stray from a live one.</summary>
sealed record ProcessRecord(int Pid, DateTimeOffset ProcessStart, string Owner, string Program);
