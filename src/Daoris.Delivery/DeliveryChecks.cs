using System.Diagnostics;
using System.Text;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>A declared check: a process in the run's copy (under the machine's `heavy` places where it is heavy) with its own deadline.
/// The whole output is kept in the run's folder, each line as rows may show it (the copy's root relative, the home `~`); a red's findings are its last lines.</summary>
public sealed partial class Delivery
{
    const int FindingLines = 40;

    /// <summary>The builder's `run_check`: a check the repository declares at the main checkout's committed head (as a landing runs it, never the copy's own
    /// `daoris.json`), by name, run by the one check runner in the run's copy, under the machine's `heavy` places where it is heavy; the timeout covers the wait
    /// for that place too. Its output is bounded as <see cref="ToolOutput"/> says and kept nowhere else: no log, so a run's row never shows a check's as its
    /// check's. A name the line does not declare is refused, naming those it does; a run that has ended is refused.</summary>
    public async Task<Ran> CheckAsync(SessionId run, string name, TimeSpan timeout, CancellationToken ct)
    {
        var state = Fold(run.Value);
        if (state.Stopped is not null || state.Landed is not null) throw new InvalidOperationException("The run has ended, so no check runs in its copy.");
        var checks = Declaration.At(options.Locate(new RepoId(state.Taken.Repo))).Checks.Where(c => c.Run is not null).ToList();
        var check = checks.FirstOrDefault(g => g.Name == name) ?? throw new ArgumentException($"No check named \"{name}\". "
            + (checks.Count == 0 ? "This repository declares no checks." : $"Declared checks: {string.Join(", ", checks.Select(g => g.Name))}."));
        var begun = Stopwatch.GetTimestamp();
        using var waited = CancellationTokenSource.CreateLinkedTokenSource(ct);
        waited.CancelAfter(timeout);
        Lease? place;
        try { place = await HeavyPlaceAsync(check, run.Value, $"check {check.Name}", $"{run.Value}:check:{Guid.NewGuid():N}", waited.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Ran(Outcome.TimedOut, "[no heavy place came free within the timeout, so the check never began]"); }
        await using (place)
        {
            var whole = new ToolOutput();
            var result = await RunCheckAsync(run.Value, check, state.Taken.CopyPath, null, timeout - Stopwatch.GetElapsedTime(begun), ct, line => whole.Add(line + "\n"));
            return new Ran(result.Outcome, whole.Text(result.Outcome != Outcome.Pass));
        }
    }

    /// <summary>The machine's heavy place for a check marked heavy (waiting for one to come free); none for any other.</summary>
    async Task<Lease?> HeavyPlaceAsync(Check check, string holder, string reason, string token, CancellationToken ct) =>
        check.Heavy ? await options.Leases.TakeAsync("heavy", options.HeavyPlaces, holder, reason, token, ct) : null;

    /// <summary>A check's run through the one bounded run (`HeldProcesses.RunAsync`): each line as rows may show it into the run's log (none for a check, which
    /// passes no tree) and its last lines; ended at the limit.</summary>
    async Task<Result> RunCheckAsync(string id, Check check, string copyPath, string? tree, TimeSpan limit, CancellationToken ct, Action<string>? heard = null)
    {
        var words = SplitCommand(check.Run!);
        var spec = new ProcessSpec(words[0], words[1..], copyPath, new Dictionary<string, string?>(), false, "");
        StreamWriter? log = null;
        if (tree is not null)
        {
            Directory.CreateDirectory(Path.Combine(folder, id));
            log = new StreamWriter(Path.Combine(folder, id, $"{Uri.EscapeDataString(check.Name)}.{tree[..8]}.log"), false, new UTF8Encoding(false)) { AutoFlush = true };
        }
        await using (log)
        {
            var tail = new Queue<string>();
            var scrubbed = CopyPaths.Scrubber(copyPath);   // the copy's roots and the home read once a check, not once a line
            var code = await held.RunAsync(spec, $"check:{id}:{check.Name}", limit, said =>
            {
                var line = scrubbed(said);
                lock (tail)
                {
                    log?.WriteLine(line);
                    heard?.Invoke(line);
                    tail.Enqueue(line);
                    if (tail.Count > FindingLines) tail.Dequeue();
                }
            }, ct);
            var outcome = code is null ? Outcome.TimedOut : code == 0 ? Outcome.Pass : Outcome.Red;
            lock (tail)
            {
                if (code is null) tail.Enqueue($"[ended: no answer within {check.Minutes ?? DefaultCheckMinutes} minutes]");
                return new Result(outcome, outcome == Outcome.Pass ? null : string.Join('\n', tail.TakeLast(FindingLines)), null, outcome == Outcome.Red && Moved(check, copyPath));
            }
        }
    }

    /// <summary>Whether the candidate's own declaration (its copy's `daoris.json`) names the check otherwise, or not at all: it still runs as the line declares it.</summary>
    static bool Moved(Check check, string copyPath)
    {
        try
        {
            var file = Path.Combine(copyPath, Declaration.File);
            if (!File.Exists(file)) return false;
            var own = Declaration.Parse(File.ReadAllText(file)).Checks.FirstOrDefault(g => g.Name == check.Name && g.Run is not null);
            return own is null || own.Run != check.Run;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException or ArgumentException or DeclarationRefused) { return false; }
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
        return words.Count > 0 ? [.. words] : throw new ArgumentException("a check names no program to run");
    }
}
