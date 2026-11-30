namespace Daoris.Host;

/// <summary>The looks: Delivery's then Lines', every period and after each press's facts. One look at a time (a look asked for while one
/// runs is run once more after it); a stage that throws is logged by its name and the look goes on to the next stage, and the next look runs.</summary>
sealed class Looks(IReadOnlyList<(string Stage, Func<CancellationToken, Task> Look)> stages, TimeSpan period, Action<string> log)
{
    readonly SemaphoreSlim running = new(1, 1);
    int again;

    /// <summary>`DAORIS_HOST_FAULT=<stage>` makes that stage throw at every look, to prove a throwing look is survived.</summary>
    public static Func<CancellationToken, Task> Faulty(string stage, Func<CancellationToken, Task> look) =>
        Environment.GetEnvironmentVariable("DAORIS_HOST_FAULT") == stage ? _ => throw new InvalidOperationException("a fault was asked for") : look;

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
                        try { await look(ct); }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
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

/// <summary>`host.log` in the home: one line a thing said, each with its time.</summary>
sealed class HostLog(string path)
{
    readonly object gate = new();

    public void Write(string line)
    {
        lock (gate)
        {
            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var writer = new StreamWriter(stream);
            writer.WriteLine($"{DateTimeOffset.UtcNow:O} {line}");
        }
    }
}
