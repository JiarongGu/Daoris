namespace Daoris.Host;

/// <summary>`host.log` in the home: one line a thing said, each with its time. A write that fails is swallowed and counted (and said on the
/// error stream), so the log can never stop the host.</summary>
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
