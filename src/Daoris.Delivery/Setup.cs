using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using LibGit2Sharp;

namespace Daoris.Delivery;

/// <summary>Where a set-up value comes from: the repository (its `daoris.json`, or its `daoris.lock` for the doctrine), the machine's casting (a role's,
/// at its own place or a wider one), Daoris's default, or root's choice that Apply writes.</summary>
public enum Source { Declared, Cast, Default, Chosen }

/// <summary>One value of a repository's set-up, as text (a list is one item a line; a role `agent/account`, or
/// nothing where it is vacant), and where it comes from: `At` is the place of a role's casting row. `Clears` says whether *Clear* sets something back here,
/// and `Fixed` that the value cannot be changed (an adopted doctrine: nothing un-adopts it).</summary>
public sealed record Choice(string Key, string Value, Source Source, string? At = null, bool Clears = false, bool Fixed = false);

/// <summary>A file the doctrine command names: relative with `/`, and the digest of what it writes there (none: it removes the file).</summary>
public sealed record DoctrineFile(string Path, string? Sha);

/// <summary>How a run of the doctrine command ended: done, refused in its own words, given no answer within its deadline, or not found where Daoris ships it.</summary>
public enum DoctrineEnd { Done, Refused, Late, Missing }

/// <summary>What the doctrine command said: how it ended, the files it names (what it would write, or wrote), and its own words (where it is missing, its path).</summary>
public sealed record DoctrineSaid(DoctrineEnd End, IReadOnlyList<DoctrineFile> Files, string Said)
{
    public bool Ok => End == DoctrineEnd.Done;
}

/// <summary>The doctrine command run in a repository's main checkout: `daoris apply --plan`, which writes nothing, and `daoris apply`.</summary>
public interface IDoctrine
{
    Task<DoctrineSaid> PlanAsync(string main, CancellationToken ct);
    Task<DoctrineSaid> ApplyAsync(string main, CancellationToken ct);
}

public enum StepOutcome { Done, Refused, Skipped }

/// <summary>One step of Apply and its outcome; a refused or skipped step says why where there is a reason, and `Left` names the files that changed meanwhile
/// and were left as they are, as neither the plan nor the doctrine named them.</summary>
public sealed record SetupStep(string Name, StepOutcome Outcome, Words? Why = null, IReadOnlyList<string>? Left = null);

/// <summary>A file the plan writes: `daoris.json` with its text before (null: there is none) and after; a doctrine file with neither (the command writes
/// it) and the digest of what it writes (none: it removes it).</summary>
public sealed record PlannedFile(string Path, string? Before, string? After, string? Sha = null);

/// <summary>A casting row the plan writes at the repository's place: who holds the role there before and after (null: vacant), and whether the place's own
/// row is removed (the wider one then covers it) rather than written.</summary>
public sealed record PlannedCast(string Role, Seat? Before, Seat? After, bool Removes);

/// <summary>What a plan warns of: a short title, and why, with where it leads.</summary>

/// <summary>The plan of one repository's set-up: the values, the files and the casting rows it writes, what stops it, the tip it was read at and the
/// repository's place; what it warns of (it never stops it: root decides), the message of the commit it makes and who it commits as (`Author`, the repository's own identity else Daoris's). `Digest` binds an Apply to the plan it
/// was shown: the line's tip, each file's text after, each casting row.</summary>
public sealed record SetupPlan(string Line, bool Push, bool Adopt, IReadOnlyList<Choice> Choices, IReadOnlyList<PlannedFile> Files, IReadOnlyList<PlannedCast> Casts,
    IReadOnlyList<Words> Stops, string? Head, string Place, string Message)
{
    public string? Author { get; init; }

    /// <summary>What the plan warns of and never stops: root decides.</summary>
    public IReadOnlyList<Words> Warns { get; init; } = [];

    /// <summary>Apply is offered only when something changes and nothing stops it.</summary>
    public bool Ready => Stops.Count == 0 && Files.Count + Casts.Count > 0;

    public string Digest => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',
        [Head ?? "", Line, Push.ToString(), .. Files.Select(f => $"{f.Path}\0{f.After ?? f.Sha}"), .. Casts.Select(c => $"{c.Role}\0{c.Before}\0{c.After}\0{c.Removes}")]))));
}

