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

    /// <summary>One bounded run, the one way a gate or a builder's script runs: each line of both streams handed to <paramref name="heard"/> as it comes (from two
    /// readers at once), a line past the spec's MaxLine said cut and its stream read on to its end, so a long line never stalls the writer; at the deadline its tree
    /// is ended. The exit code, or none where the deadline ended it; the caller's cancellation ends it too and is thrown.</summary>
    public async Task<int?> RunAsync(ProcessSpec spec, string owner, TimeSpan deadline, Action<string> heard, CancellationToken ct)
    {
        await using var process = Start(spec, owner);
        async Task Pump(Func<IAsyncEnumerable<string>> lines)
        {
            for (var read = true; read;)
                try { await foreach (var line in lines()) heard(line); read = false; }
                catch (InvalidDataException) { heard($"[a line ran past {spec.MaxLine} characters; what was read of it is cut]"); }
                catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidOperationException) { read = false; }
        }
        var pumping = Task.WhenAll(Pump(() => process.Lines), Pump(() => process.ErrorLines));
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bound.CancelAfter(deadline);
        try
        {
            var code = await process.Exited.WaitAsync(bound.Token);
            await pumping;
            return code;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await process.EndTreeAsync();
            await pumping;
            return null;
        }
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
        return new HeldProcess(child, job, () => records.Delete(child.Id.ToString()), spec.MaxLine);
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
    readonly int maxLine;

    internal HeldProcess(Child child, JobObject? job, Action dropRecord, int maxLine)
    {
        this.child = child;
        this.job = job;
        this.maxLine = maxLine;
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
    public IAsyncEnumerable<string> Lines => ReadLines(child.Output, maxLine);
    public IAsyncEnumerable<string> ErrorLines => ReadLines(child.Error, maxLine);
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

    /// <summary>Each line, ended as a reader's line is (`\n`, `\r` or `\r\n`); a line that runs past <paramref name="max"/> characters ends the read with
    /// an InvalidDataException, so a writer that never ends its line cannot fill the reader's memory.</summary>
    static async IAsyncEnumerable<string> ReadLines(StreamReader reader, int max, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var line = new StringBuilder();
        var buffer = new char[4096];
        var afterReturn = false;
        for (int read; (read = await reader.ReadAsync(buffer, ct)) > 0;)
            for (var at = 0; at < read; at++)
            {
                var c = buffer[at];
                if (afterReturn && c == '\n') { afterReturn = false; continue; }
                afterReturn = c == '\r';
                if (c is '\r' or '\n')
                {
                    yield return line.ToString();
                    line.Clear();
                }
                else if (line.Length == max) throw new InvalidDataException($"a line ran past {max} characters");
                else line.Append(c);
            }
        if (line.Length > 0) yield return line.ToString();
    }
}
