using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Daoris.Kernel;

/// <summary>Starts processes and keeps a record file for each while it lives, so a host that died cannot leave a stray unnoticed.</summary>
public sealed class HeldProcesses
{
    static readonly TimeSpan SameStart = TimeSpan.FromSeconds(2), Drain = TimeSpan.FromSeconds(5);   // Drain: what the pumps get once the process ended, so a grandchild holding a pipe cannot hold the run

    readonly FileStore records;

    readonly Action<string>? log;
    static int unjobbed;

    /// <param name="log">Where the one note goes that a process started with no job to hold its children (a leaked process would have that cause); none says nothing.</param>
    public HeldProcesses(string recordsFolder, Action<string>? log = null) => (records, this.log) = (new FileStore(recordsFolder), log);

    /// <summary>One bounded run, the one way a gate or a builder's script runs: each line of both streams handed to <paramref name="heard"/> as it comes (from two
    /// readers at once), a line past the spec's MaxLine said cut and its stream read on to its end, so a long line never stalls the writer; at the deadline its tree
    /// is ended. The exit code, or none where the deadline ended it; the caller's cancellation ends it too and is thrown.</summary>
    public async Task<int?> RunAsync(ProcessSpec spec, string owner, TimeSpan deadline, Action<string> heard, CancellationToken ct, AdmissionLease? lease = null)
    {
        await using var process = Start(spec, owner);
        lease?.Watch(process);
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
            await Task.WhenAny(pumping, Task.Delay(Drain));
            return code;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await process.EndTreeAsync();
            await Task.WhenAny(pumping, Task.Delay(Drain));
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
        if (job is null && OperatingSystem.IsWindows() && Interlocked.Exchange(ref unjobbed, 1) == 0) log?.Invoke("a process started with no job object to hold it: what it starts is not killed with it");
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

    /// <summary>The program each recorded process was started with, for the processes that still run (a record whose pid is another process, or
    /// none, is not one).</summary>
    public IReadOnlyList<string> LivePrograms() =>
        [.. records.Names().Select(name => records.Read<ProcessRecord>(name)).OfType<ProcessRecord>().Where(r => IsRunning(r.Pid, r.ProcessStart)).Select(r => r.Program)];

    void Record(Child child, ProcessSpec spec, string owner) =>
        records.Write(child.Id.ToString(), new ProcessRecord(child.Id, child.Started, owner, spec.Program));

    /// <summary>Whether the process with this pid, started at <paramref name="start"/>, still runs: a pid reused by a later process is not it.</summary>
    internal static bool IsRunning(int pid, DateTimeOffset start, bool whenUnreadable = false)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return (new DateTimeOffset(process.StartTime) - start).Duration() <= SameStart && !process.HasExited;
        }
        catch (Win32Exception) { return whenUnreadable; }   // its start cannot be read (access denied): a caller that must not take what a live one holds says it lives
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    /// <summary>When the process with this pid started; null where it cannot be read.</summary>
    internal static DateTimeOffset? StartOf(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return new DateTimeOffset(process.StartTime); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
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
    readonly LineSource output, error;
    volatile ProcessUsage? used;   // kept when the job closes, for the cost of what ran

    internal HeldProcess(Child child, JobObject? job, Action dropRecord, int maxLine)
    {
        this.child = child;
        this.job = job;
        (output, error) = (new LineSource(child.Output, maxLine), new LineSource(child.Error, maxLine));
        Id = child.Id;
        Exited = Task.Run(async () =>
        {
            var code = await child.Exited;
            used = job?.Read();
            job?.Dispose();
            dropRecord();
            return code;
        });
    }

    public int Id { get; }
    public StreamWriter Input => child.Input;
    public IAsyncEnumerable<string> Lines => output.Lines();
    public IAsyncEnumerable<string> ErrorLines => error.Lines();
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

/// <summary>One output stream read as lines, ended as a reader's line is (`\n`, `\r` or `\r\n`), decoded from the bytes as they come. It reads the
/// stream itself, not through a StreamReader: that one, asked for more characters than one read gave, waits for the writer's next bytes before it
/// hands over what it has whenever a read filled its byte buffer, so complete lines of a full read were held back until the writer wrote again. A line
/// that runs past the bound ends the read with an InvalidDataException (so a writer that never ends its line cannot fill the reader's memory); a later
/// read goes on after that line's next newline, the rest of it dropped. A byte-order mark first in the stream is skipped; a sequence the stream ends
/// in the middle of is read as the replacement character.</summary>
sealed class LineSource(StreamReader reader, int max)
{
    readonly Stream stream = reader.BaseStream;
    readonly Decoder decoder = reader.CurrentEncoding.GetDecoder();
    readonly byte[] bytes = new byte[4096];
    readonly char[] chars = new char[reader.CurrentEncoding.GetMaxCharCount(4096)];   // the bytes read and what the decoder held back from the read before
    readonly StringBuilder line = new();
    int at, length;
    bool afterReturn, first = true, skipping, ended;

    public async IAsyncEnumerable<string> Lines([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            while (at < length)
            {
                var c = chars[at++];
                if (afterReturn && c == '\n') { afterReturn = false; continue; }
                afterReturn = c == '\r';
                if (c is '\r' or '\n')
                {
                    var done = skipping ? null : line.ToString();
                    (skipping, line.Length) = (false, 0);
                    if (done is not null) yield return done;
                }
                else if (skipping) continue;
                else if (line.Length == max)
                {
                    (skipping, line.Length) = (true, 0);
                    throw new InvalidDataException($"a line ran past {max} characters");
                }
                else line.Append(c);
            }
            if (ended) break;
            var read = await stream.ReadAsync(bytes, ct);
            ended = read == 0;
            (at, length) = (0, decoder.GetChars(bytes, 0, read, chars, 0, flush: ended));
            if (first && length > 0)
            {
                first = false;
                if (chars[0] == '﻿') at = 1;   // the mark some programs write first, as a StreamReader skips it
            }
        }
        if (line.Length > 0 && !skipping)
        {
            var rest = line.ToString();
            line.Clear();
            yield return rest;
        }
    }
}