/// <summary>A repository's set-up (`docs/rebuild/16-setup.md`): the choices of how its work lands read from its `daoris.json` and who drives it from the
/// machine's casting, over root's draft; the plan of what changes (computed, nothing written); and Apply's steps: the declaration, the doctrine, one
/// commit on the line, the push where chosen, and the casting rows through its port.</summary>
public sealed class Setup(IDoctrine doctrine, Func<RepoId, string, CancellationToken, Task> push, ISeats seats)
{
    public static readonly IReadOnlyList<string> Keys = ["line", "push", "checks", "reader", "generated", "doctrine"];
    public static readonly IReadOnlyList<string> Steps = ["check", "declaration", "doctrine", "commit", "push", "casting"];
    public const string Message = "chore(daoris): set this repository up: how its work lands";

    static readonly Dictionary<string, string> Defaults = new() { ["line"] = "main", ["push"] = "no", ["checks"] = "", ["reader"] = "no", ["generated"] = "", ["doctrine"] = "no" };
    static readonly Regex Branch = new(@"^[A-Za-z0-9._/][A-Za-z0-9._/-]*$");
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static Words Say(string key, params (string Name, string Value)[] args) => DeliveryWords.Say(key, args);

    static string Listed(IEnumerable<string> paths)
    {
        var all = paths.Order(StringComparer.Ordinal).ToList();
        return string.Join(", ", all.Take(5)) + (all.Count > 5 ? ", …" : "");
    }

    /// <summary>What the plan is read from, cheaply: the checkout's branch and tip, its `daoris.json` and `daoris.lock`, and the casting of its roles. A plan
    /// need be read again only where this or the draft moved; Apply reads it again whatever.</summary>
    public string Stamp(RepoId repo, string main)
    {
        string? tip = null;
        try { using var git = new Repository(main); tip = $"{git.Head.FriendlyName} {git.Head.Tip?.Sha}"; }
        catch (RepositoryNotFoundException) { }
        var declaration = Path.Combine(main, Declaration.File);
        var (table, at) = (seats.Read(), seats.PlaceOf(repo));
        return string.Join('\n', [tip ?? "", File.Exists(declaration) ? File.ReadAllText(declaration) : "", File.Exists(Path.Combine(main, "daoris.lock")).ToString(),
            $"{table.Fresh}|{table.Readable}", .. CastRoles.All.Select(r => $"{table.Own(r, at)}|{table.Wider(r, at)}")]);
    }

