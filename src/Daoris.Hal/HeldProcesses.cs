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

        // On Windows the program starts suspended, joins its job and only then runs, so nothing it starts can be outside the job.
        var job = JobObject.Create();
        if (job is null && OperatingSystem.IsWindows() && Interlocked.Exchange(ref unjobbed, 1) == 0) log?.Invoke("a process started with no job object to hold it: what it starts is not killed with it");
        Child child;
        try { child = OperatingSystem.IsWindows() && job is not null ? Child.StartIn(job, info) : Child.Start(info); }
        catch
        {
            job?.Dispose();
            throw;
        }
        var input = child.Input.BaseStream;   // the pipe's writer: a spec's stdin closes it first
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
        return new HeldProcess(child, job, input, () => records.Delete(child.Id.ToString()));
    }

    /// <summary>The program each recorded process was started with, for the processes that still run (a record whose pid is another process, or
    /// none, is not one).</summary>
    public IReadOnlyList<string> LivePrograms() =>
        [.. records.Names().Select(name => records.Read<ProcessRecord>(name)).OfType<ProcessRecord>().Where(r => ProcessLiveness.IsRunning(r.Pid, r.ProcessStart)).Select(r => r.Program)];

    void Record(Child child, ProcessSpec spec, string owner) =>
        records.Write(child.Id.ToString(), new ProcessRecord(child.Id, child.Started, owner, spec.Program));
}

/// <summary>A started child: its streams as pipes, its exit, and its job, which ends the tree and says what it used.</summary>
sealed class HeldProcess : IProcess
{
    readonly Child child;
    readonly JobObject? job;
    volatile ProcessUsage? used;   // kept when the job closes, for the cost of what ran

    internal HeldProcess(Child child, JobObject? job, Stream input, Action dropRecord)
    {
        this.child = child;
        this.job = job;
        Pipe = new DuplexPipe(PipeReader.Create(child.Output.BaseStream), PipeWriter.Create(input));
        Error = PipeReader.Create(child.Error.BaseStream);
        Exited = Task.Run(async () =>
        {
            var code = await child.Exited;
            used = job?.Read();
            job?.Dispose();
            dropRecord();
            return code;
        });
    }

    public IDuplexPipe Pipe { get; }
    public PipeReader Error { get; }
    public Task<int> Exited { get; }

    /// <summary>What the process and everything it started have used: the peak memory and the processor time, read from its job while it runs and kept after; null where no job is (not Windows).</summary>
    public ProcessUsage? Usage => used ?? job?.Read();

    public async Task EndTreeAsync()
    {
        if (!Exited.IsCompleted)
        {
            job?.Terminate();
            child.Kill();
        }
        await Exited;
    }

    public async ValueTask DisposeAsync()
    {
        await EndTreeAsync();
        child.Dispose();
    }
}

/// <summary>What a record file says about a held process, so a later host can tell a stray from a live one.</summary>
sealed record ProcessRecord(int Pid, DateTimeOffset ProcessStart, string Owner, string Program);
