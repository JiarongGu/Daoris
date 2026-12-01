using System.Globalization;

namespace Daoris.Host;

/// <summary>The environment's knobs, each read only when valid. The period is the owner's; the others are test knobs and are honoured only
/// with `DAORIS_HOST_TESTING=1`. What is ignored is said in the log.</summary>
static class Knobs
{
    public static readonly TimeSpan DefaultPeriod = TimeSpan.FromSeconds(15), DefaultBound = TimeSpan.FromMinutes(5);

    static string? Get(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    static bool Testing => Get("DAORIS_HOST_TESTING") == "1";

    static TimeSpan Seconds(string name, TimeSpan fallback, Action<string> log)
    {
        if (Get(name) is not { } text) return fallback;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds / 2)
            return TimeSpan.FromSeconds(seconds);
        log($"{name}='{text}' is ignored: it is not a positive number of seconds; {fallback.TotalSeconds}s is used");
        return fallback;
    }

    public static TimeSpan Period(Action<string> log) => Seconds("DAORIS_HOST_LOOK_SECONDS", DefaultPeriod, log);

    /// <summary>A test knob: how long a stage may run before it is cancelled.</summary>
    public static TimeSpan Bound(Action<string> log) =>
        Testing ? Seconds("DAORIS_HOST_STAGE_SECONDS", DefaultBound, log) : DefaultBound;

    /// <summary>A test knob: `DAORIS_HOST_REGISTRY=<folder>` makes the agents' packages come from that folder, not from npm.</summary>
    public static string? Registry(Action<string> log)
    {
        if (Get("DAORIS_HOST_REGISTRY") is not { } folder) return null;
        if (Testing) return folder;
        log("DAORIS_HOST_REGISTRY is ignored: it is a test knob and needs DAORIS_HOST_TESTING=1");
        return null;
    }

    /// <summary>A test knob: `DAORIS_HOST_SHELL=<program>` starts that stand-in as the window's shell, in place of the one beside the host.</summary>
    public static string? Shell(Action<string> log)
    {
        if (Get("DAORIS_HOST_SHELL") is not { } program) return null;
        if (Testing) return program;
        log("DAORIS_HOST_SHELL is ignored: it is a test knob and needs DAORIS_HOST_TESTING=1");
        return null;
    }

    /// <summary>A test knob: `DAORIS_HOST_FAULT=<stage>` makes that stage throw at each look, `<stage>:hang` makes it never end.</summary>
    public static Func<CancellationToken, Task> Faulty(string stage, Func<CancellationToken, Task> look, Action<string> log)
    {
        if (Get("DAORIS_HOST_FAULT") is not { } fault) return look;
        if (!Testing)
        {
            log("DAORIS_HOST_FAULT is ignored: it is a test knob and needs DAORIS_HOST_TESTING=1");
            return look;
        }
        if (fault == stage) return _ => throw new InvalidOperationException("a fault was asked for");
        if (fault == stage + ":hang") return ct => Task.Delay(Timeout.Infinite, ct);
        return look;
    }
}

/// <summary>The looks: Delivery's then Lines', every period and after each press's facts. One look at a time (a look asked for while one
/// runs is run once more after it); a stage that throws, or runs past its bound and is cancelled, is logged by its name and the look goes
/// on to the next stage, and the next look runs.</summary>
sealed class Looks(IReadOnlyList<(string Stage, Func<CancellationToken, Task> Look)> stages, TimeSpan period, TimeSpan bound, Action<string> log)
{
    readonly SemaphoreSlim running = new(1, 1);
    int again;

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(period);
        _ = Once(ct);
        try { while (await timer.WaitForNextTickAsync(ct)) _ = Once(ct); }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look soon: now, or right after the one in progress.</summary>
    public Task Once(CancellationToken ct)
    {
        Interlocked.Exchange(ref again, 1);
        return Task.Run(async () =>
        {
            if (!await running.WaitAsync(0, CancellationToken.None)) return;   // the look in progress will see `again`
            try
            {
                while (Interlocked.Exchange(ref again, 0) == 1 && !ct.IsCancellationRequested)
                    foreach (var (stage, look) in stages)
                    {
                        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        try { await look(stop.Token).WaitAsync(bound, ct); }   // WaitAsync lets go of a stage that ignores its cancel
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                        catch (TimeoutException)
                        {
                            stop.Cancel();
                            log($"look {stage}: timed out after {bound.TotalSeconds}s and was cancelled");
                        }
                        catch (Exception e) { log($"look {stage}: {e.GetType().Name}: {e.Message}"); }
                    }
            }
            finally
            {
                running.Release();
                if (Volatile.Read(ref again) == 1 && !ct.IsCancellationRequested) _ = Once(ct);   // asked for between its last check and its end
            }
        }, CancellationToken.None);
    }
}

/// <summary>`host.log` in the home: one line a thing said, each with its time. A write that fails is swallowed and counted (and said on the
/// error stream), so the log can never stop the looks.</summary>
sealed class HostLog(string path)
{
    readonly object gate = new();
    int failed;

    public void Write(string line)
    {
        try
        {
            lock (gate)
            {
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var writer = new StreamWriter(stream);
                writer.WriteLine($"{DateTimeOffset.UtcNow:O} {line}");
            }
        }
        catch (Exception e)
        {
            try { Console.Error.WriteLine($"daoris-host: log write failed ({Interlocked.Increment(ref failed)} so far): {e.Message}; it was: {line}"); }
            catch (IOException) { }
        }
    }
}