    public async Task<SetupPlan> PlanAsync(RepoId repo, string main, IReadOnlyDictionary<string, string?> draft, CancellationToken ct)
    {
        var stops = new List<Words>();
        var before = File.Exists(Path.Combine(main, Declaration.File)) ? File.ReadAllText(Path.Combine(main, Declaration.File)) : null;
        JsonObject? read = null, original = null;
        try
        {
            original = read = before is null ? [] : JsonNode.Parse(before) as JsonObject ?? throw new JsonException("it is not one object");
            read = Renamed(read);   // the old form is shown as the change that rewrites it
            Declaration.Parse(read.ToJsonString());
        }
        catch (Exception e) when (e is JsonException or DeclarationRefused) { stops.Add(Say(DeliveryWords.SetupUnparsed, ("why", e.Message))); read = null; }
        var declared = Read(read);
        var adopted = File.Exists(Path.Combine(main, "daoris.lock"));
        if (adopted) declared["doctrine"] = "yes";

        var choices = Keys.Select(key =>
        {
            var has = declared.GetValueOrDefault(key);
            if (key == "doctrine" && adopted) return new Choice(key, "yes", Source.Declared, Fixed: true);   // nothing un-adopts it
            if (!draft.TryGetValue(key, out var wanted)) return has is null ? new Choice(key, Defaults[key], Source.Default) : new Choice(key, has, Source.Declared, Clears: true);
            if (wanted is null) return new Choice(key, Defaults[key], Source.Default);
            var normal = Normal(key, wanted);
            return normal == (has ?? Defaults[key]) ? new Choice(key, normal, has is null ? Source.Default : Source.Declared, Clears: has is not null)
                : new Choice(key, normal, Source.Chosen, Clears: true);
        }).ToList();
        string Of(string key) => choices.First(c => c.Key == key).Value;
        // A value that is not well formed is a stop in words; nothing is computed from it (the line is checked whatever its source, before git reads it).
        var bad = choices.Where(c => (c.Source == Source.Chosen || c.Key == "line") && !WellFormed(c.Key, c.Value)).ToList();
        foreach (var b in bad) stops.Add(Say(DeliveryWords.SetupValue, ("key", b.Key), ("value", b.Value)));
        var place = seats.PlaceOf(repo);
        var casts = Casting(repo, place, draft, choices, stops);

        var files = new List<PlannedFile>();
        var changed = choices.Where(c => Keys.Contains(c.Key) && c.Key != "doctrine" && (c.Source == Source.Chosen || draft.TryGetValue(c.Key, out var d) && d is null && declared.ContainsKey(c.Key))).ToList();
        if (read is not null && bad.Count == 0 && Written(original!, read, changed, choices, before is null) is { } after)
        {
            try { Declaration.Parse(after); files.Add(new(Declaration.File, before, after)); }   // what would be written must be read back
            catch (DeclarationRefused e) { stops.Add(Say(DeliveryWords.SetupUnparsed, ("why", e.Message))); }
        }
        Repository? git = null;
        try { git = new Repository(main); }
        catch (RepositoryNotFoundException) { }
        using (git)
        {
            var head = git?.Head.Tip?.Sha;
            if (Of("doctrine") == "yes" && git is not null)
            {
                var said = await doctrine.PlanAsync(main, ct);
                if (!said.Ok) stops.Add(said.End switch
                {
                    DoctrineEnd.Missing => Say(DeliveryWords.SetupMissing, ("path", said.Said)),
                    DoctrineEnd.Late => Say(DeliveryWords.SetupLate),
                    _ => Say(DeliveryWords.SetupDoctrine, ("said", said.Said)),
                });
                else files.AddRange(said.Files.Select(f => new PlannedFile(f.Path, null, null, f.Sha)));
            }
            if (files.Count > 0) stops.AddRange(Blocks(git, main, Of("line"), files));   // a plan of casting rows alone changes no file of the repository
            var seated = casts.FirstOrDefault(c => c.Role == "reader") is { } planned ? planned.After is not null : (seats.Read() is var table && (table.Own("reader", place) ?? table.Wider("reader", place)) is not null);
            return new SetupPlan(Of("line"), Of("push") == "yes", Of("doctrine") == "yes", choices, files, casts, stops, head, place,
                MessageOf(before is null, files.Any(f => f.After is null), changed, original is not null && !ReferenceEquals(original, read))) { Author = git is null ? null : Daoris.Copies.CommitIdentity.Of(git, DateTimeOffset.Now).Name,
                    Warns = Of("reader") == "yes" && !seated ? [Say(DeliveryWords.SetupWarnReader)] : [] };
        }
    }

