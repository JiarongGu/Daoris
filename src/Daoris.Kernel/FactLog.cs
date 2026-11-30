using System.Text;
using System.Text.Json;

namespace Daoris.Kernel;

/// <summary>One append-only JSON-lines file per stream. A state is always a fold of the facts, never stored.</summary>
public sealed class FactLog<T>
{
    sealed record Line(long Seq, DateTimeOffset At, T Fact);

    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    readonly string path;
    readonly IClock clock;
    readonly object gate = new();
    long last = -1;

    public FactLog(string folder, string stream, IClock clock)
    {
        if (stream.Length == 0 || Path.GetFileName(stream) != stream) throw new ArgumentException($"'{stream}' is not a plain name", nameof(stream));
        Directory.CreateDirectory(folder);
        path = Path.Combine(folder, stream + ".jsonl");
        this.clock = clock;
    }

    /// <summary>Written and flushed to disk before it returns; returns the fact's sequence, which starts at 1.</summary>
    public long Append(T fact)
    {
        lock (gate)
        {
            if (last < 0) last = ReadAll().Select(l => l.Seq).DefaultIfEmpty(0).Max();
            var line = new Line(last + 1, clock.Now, fact);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(line, Options) + "\n");
            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(bytes);
            stream.Flush(true);
            return last = line.Seq;
        }
    }

    public IReadOnlyList<(long Seq, DateTimeOffset At, T Fact)> Read(long after = 0)
    {
        lock (gate) return ReadAll().Where(l => l.Seq > after).Select(l => (l.Seq, l.At, l.Fact)).ToList();
    }

    public TState Fold<TState>(TState seed, Func<TState, T, TState> step) =>
        Read().Aggregate(seed, (state, entry) => step(state, entry.Fact));

    /// <summary>A line torn by a crash (the last one) is skipped; it was never acknowledged.</summary>
    IEnumerable<Line> ReadAll()
    {
        if (!File.Exists(path)) yield break;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } text)
        {
            Line? line;
            try { line = JsonSerializer.Deserialize<Line>(text, Options); }
            catch (JsonException) { continue; }
            if (line is not null) yield return line;
        }
    }
}
