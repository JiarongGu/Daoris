using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>One JSON document per file, written whole. The previous file stays beside it as the spare, read where the file cannot be; a store without spares (of secrets:
/// a replaced value must not survive on disk) keeps none and reads none.</summary>
public sealed class FileStore
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    readonly string root;
    readonly bool spares;

    /// <summary>The folder the store's files are in.</summary>
    public string Folder => root;

    public FileStore(string root, bool spares = true)
    {
        this.root = root;
        this.spares = spares;
        Directory.CreateDirectory(root);
    }

    public T? Read<T>(string name)
    {
        foreach (var path in spares ? new[] { PathOf(name), PathOf(name) + ".spare" } : [PathOf(name)])
        {
            try
            {
                // Open for sharing, so a writer's replace is never refused by a reader half way through the old file.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (JsonSerializer.Deserialize<T>(stream, Options) is { } value) return value;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        }
        return default;
    }

    public void Write<T>(string name, T value)
    {
        var path = PathOf(name);
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(true);
            }
            if (spares && File.Exists(path)) File.Replace(temp, path, path + ".spare");
            else File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    public void Delete(string name)
    {
        File.Delete(PathOf(name));
        File.Delete(PathOf(name) + ".spare");
    }

    public IReadOnlyList<string> Names() =>
        Directory.GetFiles(root, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).ToList();

    public IDisposable Lock(string name, TimeSpan wait)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (Attempt(name, out var holder) is { } held) return held;
            if (clock.Elapsed >= wait) throw Timeout(name, holder);
            Thread.Sleep(10);
        }
    }

    /// <summary>The same lock, waiting without holding a thread.</summary>
    public async Task<IDisposable> LockAsync(string name, TimeSpan wait, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (Attempt(name, out var holder) is { } held) return held;
            if (clock.Elapsed >= wait) throw Timeout(name, holder);
            await Task.Delay(10, ct);
        }
    }

    /// <summary>What a lock file this process takes says: its pid and its start time, since a pid alone can be another process's by now.</summary>
    static readonly string Mine = $"pid:{Environment.ProcessId} start:{ProcessLiveness.StartOf(Environment.ProcessId)?.ToString("O")}";

    static TimeoutException Timeout(string name, int? holder) =>
        new($"'{name}' is locked by process {holder?.ToString() ?? "unknown"}");

    /// <summary>Takes the lock file if free; a file left by a dead process is removed and taken at once.</summary>
    IDisposable? Attempt(string name, out int? holder)
    {
        var path = PathOf(name, ".lock");
        while (true)
        {
            holder = null;
            try
            {
                var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                using (var writer = new StreamWriter(stream, leaveOpen: true)) writer.Write(Mine);
                return new Held(stream, path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Gone again by now (its holder just released) or a delete still pending: another try decides.
                if (!File.Exists(path)) { if (e is IOException) continue; return null; }
                // A file that cannot be read is held. A holder that cannot be read as a pid and a start (an older build's, damaged, or empty: one still writing it,
                // or one that died before it wrote) is read as absent: deleting its file is refused while a live holder has it open, and done when none has.
                var text = TextOrNull(path);
                if (text is null) return null;
                var owner = Parse(text);
                holder = owner?.Pid;
                if ((owner is null || !ProcessLiveness.IsRunning(owner.Value.Pid, owner.Value.Start, whenUnreadable: true)) && TryDelete(path)) continue;
                return null;
            }
        }
    }

    string PathOf(string name, string extension = ".json")
    {
        // A ':' would name an NTFS alternate data stream, whose lock never let go; every name is a plain file name.
        if (name.Length == 0 || Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException($"'{name}' is not a plain name", nameof(name));
        return Path.Combine(root, name + extension);
    }

    /// <summary>A file's whole text, opened sharing every access: a reader never refuses a writer's write or replace, nor is refused by it.</summary>
    public static string Text(string path) { using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return reader.ReadToEnd(); }

    static string? TextOrNull(string path)
    {
        try { return Text(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The process a lock file's text names, with its start time; null where it names none in this form.</summary>
    static (int Pid, DateTimeOffset Start)? Parse(string text) =>
        text.Split(' ') is [var pid, var start] && pid.StartsWith("pid:") && int.TryParse(pid.AsSpan(4), out var id) && start.StartsWith("start:") && DateTimeOffset.TryParse(start.AsSpan(6), out var at) ? (id, at) : null;

    static bool TryDelete(string path)
    {
        try { File.Delete(path); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    sealed class Held(FileStream stream, string path) : IDisposable
    {
        bool released;

        public void Dispose()
        {
            if (released) return;
            released = true;
            stream.Dispose();
            TryDelete(path);
        }
    }
}