    /// <summary>The commit's message: the first set-up's where the repository had no declaration, else what the plan changes, in the order of the choices.</summary>
    static string MessageOf(bool fresh, bool adopts, IEnumerable<Choice> changed, bool renamed)
    {
        var said = changed.Select(c => (c.Key, c.Value) switch
        {
            ("line", var line) => $"land work on {line}",
            ("push", "yes") => "push the line after a landing",
            ("push", _) => "stop pushing the line",
            ("checks", "") => "remove the checks",
            ("checks", var checks) => Lines(checks).Select(l => l.Split(':')[0].Trim()).ToList() is var names ? $"set the {string.Join(", ", names)} check{(names.Count > 1 ? "s" : "")}" : null,
            ("reader", "yes") => "have the changes read before they land",
            ("reader", _) => "stop reading the changes before they land",
            ("generated", "") => "clear the generated paths",
            _ => "set the generated paths",
        }).OfType<string>().ToList();
        if (renamed) said.Insert(0, "write the checks as one list");
        if (adopts) said.Add("adopt Daoris's doctrine");
        return fresh ? Message + (adopts ? ", and the doctrine its agents read" : "") : said.Count == 0 ? Message : "chore(daoris): " + string.Join("; ", said);
    }

    /// <summary>Who drives, a choice per role, and the casting rows the draft changes at the repository's place: a pick writes the place's own row (keeping
    /// the model, effort and mode of the holder it replaces where the agent stays the same), *Clear* removes it so the wider row covers the role. A pick
    /// of who holds it already changes nothing. The builder, held, has its harness mode as a choice of its own (`mode/builder`: own, full or ask), written to
    /// the place's row with whoever holds it.</summary>
    List<PlannedCast> Casting(RepoId repo, string place, IReadOnlyDictionary<string, string?> draft, List<Choice> choices, List<Words> stops)
    {
        var casts = new List<PlannedCast>();
        var table = seats.Read();
        static string Value(Seat? s) => s is null ? "" : $"{s.Agent}/{s.Account}";
        foreach (var role in CastRoles.All)
        {
            var key = $"cast/{role}";
            var (own, wider) = (table.Own(role, place), table.Wider(role, place));
            var now = own ?? wider;
            var shown = now is null ? new Choice(key, "", Source.Default) : new Choice(key, Value(now), table.Fresh ? Source.Default : Source.Cast, now.Place, Clears: own is not null);
            if (!draft.TryGetValue(key, out var wanted) || wanted is null && own is null) choices.Add(shown);
            else if (wanted is null)
            {
                choices.Add(new Choice(key, Value(wider), Source.Chosen, wider?.Place));
                casts.Add(new PlannedCast(role, now, wider, true));
            }
            else if (wanted.Split('/') is not [{ Length: > 0 } agent, { Length: > 0 } account])
            {
                choices.Add(new Choice(key, wanted, Source.Chosen, Clears: true));
                stops.Add(Say(DeliveryWords.SetupValue, ("key", key), ("value", wanted)));
            }
            else if (wanted == Value(now)) choices.Add(shown);
            else
            {
                choices.Add(new Choice(key, wanted, Source.Chosen, place, Clears: true));
                casts.Add(new PlannedCast(role, now, now?.Agent == agent ? now with { Account = account, Place = place } : new Seat(role, place, agent, account, Mode: now?.Mode ?? "own"), false));
            }
            if (role == CastRoles.Builder) Mode(casts, now, draft, choices, stops, place);
        }
        if (!table.Readable && casts.Count > 0) stops.Add(Say(DeliveryWords.SetupCastUnreadable));
        return casts;
    }

