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

        var process = Process.Start(info) ?? throw new InvalidOperationException($"'{spec.Program}' did not start");
        var job = JobObject.Create();
        try
        {
            job?.Add(process);
            Record(process, spec, owner);
            if (spec.Stdin is not null)
            {
                process.StandardInput.Write(spec.Stdin);
                process.StandardInput.Close();
            }
        }
        catch
        {
            End(process, job);
            job?.Dispose();
            records.Delete(process.Id.ToString());
            process.Dispose();
            throw;
        }
        return new HeldProcess(process, job, () => records.Delete(process.Id.ToString()));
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

    void Record(Process process, ProcessSpec spec, string owner)
    {
        using var self = Process.GetCurrentProcess();
        records.Write(process.Id.ToString(), new ProcessRecord(process.Id, new DateTimeOffset(process.StartTime), owner,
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
    readonly Process process;
    readonly JobObject? job;

    internal HeldProcess(Process process, JobObject? job, Action dropRecord)
    {
        this.process = process;
        this.job = job;
        Id = process.Id;
        Exited = Task.Run(async () =>
        {
            await process.WaitForExitAsync();
            var code = process.ExitCode;
            job?.Dispose();
            dropRecord();
            return code;
        });
    }

    public int Id { get; }
    public StreamWriter Input => process.StandardInput;
    public IAsyncEnumerable<string> Lines => ReadLines(process.StandardOutput);
    public IAsyncEnumerable<string> ErrorLines => ReadLines(process.StandardError);
    public Task<int> Exited { get; }

    public async Task EndTreeAsync()
    {
        if (!Exited.IsCompleted) HeldProcesses.End(process, job);
        await Exited;
    }

    public async ValueTask DisposeAsync()
    {
        await EndTreeAsync();
        process.Dispose();
    }

    static async IAsyncEnumerable<string> ReadLines(StreamReader reader, [EnumeratorCancellation] CancellationToken ct = default)
    {
        while (await reader.ReadLineAsync(ct) is { } line) yield return line;
    }
}
