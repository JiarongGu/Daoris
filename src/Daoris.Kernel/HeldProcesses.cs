using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Daoris.Kernel;

/// <summary>Starts processes and keeps a record file for each while it lives, so a host that died cannot leave a stray unnoticed.</summary>
public sealed class HeldProcesses
{
    static readonly TimeSpan SameStart = TimeSpan.FromSeconds(2);

    readonly FileStore records;
    readonly IClock clock;

    public HeldProcesses(string recordsFolder, IClock clock)
    {
        records = new FileStore(recordsFolder);
        this.clock = clock;
    }

    public HeldProcess Start(ProcessSpec spec, string owner)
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
        Child child;
        try { child = OperatingSystem.IsWindows() && job is not null ? Child.StartIn(job, info) : Child.Start(info); }
        catch
        {
            job?.Dispose();
            throw;
        }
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
        return new HeldProcess(child, job, () => records.Delete(child.Id.ToString()));
    }

    /// <summary>Ends each recorded process that is older than <paramref name="olderThan"/> and whose owner is gone. A record whose
    /// pid now belongs to another process is dropped without touching that process.</summary>
    public int EndStrays(TimeSpan olderThan)
    {
        var ended = 0;
        foreach (var name in records.Names())
        {
            var record = records.Read<ProcessRecord>(name);
            if (record is not null)
            {
                if (clock.Now - record.RecordedAt < olderThan || IsRunning(record.OwnerPid, record.OwnerStart)) continue;
                if (Find(record.Pid, record.ProcessStart) is { } stray)
                {
                    using (stray) End(stray, null);
                    ended++;
                }
            }
            records.Delete(name);
        }
        return ended;
    }

    /// <summary>The program each recorded process was started with, for the processes that still run (a record whose pid is another process, or
    /// none, is not one).</summary>
    public IReadOnlyList<string> LivePrograms() =>
        [.. records.Names().Select(name => records.Read<ProcessRecord>(name)).OfType<ProcessRecord>().Where(r => IsRunning(r.Pid, r.ProcessStart)).Select(r => r.Program)];

    void Record(Child child, ProcessSpec spec, string owner)
    {
        using var self = Process.GetCurrentProcess();
        records.Write(child.Id.ToString(), new ProcessRecord(child.Id, child.Started, owner,
            self.Id, new DateTimeOffset(self.StartTime), clock.Now, spec.Program));
    }

    internal static bool IsRunning(int pid, DateTimeOffset start)
    {
        using var process = Find(pid, start);
        return process is not null;
    }

    static Process? Find(int pid, DateTimeOffset start)
    {
        try
        {
            var process = Process.GetProcessById(pid);
            if ((new DateTimeOffset(process.StartTime) - start).Duration() <= SameStart && !process.HasExited) return process;
            process.Dispose();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { }
        return null;
    }

    internal static void End(Process process, JobObject? job)
    {
        job?.Terminate();
        try { process.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
    }
}

public sealed class HeldProcess : IAsyncDisposable
{
    readonly Child child;
    readonly JobObject? job;

    internal HeldProcess(Child child, JobObject? job, Action dropRecord)
    {
        this.child = child;
        this.job = job;
        Id = child.Id;
        Exited = Task.Run(async () =>
        {
            var code = await child.Exited;
            job?.Dispose();
            dropRecord();
            return code;
        });
    }

    public int Id { get; }
    public StreamWriter Input => child.Input;
    public IAsyncEnumerable<string> Lines => ReadLines(child.Output);
    public IAsyncEnumerable<string> ErrorLines => ReadLines(child.Error);
    public Task<int> Exited { get; }

    /// <summary>Whether the process is in this one's job (always false where there is none).</summary>
    internal bool Holds(int pid) => job?.Holds(pid) ?? false;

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

    static async IAsyncEnumerable<string> ReadLines(StreamReader reader, [EnumeratorCancellation] CancellationToken ct = default)
    {
        while (await reader.ReadLineAsync(ct) is { } line) yield return line;
    }
}