    /// <summary>The builder's mode where somebody holds the role after the plan: as it is, or as the draft picks it, laid on the row the plan writes or on the holder there is.</summary>
    static void Mode(List<PlannedCast> casts, Seat? now, IReadOnlyDictionary<string, string?> draft, List<Choice> choices, List<Words> stops, string place)
    {
        const string key = "mode/" + CastRoles.Builder;
        var planned = casts.FirstOrDefault(c => c.Role == CastRoles.Builder);
        if ((planned is null ? now : planned.Removes ? null : planned.After) is not { } holder) return;
        if (!draft.TryGetValue(key, out var wanted) || wanted is null || wanted == holder.Mode) { choices.Add(new Choice(key, holder.Mode, holder.Mode == "own" ? Source.Default : Source.Cast, now?.Place)); return; }
        if (!CastRoles.Modes.Contains(wanted)) { choices.Add(new Choice(key, wanted, Source.Chosen, Clears: true)); stops.Add(Say(DeliveryWords.SetupValue, ("key", key), ("value", wanted))); return; }
        choices.Add(new Choice(key, wanted, Source.Chosen, place, Clears: true));
        if (planned is not null) casts[casts.IndexOf(planned)] = planned with { After = holder with { Mode = wanted, Place = place } };
        else casts.Add(new PlannedCast(CastRoles.Builder, holder, holder with { Mode = wanted, Place = place }, false));
    }

    /// <summary>What stops a change of the repository's files: a folder that is no checkout, a line that does not exist or is not checked out, uncommitted work,
    /// and a planned path the repository ignores (named with the rule that ignores it: its shallowest ignored part). Its commit is by the repository's own identity,
    /// else Daoris's (`CommitIdentity`), so none is missing.</summary>
    static IEnumerable<Words> Blocks(Repository? git, string main, string line, IReadOnlyList<PlannedFile> files)
    {
        if (git is null)
        {
            yield return Say(DeliveryWords.SetupNotGit, ("path", main));
            yield break;
        }
        if (WellFormed("line", line))
        {
            if (git.Branches[line] is not { IsRemote: false }) yield return Say(DeliveryWords.SetupNoLine, ("line", line));
            else if (git.Head.FriendlyName != line) yield return Say(DeliveryWords.SetupOffLine, ("line", line), ("branch", git.Head.FriendlyName));
        }
        var dirty = Changed(git);
        if (dirty.Count > 0) yield return Say(DeliveryWords.SetupDirty, ("files", Listed(dirty)));
        string? Rule(string path)
        {
            if (git.Index[path] is not null || !git.Ignore.IsPathIgnored(path)) return null;
            var parts = path.Split('/');
            for (var i = 1; i < parts.Length; i++)
                if (git.Ignore.IsPathIgnored(string.Join('/', parts[..i]) + "/")) return string.Join('/', parts[..i]) + "/";
            return path;
        }
        foreach (var ignored in files.Select(f => (f.Path, Rule: Rule(f.Path))).Where(f => f.Rule is not null).GroupBy(f => f.Rule!))
            yield return Say(DeliveryWords.SetupIgnored, ("files", Listed(ignored.Select(f => f.Path))), ("rule", ignored.Key));
    }

