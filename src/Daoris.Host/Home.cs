using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Host;

/// <summary>What the host says when it will not act; the words reach the one who pressed.</summary>
sealed class Refusal(string message) : Exception(message);

/// <summary>The home: where it is, its one holder, the owner's key, the registered repositories and the agents' programs.</summary>
sealed class Home
{
    readonly object gate = new();

    public Home(string folder)
    {
        Folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(Folder);
    }

    /// <summary>`DAORIS_HOME`, else `%LOCALAPPDATA%\Daoris`; nothing is read from any other install.</summary>
    public static Home Open() => new(Environment.GetEnvironmentVariable("DAORIS_HOME") is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris"));

    public string Folder { get; }
    public string Sub(string name) => Path.Combine(Folder, name);
    string KeyFile => Sub("owner.key");

    /// <summary>The pipe's name: the user and a hash of the home, so each user's each home has its own.</summary>
    public string Pipe
    {
        get
        {
            var id = OperatingSystem.IsWindows() ? Folder.TrimEnd('\\', '/').ToLowerInvariant() : Folder.TrimEnd('/');
            return $"daoris-{Environment.UserName.ToLowerInvariant()}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..12]}";
        }
    }

    /// <summary>Takes `host.lock` for the life of the process, naming the holder; refuses, naming the holder, when it is held. The file stays
    /// readable (and not writable) to others while held, so a refusal can say who holds it.</summary>
    public FileStream TakeLock()
    {
        var path = Sub("host.lock");
        FileStream stream;
        try { stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); }
        catch (IOException)
        {
            throw new Refusal($"this home is held by another host: {HolderText(path)}");
        }
        var holder = JsonSerializer.SerializeToUtf8Bytes(new { pid = Environment.ProcessId, pipe = Pipe, since = DateTimeOffset.UtcNow });
        stream.SetLength(0);
        stream.Write(holder);
        stream.Flush();
        return stream;
    }

    static string HolderText(string path)
    {
        try
        {
            using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var holder = JsonNode.Parse(new StreamReader(read).ReadToEnd());
            return $"pid {holder?["pid"]}, pipe {holder?["pipe"]}, since {holder?["since"]}";
        }
        catch (Exception e) when (e is IOException or JsonException) { return "its holder is not readable"; }
    }

    /// <summary>The owner's key: 32 random bytes made at the first start, its file limited to the current user from its creation.</summary>
    public byte[] EnsureKey(Action<string> log)
    {
        const int Length = 32;
        foreach (var left in Directory.GetFiles(Folder, "owner.key.*.tmp")) File.Delete(left);   // a start that crashed part-way
        if (File.Exists(KeyFile))
        {
            var found = File.ReadAllBytes(KeyFile);
            if (found.Length == Length) return found;
            log($"owner.key held {found.Length} bytes, not {Length}; a new key was made");
        }
        // Written where it cannot be read by others (the file's access is set as it is created), then moved into place: a crash leaves the old
        // key or the new one, never a short or empty one.
        var key = RandomNumberGenerator.GetBytes(Length);
        var temp = Sub($"owner.key.{Guid.NewGuid():N}.tmp");
        using (var stream = Limited.Create(temp)) stream.Write(key);
        File.Move(temp, KeyFile, true);
        return key;
    }

    /// <summary>What a client signs with; it can read it, being the owner.</summary>
    public byte[] ReadKey() => File.Exists(KeyFile) ? File.ReadAllBytes(KeyFile) : throw new Refusal("no host has served this home yet (there is no owner.key)");

    // ---- repositories.json: name -> path ----

    public IReadOnlyDictionary<string, string> Repositories()
    {
        lock (gate)
            return File.Exists(Sub("repositories.json")) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Sub("repositories.json"))) ?? [] : [];
    }

    public void AddRepository(string name, string path)
    {
        lock (gate)
        {
            var all = new Dictionary<string, string>(Repositories()) { [name] = path };
            var temp = Sub("repositories.json.tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(all));
            File.Move(temp, Sub("repositories.json"), true);
        }
    }

    // ---- agents.json: what the owner configures of the agents' programs (optional) ----

    public (IReadOnlyDictionary<string, string> Programs, string? ClaudeExecutable) AgentPrograms()
    {
        if (!File.Exists(Sub("agents.json"))) return (new Dictionary<string, string>(), null);
        var json = JsonNode.Parse(File.ReadAllText(Sub("agents.json")))?.AsObject();
        var programs = json?["programs"]?.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>()) ?? [];
        return (programs, json?["claudeExecutable"]?.GetValue<string>());
    }
}
