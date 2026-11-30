using System.Text;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>A declared gate: a process in the run's copy (under the machine's `heavy` places where it is heavy) with its own deadline.
/// The whole output is kept in the run's folder; a red's findings are its last lines.</summary>
public sealed partial class Delivery
{
    const int FindingLines = 40;

    async Task<Result> RunGateAsync(string id, RunState run, Gate gate, TimeSpan limit, CancellationToken ct)
    {
        var words = SplitCommand(gate.Run);
        var spec = new ProcessSpec(words[0], words[1..], run.Taken.CopyPath, new Dictionary<string, string?>(), false, "");
        await using var place = gate.Heavy ? await options.Leases.TakeAsync("heavy", options.HeavyPlaces, id, $"gate {gate.Name}", $"{id}:{gate.Name}", ct) : null;

        var keep = Path.Combine(folder, id);
        Directory.CreateDirectory(keep);
        await using var process = held.Start(spec, $"gate:{id}:{gate.Name}");
        await using var log = new StreamWriter(Path.Combine(keep, $"{Uri.EscapeDataString(gate.Name)}.{run.Candidate!.Tree[..8]}.log"), false, new UTF8Encoding(false));
        var tail = new Queue<string>();
        var gateway = new object();
        async Task Pump(IAsyncEnumerable<string> lines)
        {
            await foreach (var line in lines)
                lock (gateway)
                {
                    log.WriteLine(line);
                    tail.Enqueue(line);
                    if (tail.Count > FindingLines) tail.Dequeue();
                }
        }
        var pumping = Task.WhenAll(Pump(process.Lines), Pump(process.ErrorLines));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit);   // from the start, after the wait for a place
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
        lock (gateway) return new Result(outcome, outcome == Outcome.Pass ? null : string.Join('\n', tail.TakeLast(FindingLines)), null);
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