    /// <summary>Apply's steps, in order. The plan is read again first, and one whose digest differs from the plan shown refuses with nothing written; each
    /// step after a refusal is skipped. A refusal or a fault after the check puts back what Apply wrote (the files the plan and the doctrine name) as they
    /// were at the tip, and leaves any other file as it is, named. The casting rows are written once the repository's files are committed (or there were
    /// none), and only the rows the plan shows.</summary>
    public async Task<IReadOnlyList<SetupStep>> ApplyAsync(RepoId repo, string main, IReadOnlyDictionary<string, string?> draft, string digest, CancellationToken ct)
    {
        var plan = await PlanAsync(repo, main, draft, ct);
        var steps = new List<SetupStep>();
        List<SetupStep> Stop(string name, Words why, IReadOnlyList<string>? left = null) =>
            [.. steps, new SetupStep(name, StepOutcome.Refused, why, left), .. Steps.SkipWhile(s => s != name).Skip(1).Select(s => new SetupStep(s, StepOutcome.Skipped))];
        if (plan.Digest != digest) return Stop("check", Say(DeliveryWords.SetupMoved));
        if (plan.Stops.Count > 0) return Stop("check", plan.Stops[0]);
        steps.Add(new("check", StepOutcome.Done));

        var ours = plan.Files.Select(f => f.Path).ToHashSet();
        var step = "declaration";
        try
        {
            var declaration = plan.Files.FirstOrDefault(f => f.Path == Declaration.File);
            if (declaration?.After is { } after) File.WriteAllText(Path.Combine(main, Declaration.File), after);
            steps.Add(new("declaration", declaration is null ? StepOutcome.Skipped : StepOutcome.Done));
            step = "doctrine";
            if (plan.Adopt && plan.Files.Any(f => f.Path != Declaration.File))
            {
                var said = await doctrine.ApplyAsync(main, ct);
                ours.UnionWith(said.Files.Select(f => f.Path));
                if (!said.Ok)
                    return Stop("doctrine", said.End == DoctrineEnd.Late ? Say(DeliveryWords.SetupRefusedLate) : Say(DeliveryWords.SetupRefusedDoctrine, ("said", said.Said)), PutBack(main, ours));
                steps.Add(new("doctrine", StepOutcome.Done));
            }
            else steps.Add(new("doctrine", StepOutcome.Skipped));

            step = "commit";
            if (plan.Files.Count > 0)
            {
                using var git = new Repository(main);
                var changed = Changed(git);
                var planned = plan.Files.Select(f => f.Path).ToHashSet();
                if (!changed.SetEquals(planned))
                    return Stop("commit", Say(DeliveryWords.SetupUnplanned, ("files", Listed(changed.Except(planned).Concat(planned.Except(changed))))), PutBack(main, ours));
                var by = Daoris.Copies.CommitIdentity.Of(git, DateTimeOffset.Now);
                Commands.Stage(git, planned);
                git.Commit(plan.Message, by, by);
            }
            steps.Add(new("commit", plan.Files.Count > 0 ? StepOutcome.Done : StepOutcome.Skipped));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or LibGit2SharpException)
        {
            return Stop(step, Say(DeliveryWords.SetupFault, ("why", e.Message)), PutBack(main, ours));
        }
        if (!plan.Push || plan.Files.Count == 0) steps.Add(new("push", StepOutcome.Skipped));
        else
        {
            try
            {
                await push(repo, plan.Line, ct);
                steps.Add(new("push", StepOutcome.Done));
            }
            catch (Exception e) when (e is not OperationCanceledException) { steps.Add(new("push", StepOutcome.Refused, Say(DeliveryWords.SetupRefusedPush, ("why", e.Message)))); }
        }
        if (plan.Casts.Count == 0) return [.. steps, new SetupStep("casting", StepOutcome.Skipped)];
        try
        {
            return seats.Write(repo, [.. plan.Casts.Where(c => !c.Removes).Select(c => c.After!)], [.. plan.Casts.Where(c => c.Removes).Select(c => c.Role)])
                ? [.. steps, new SetupStep("casting", StepOutcome.Done)] : [.. steps, new SetupStep("casting", StepOutcome.Refused, Say(DeliveryWords.SetupCastUnreadable))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return [.. steps, new SetupStep("casting", StepOutcome.Refused, Say(DeliveryWords.SetupRefusedCasting, ("why", e.Message)))]; }
    }
    /// <summary>What the checkout holds that its tip does not, as paths relative with `/`; what git ignores is not counted.</summary>
    static HashSet<string> Changed(Repository git) =>
        [.. git.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true }).Where(e => e.State is not (FileStatus.Ignored or FileStatus.Unaltered)).Select(e => e.FilePath.Replace('\\', '/'))];

    /// <summary>Puts each of `ours` that changed back as it was at the tip (a file the tip does not hold is deleted, with the folders it leaves empty), and
    /// returns every other changed path, which is left as it is: it is not Apply's.</summary>
    static IReadOnlyList<string> PutBack(string main, IReadOnlySet<string> ours)
    {
        using var git = new Repository(main);
        var changed = Changed(git);
        var back = changed.Where(ours.Contains).ToList();
        var tracked = back.Where(p => git.Head.Tip?[p] is not null).ToList();
        if (tracked.Count > 0) git.CheckoutPaths(git.Head.Tip!.Sha, tracked, new CheckoutOptions { CheckoutModifiers = CheckoutModifiers.Force });
        foreach (var path in back.Except(tracked))
        {
            File.Delete(Path.Combine(main, path));
            for (var folder = Path.GetDirectoryName(Path.Combine(main, path)); folder is not null && Path.GetFullPath(folder) != Path.GetFullPath(main)
                 && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any(); folder = Path.GetDirectoryName(folder))
                Directory.Delete(folder);
        }
        return [.. changed.Where(p => !ours.Contains(p)).Order(StringComparer.Ordinal)];
    }

    static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static IEnumerable<string> Items(JsonNode? node) => (node as JsonArray)?.Select(Str).OfType<string>() ?? [];

    /// <summary>The values the declaration holds, as text; a key it does not hold is absent.</summary>
    static Dictionary<string, string> Read(JsonObject? root)
    {
        var values = new Dictionary<string, string>();
        if (root?["delivery"] is JsonObject delivery)
        {
            if (Str(delivery["line"]) is { Length: > 0 } line) values["line"] = line;
            if (delivery["push"] is JsonValue push && push.TryGetValue<bool>(out var pushes)) values["push"] = pushes ? "yes" : "no";
            if (delivery["generated"] is JsonArray generated) values["generated"] = string.Join('\n', Items(generated));
        }
        var checks = (root?["checks"] as JsonArray)?.OfType<JsonObject>().ToList();
        if (checks is not null) values["checks"] = string.Join('\n', checks.Where(c => Str(c["run"]) is not null).Select(c => $"{Str(c["name"])}: {Str(c["run"])}"));
        if (checks?.Any(c => Str(c["role"]) == "reader") == true) values["reader"] = "yes";
        return values;
    }

    static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string Normal(string key, string value) => key switch
    {
        "checks" => string.Join('\n', Lines(value).Select(l => l.Split(':', 2) is [var name, var run] ? $"{name.Trim()}: {run.Trim()}" : l)),
        "generated" => string.Join('\n', Lines(value)),
        "push" or "doctrine" or "reader" => value.Trim().ToLowerInvariant(),
        _ => value.Trim(),
    };

    static bool WellFormed(string key, string value) => key switch
    {
        "line" => Branch.IsMatch(value),
        "push" or "doctrine" or "reader" => value is "yes" or "no",
        "checks" => Lines(value).All(l => l.Split(": ", 2) is [{ Length: > 0 }, { Length: > 0 }]),
        _ => true,
    };

    /// <summary>The declaration with the chosen and cleared values (`changed`) written into it, every other key kept; null where it would hold the same. A
    /// repository with none (`fresh`) is given one whatever, naming at least the line its work lands on and whether it is pushed. Each value is well formed.</summary>
    static string? Written(JsonObject original, JsonObject read, List<Choice> changed, List<Choice> choices, bool fresh)
    {
        var root = read.DeepClone().AsObject();
        JsonObject Delivery() => root["delivery"] as JsonObject ?? (JsonObject)(root["delivery"] = new JsonObject())!;
        foreach (var choice in changed)
        {
            var value = choice.Source == Source.Chosen ? choice.Value : null;
            switch (choice.Key)
            {
                case "line" when value is null: Delivery().Remove("line"); break;
                case "line": Delivery()["line"] = value; break;
                case "push" when value is null: Delivery().Remove("push"); break;
                case "push": Delivery()["push"] = value == "yes"; break;
                case "checks":
                    var kept = (read["checks"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
                    var commands = Lines(value ?? "").Select(l => l.Split(": ", 2)).Select(p =>
                        kept.FirstOrDefault(c => Str(c["name"]) == p[0] && Str(c["run"]) == p[1])?.DeepClone() ?? new JsonObject { ["name"] = p[0], ["run"] = p[1] });
                    SetChecks(root, [.. commands, .. kept.Where(c => Str(c["run"]) is null).Select(c => c.DeepClone())]);   // the readings stay
                    break;
                case "reader":
                    var now = (root["checks"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
                    SetChecks(root, [.. now.Where(c => Str(c["role"]) != "reader").Select(c => c.DeepClone()), .. value == "yes" ? new[] { now.FirstOrDefault(c => Str(c["role"]) == "reader")?.DeepClone() ?? new JsonObject { ["name"] = "reader", ["role"] = "reader" } } : []]);
                    break;
                case "generated" when string.IsNullOrEmpty(value): Delivery().Remove("generated"); break;
                case "generated": Delivery()["generated"] = new JsonArray([.. Lines(value).Select(g => (JsonNode)g)]); break;
            }
        }
        if (fresh && Delivery()["line"] is null) Delivery()["line"] = choices.First(c => c.Key == "line").Value;
        if (fresh && Delivery()["push"] is null) Delivery()["push"] = choices.First(c => c.Key == "push").Value == "yes";
        if (root["delivery"] is JsonObject { Count: 0 }) root.Remove("delivery");
        return !fresh && JsonNode.DeepEquals(original, root) ? null : root.ToJsonString(Indented) + "\n";
    }

    static void SetChecks(JsonObject root, IEnumerable<JsonNode> checks)
    {
        var list = new JsonArray([.. checks]);
        if (list.Count == 0) root.Remove("checks");
        else root["checks"] = list;
    }

    /// <summary>A declaration in the old form as the new one: `gates` and `delivery.readers` become one `checks` list (the readers a check of the role `reader`, keeping its minutes), at the
    /// place `gates` held; every other key stays. One that holds both forms is not read. Where nothing is old, the same object.</summary>
    /// <summary>A gate as a check: the old `heavy` mark is dropped, for nothing reads it now (the scheduler admits every command check from what the machine reads).</summary>
    static System.Text.Json.Nodes.JsonNode? Unheavy(System.Text.Json.Nodes.JsonNode? gate)
    {
        (gate as System.Text.Json.Nodes.JsonObject)?.Remove("heavy");
        return gate;
    }

    static JsonObject Renamed(JsonObject root)
    {
        var readers = (root["delivery"] as JsonObject)?["readers"] as JsonObject;
        var asked = (root["delivery"] as JsonObject)?["readers"];
        if (!root.ContainsKey("gates") && asked is null) return root;
        if (root["gates"] is { } gl && gl is not JsonArray) throw new JsonException("gates is not a list: make it the list of checks, or remove it, by hand");
        if (asked is not null and not JsonObject) throw new JsonException("delivery.readers is not an object: remove it by hand, and add a check { \"name\": \"reader\", \"role\": \"reader\" } if the changes are to be read");
        if (root.ContainsKey("checks")) throw new JsonException("it holds both the old keys (gates, delivery.readers) and checks");
        var next = root.DeepClone().AsObject();
        var list = new JsonArray([.. (next["gates"] as JsonArray ?? []).Select(g => Unheavy(g?.DeepClone()))]);
        if (readers is not null)
        {
            var reading = new JsonObject { ["name"] = "reader", ["role"] = "reader" };
            if (readers["minutes"] is { } minutes) reading["minutes"] = minutes.DeepClone();
            list.Add(reading);
        }
        var at = next.IndexOf("gates");
        next.Remove("gates");
        if (next["delivery"] is JsonObject delivery)
        {
            delivery.Remove("readers");
            if (delivery.Count == 0) next.Remove("delivery");
        }
        if (list.Count > 0) next.Insert(at < 0 ? next.Count : at, "checks", list);
        return next;
    }
}
