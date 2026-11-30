using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>One JSON document per file, written whole. The previous file stays beside it as the spare.</summary>
public sealed class FileStore
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    readonly string root;

    public FileStore(string root)
    {
        this.root = root;
        Directory.CreateDirectory(root);
    }

    public T? Read<T>(string name)
    {
        foreach (var path in new[] { PathOf(name), PathOf(name) + ".spare" })
        {
            try
            {
                using var stream = File.OpenRead(path);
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
            if (File.Exists(path)) File.Replace(temp, path, path + ".spare");
            else File.Move(temp, path);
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
        var path = PathOf(name, ".lock");
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                using (var writer = new StreamWriter(stream, leaveOpen: true)) writer.Write($"pid:{Environment.ProcessId}");
                return new Held(stream, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                var holder = HolderOf(path);
                if (holder is { } pid && !Alive(pid)) { TryDelete(path); continue; }
                if (clock.Elapsed >= wait)
                    throw new TimeoutException($"'{name}' is locked by process {holder?.ToString() ?? "unknown"}");
                Thread.Sleep(10);
            }
        }
    }

    string PathOf(string name, string extension = ".json")
    {
        if (name.Length == 0 || Path.GetFileName(name) != name) throw new ArgumentException($"'{name}' is not a plain name", nameof(name));
        return Path.Combine(root, name + extension);
    }

    static int? HolderOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd();
            return text.StartsWith("pid:") && int.TryParse(text.AsSpan(4), out var pid) ? pid : null;
        }
        catch (IOException) { return null; }
    }

    static bool Alive(int pid)
    {
        try { using var _ = Process.GetProcessById(pid); return true; }
        catch (ArgumentException) { return false; }
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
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
