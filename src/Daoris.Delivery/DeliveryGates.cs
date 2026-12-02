using System.Text;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>A declared gate: a process in the run's copy (under the machine's `heavy` places where it is heavy) with its own deadline.
/// The whole output is kept in the run's folder, each line as rows may show it (the copy's root relative, the home `~`); a red's findings are its last lines.</summary>
public sealed partial class Delivery
{
    const int FindingLines = 40;

    async Task<Result> RunGateAsync(string id, Gate gate, string copyPath, string tree, TimeSpan limit, CancellationToken ct)
    {
        var words = SplitCommand(gate.Run);
        var spec = new ProcessSpec(words[0], words[1..], copyPath, new Dictionary<string, string?>(), false, "");

        var keep = Path.Combine(folder, id);
        Directory.CreateDirectory(keep);
        await using var process = held.Start(spec, $"gate:{id}:{gate.Name}");
        await using var log = new StreamWriter(Path.Combine(keep, $"{Uri.EscapeDataString(gate.Name)}.{tree[..8]}.log"), false, new UTF8Encoding(false)) { AutoFlush = true };
        var tail = new Queue<string>();
        var gateway = new object();
        var scrubbed = CopyPaths.Scrubber(copyPath);   // the copy's roots and the home read once a gate, not once a line
        async Task Pump(IAsyncEnumerable<string> lines)
        {
            await foreach (var said in lines)
                lock (gateway)
                {
                    var line = scrubbed(said);
                    log.WriteLine(line);
                    tail.Enqueue(line);
                    if (tail.Count > FindingLines) tail.Dequeue();
                }
        }
        var pumping = Task.WhenAll(Pump(process.Lines), Pump(process.ErrorLines));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit);   // begun when the place was granted
        Outcome outcome;
        try
        {
            outcome = await process.Exited.WaitAsync(deadline.Token) == 0 ? Outcome.Pass : Outcome.Red;
            await pumping;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await process.EndTreeAsync();
            await pumping;
            outcome = Outcome.TimedOut;
            lock (gateway) tail.Enqueue($"[ended: no answer within {gate.Minutes ?? DefaultGateMinutes} minutes]");
        }
        lock (gateway) return new Result(outcome, outcome == Outcome.Pass ? null : string.Join('\n', tail.TakeLast(FindingLines)), null, outcome == Outcome.Red && Moved(gate, copyPath));
    }

    /// <summary>Whether the candidate's own declaration (its copy's `daoris.json`) names the gate otherwise, or not at all: it still runs as the line declares it.</summary>
    static bool Moved(Gate gate, string copyPath)
    {
        try
        {
            var file = Path.Combine(copyPath, Declaration.File);
            if (!File.Exists(file)) return false;
            var own = Declaration.Parse(File.ReadAllText(file)).Gates.FirstOrDefault(g => g.Name == gate.Name);
            return own is null || own.Run != gate.Run;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>A command line as words: split at spaces, a double-quoted stretch is one word. No shell is involved, so the program is a
    /// program, and what it needs to be found is on PATH.</summary>
    static string[] SplitCommand(string command)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var quoted = false;
        var started = false;
        foreach (var c in command)
        {
            if (c == '"') { quoted = !quoted; started = true; }
            else if (char.IsWhiteSpace(c) && !quoted) { if (started) words.Add(word.ToString()); word.Clear(); started = false; }
            else { word.Append(c); started = true; }
        }
        if (started) words.Add(word.ToString());
        return words.Count > 0 ? [.. words] : throw new ArgumentException("a gate names no program to run");
    }
}
