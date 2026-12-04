using System.Text;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>A declared check: a process in the landing's copy, admitted by the scheduler from what the machine reads, with its own deadline.
/// The whole output is kept in the landing's folder, each line as rows may show it (the copy's root relative, the home `~`); a red's findings are its last lines.</summary>
public sealed partial class Delivery
{
    const int FindingLines = 40;

    /// <summary>The builder's `run_check`: a check the repository declares at the main checkout's committed head (as a landing runs it, never the copy's own
    /// `daoris.json`), by name, run by the one check runner in the path the session passes (its copy), once the scheduler admits it; the timeout covers the run alone, the wait has the check's own bound and
    /// the answer says how long it waited. Its output is bounded as <see cref="ToolOutput"/> says and kept nowhere else: no log, so a landing's row never shows a check's as its
    /// check's. A name the line does not declare is refused, naming those it does.</summary>
    public async Task<Ran> CheckAsync(SessionId session, RepoId repo, string copyPath, string name, TimeSpan timeout, CancellationToken ct)
    {
        var checks = Declaration.At(options.Locate(repo)).Checks.Where(c => c.Run is not null).ToList();
        var check = checks.FirstOrDefault(g => g.Name == name) ?? throw new ArgumentException($"No check named \"{name}\". "
            + (checks.Count == 0 ? "This repository declares no checks." : $"Declared checks: {string.Join(", ", checks.Select(g => g.Name))}."));
        await using var place = await PlaceAsync(check, session.Value, repo, ct);
        var whole = new ToolOutput();
        var result = await RunCheckAsync(session.Value, check, copyPath, null, place.Stretch(timeout), ct, place, line => whole.Add(line + "\n"));
        var waited = place.Waited.TotalSeconds >= 1 ? $"[waited {(int)place.Waited.TotalSeconds} seconds for the machine{(place.Squeezed ? ", then started on a busy machine" : "")}]\n" : "";
        return new Ran(result.Outcome, waited + whole.Text(result.Outcome != Outcome.Pass));
    }

    /// <summary>The scheduler's place for a command check, asked every time: a cheap check learns a small cost and is admitted at once. Its own span is how long it may wait.</summary>
    async Task<Place> PlaceAsync(Check check, string holder, RepoId repo, CancellationToken ct)
    {
        var ask = new Ask(Ask.Check, holder, check.Name, TimeSpan.FromMinutes(check.Minutes ?? DefaultCheckMinutes) * options.Minute.TotalMinutes) { Repo = repo.Value };
        lock (askedPlaces) askedPlaces[holder] = (ask, clock.Now);   // while it waits, the landing's row for the check says why
        try { return await options.Scheduler.TakeAsync(ask, ct); }
        finally { lock (askedPlaces) askedPlaces.Remove(holder); }
    }

    /// <summary>The requirement a landing waits to start, the words that say why and until when it may wait: a check's place (its bound, after which it starts squeezed), else its open
    /// reading's session (its own key, <see cref="ReaderSession"/>: a maker's reset, else its bound); none where it waits on nothing.</summary>
    (string Name, Words Why, DateTimeOffset Deadline)? Waiting(string id, LandingState landing)
    {
        (Ask Ask, DateTimeOffset At) asked;
        bool checking;
        lock (askedPlaces) checking = askedPlaces.TryGetValue(id, out asked);   // its own lock: a rows build holds the feed's gate and must never wait on `sync`
        if (checking) return options.Scheduler.Why(asked.Ask) is { } why ? (asked.Ask.Name, why, asked.At + asked.Ask.Patience) : null;
        return landing.Open is { Who: var who } open && who.StartsWith("role:", StringComparison.Ordinal)
            && options.Scheduler.Wait(Ask.Session, ReaderSession(id, who["role:".Length..])) is { } wait ? (open.Requirement, wait.Why, wait.Until) : null;
    }

    /// <summary>The session a landing's reading of a role is to the scheduler: what it is asked under, and what its requirement row reads its wait by.</summary>
    static string ReaderSession(string id, string role) => $"{id}:{role}";

    /// <summary>A check's run through the one bounded run (`HeldProcesses.RunAsync`): each line as rows may show it into the landing's log (none for a check, which
    /// passes no tree) and its last lines; ended at the limit.</summary>
    async Task<Result> RunCheckAsync(string id, Check check, string copyPath, string? tree, TimeSpan limit, CancellationToken ct, Place? place = null, Action<string>? heard = null)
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
            }, ct, place);
            var outcome = code is null ? Outcome.TimedOut : code == 0 ? Outcome.Pass : Outcome.Red;
            if (outcome == Outcome.Pass) place?.Teach();   // a run that ended on its own, and well, is what the next is judged on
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
