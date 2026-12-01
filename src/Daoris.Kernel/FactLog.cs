using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>One append-only JSON-lines file per stream. A state is always a fold of the facts, never stored. Writers of any
/// process serialise on a lock file beside the stream; the sequence is read from the file's tail at each append, never cached. A fact appended
/// with an envelope carries it on its own line, and is told to the journal the bus attached, if any, after it is flushed.</summary>
public sealed class FactLog<T>
{
    static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    sealed record Line(long Seq, DateTimeOffset At, T Fact, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Envelope? Envelope = null);

    readonly string path;
    readonly string lockName;
    readonly FileStore locks;
    readonly IClock clock;
    IReadOnlyList<long> unreadable = [];
    Action<long, Envelope>? journal;

    public FactLog(string folder, string stream, IClock clock)
    {
        if (stream.Length == 0 || Path.GetFileName(stream) != stream) throw new ArgumentException($"'{stream}' is not a plain name", nameof(stream));
        locks = new FileStore(folder);
        path = Path.Combine(folder, stream + ".jsonl");
        lockName = stream + "-log";
        Stream = stream;
        this.clock = clock;
    }

    public string Stream { get; }

    /// <summary>Tells <paramref name="tell"/> each enveloped fact the log holds, then each one appended from now on, under the stream's lock: a fact
    /// whose journal line a kill lost is told again, and the journal keeps one line per fact.</summary>
    public void Journal(Action<long, Envelope> tell)
    {
        using var _ = locks.Lock(lockName, LockWait);
        foreach (var line in Scan()) if (line.Envelope is { } envelope) tell(line.Seq, envelope);
        journal = tell;
    }

    /// <summary>The 1-based line numbers, at the last read, of complete lines that are not a fact (a torn append is one). They stay
    /// in the file; nothing is dropped silently.</summary>
    public IReadOnlyList<long> Unreadable => unreadable;

    /// <summary>Written and flushed to disk before it returns; returns the fact's sequence, which starts at 1.</summary>
    public long Append(T fact, Envelope? envelope = null)
    {
        using var _ = locks.Lock(lockName, LockWait);
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > 0)
        {
            // A crash mid-append leaves a last line with no newline; end it so the next fact starts on its own line.
            stream.Seek(-1, SeekOrigin.End);
            if (stream.ReadByte() != '\n') { stream.WriteByte((byte)'\n'); stream.Flush(); }
        }
        var seq = LastSeq(stream) + 1;
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Line(seq, clock.Now, fact, envelope), Options) + "\n");
        stream.Seek(0, SeekOrigin.End);
        stream.Write(bytes);
        stream.Flush(true);
        if (envelope is not null) journal?.Invoke(seq, envelope);
        return seq;
    }

    public IReadOnlyList<(long Seq, DateTimeOffset At, T Fact)> Read(long after = 0) =>
        Scan().Where(l => l.Seq > after).Select(l => (l.Seq, l.At, l.Fact)).ToList();

    public TState Fold<TState>(TState seed, Func<TState, T, TState> step) =>
        Read().Aggregate(seed, (state, entry) => step(state, entry.Fact));

    /// <summary>The sequence of the last complete line that is a fact, read backwards from the end of a file that ends with a newline (or is
    /// empty): the window doubles until it holds one or reaches the start. Nothing is cached, so another process's append is always seen.</summary>
    static long LastSeq(FileStream stream)
    {
        for (long window = 4096; ; window *= 2)
        {
            var from = Math.Max(0, stream.Length - window);
            var bytes = new byte[stream.Length - from];
            stream.Seek(from, SeekOrigin.Begin);
            stream.ReadExactly(bytes);
            var lines = Encoding.UTF8.GetString(bytes).Split('\n');
            for (var i = lines.Length - 2; i >= (from == 0 ? 0 : 1); i--)   // the first piece of a window past the start may be cut
                if (Parse(lines[i]) is { } line) return line.Seq;
            if (from == 0) return 0;
        }
    }

    static Line? Parse(string text)
    {
        try { return JsonSerializer.Deserialize<Line>(text, Options); }
        catch (JsonException) { return null; }
    }

    /// <summary>Complete lines only: a last line with no newline is an append not yet finished and is not read.</summary>
    List<Line> Scan()
    {
        var facts = new List<Line>();
        var bad = new List<long>();
        if (File.Exists(path))
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = reader.ReadToEnd();
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length - 1; i++)
            {
                if (Parse(lines[i]) is { } line) facts.Add(line);
                else bad.Add(i + 1);
            }
        }
        unreadable = bad;
        return facts;
    }
}
