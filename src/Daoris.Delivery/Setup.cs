using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using LibGit2Sharp;

namespace Daoris.Delivery;

/// <summary>Where a set-up value comes from: the repository (its `daoris.json`, or its `daoris.lock` for the doctrine), the machine's casting,
/// Daoris's default, or the owner's choice that Apply writes.</summary>
public enum Source { Declared, Cast, Default, Chosen }

/// <summary>One value of a repository's set-up, as text (a list is one item a line, the readers one line joined by commas), and where it comes from.</summary>
public sealed record Choice(string Key, string Value, Source Source);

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

/// <summary>The plan of one repository's set-up: the values, the files it writes, what stops it, and the tip it was read at.</summary>
public sealed record SetupPlan(string Line, bool Push, bool Adopt, IReadOnlyList<Choice> Choices, IReadOnlyList<PlannedFile> Files, IReadOnlyList<Words> Stops, string? Head);

/// <summary>A repository's set-up (`docs/rebuild/16-setup.md`): the choices of how its work lands read from its `daoris.json` over the owner's draft, the
/// plan of what changes (computed, nothing written), and Apply's repository steps: the declaration, the doctrine, one commit on the line, the push where chosen.</summary>
public sealed class Setup(IDoctrine doctrine, Func<RepoId, string, CancellationToken, Task> push)
{
    public static readonly IReadOnlyList<string> Keys = ["line", "push", "gates", "readers", "generated", "doctrine"];
    public static readonly IReadOnlyList<string> Steps = ["check", "declaration", "doctrine", "commit", "push"];
    public const string Message = "chore(daoris): set this repository up: how its work lands, and the doctrine its agents read";

    static readonly Dictionary<string, string> Defaults = new() { ["line"] = "main", ["push"] = "no", ["gates"] = "", ["readers"] = "", ["generated"] = "", ["doctrine"] = "no" };
    static readonly Regex Branch = new(@"^[A-Za-z0-9._/][A-Za-z0-9._/-]*$"), Family = new("^[a-z0-9-]+$");
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static Words Say(string key, params (string Name, string Value)[] args) => DeliveryWords.Say(key, args);

    static string Listed(IEnumerable<string> paths)
    {
        var all = paths.Order(StringComparer.Ordinal).ToList();
        return string.Join(", ", all.Take(5)) + (all.Count > 5 ? ", …" : "");
    }

    public async Task<SetupPlan> PlanAsync(RepoId repo, string main, IReadOnlyDictionary<string, string?> draft, CancellationToken ct)
    {
        var stops = new List<Words>();
        var before = File.Exists(Path.Combine(main, Declaration.File)) ? File.ReadAllText(Path.Combine(main, Declaration.File)) : null;
        JsonObject? read = null;
        try
        {
            read = before is null ? [] : JsonNode.Parse(before) as JsonObject ?? throw new JsonException("it is not one object");
            Declaration.Parse(before);
        }
        catch (JsonException e) { stops.Add(Say(DeliveryWords.SetupUnparsed, ("why", e.Message))); read = null; }
        var declared = Read(read);
        if (File.Exists(Path.Combine(main, "daoris.lock"))) declared["doctrine"] = "yes";

        var choices = Keys.Select(key =>
        {
            var has = declared.GetValueOrDefault(key);
            if (!draft.TryGetValue(key, out var wanted)) return has is null ? new Choice(key, Defaults[key], Source.Default) : new Choice(key, has, Source.Declared);
            if (wanted is null) return new Choice(key, Defaults[key], Source.Default);
            var normal = Normal(key, wanted);
            return normal == (has ?? Defaults[key]) ? new Choice(key, normal, has is null ? Source.Default : Source.Declared) : new Choice(key, normal, Source.Chosen);
        }).ToList();
        string Of(string key) => choices.First(c => c.Key == key).Value;
        // A value that is not well formed is a stop in words; nothing is computed from it (the line is checked whatever its source, before git reads it).
        var bad = choices.Where(c => (c.Source == Source.Chosen || c.Key == "line") && !WellFormed(c.Key, c.Value)).ToList();
        foreach (var b in bad) stops.Add(Say(DeliveryWords.SetupValue, ("key", b.Key), ("value", b.Value)));

        var files = new List<PlannedFile>();
        if (read is not null && bad.Count == 0 && Written(read, declared, choices, draft) is { } after) files.Add(new(Declaration.File, before, after));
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
                else files.AddRange(said.Files.Where(f => f.Path != Declaration.File).Select(f => new PlannedFile(f.Path, null, null, f.Sha)));
            }
            if (files.Count > 0) stops.AddRange(Blocks(git, main, Of("line"), files));
            return new SetupPlan(Of("line"), Of("push") == "yes", Of("doctrine") == "yes", choices, files, stops, head);
        }
    }

    /// <summary>What stops a change of the repository's files: a folder that is no checkout, a line that does not exist or is not checked out, uncommitted work, no
    /// identity to commit as, and a planned path the repository ignores (named with the rule that ignores it: its shallowest ignored part).</summary>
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
        if (Identity(git) is null) yield return Say(DeliveryWords.SetupIdentity);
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

    /// <summary>Who commits: the repository's own configured identity, as git would commit there; null where it names none.</summary>
    static Signature? Identity(Repository git) =>
        git.Config.Get<string>("user.name")?.Value is { Length: > 0 } name && git.Config.Get<string>("user.email")?.Value is { Length: > 0 } email
            ? new Signature(name, email, DateTimeOffset.Now) : null;

    /// <summary>Apply's repository steps, in order. The plan is read again first, and one that differs from the plan shown refuses; each step after a refusal
    /// is skipped. A refusal or a fault after the check puts back what Apply wrote (the files the plan and the doctrine name) as they were at the tip, and
    /// leaves any other file as it is, named.</summary>
    public async Task<IReadOnlyList<SetupStep>> ApplyAsync(RepoId repo, string main, IReadOnlyDictionary<string, string?> draft, SetupPlan shown, CancellationToken ct)
    {
        var plan = await PlanAsync(repo, main, draft, ct);
        var steps = new List<SetupStep>();
        List<SetupStep> Stop(string name, Words why, IReadOnlyList<string>? left = null) =>
            [.. steps, new SetupStep(name, StepOutcome.Refused, why, left), .. Steps.SkipWhile(s => s != name).Skip(1).Select(s => new SetupStep(s, StepOutcome.Skipped))];
        if (plan.Stops.Count > 0) return Stop("check", plan.Stops[0]);
        if (plan.Head != shown.Head || !plan.Files.SequenceEqual(shown.Files)) return Stop("check", Say(DeliveryWords.SetupMoved));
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
            if (plan.Files.Count == 0) return [.. steps, new SetupStep("commit", StepOutcome.Skipped), new SetupStep("push", StepOutcome.Skipped)];
            using (var git = new Repository(main))
            {
                var changed = Changed(git);
                var planned = plan.Files.Select(f => f.Path).ToHashSet();
                if (!changed.SetEquals(planned))
                    return Stop("commit", Say(DeliveryWords.SetupUnplanned, ("files", Listed(changed.Except(planned).Concat(planned.Except(changed))))), PutBack(main, ours));
                Commands.Stage(git, planned);
                var by = Identity(git) ?? throw new InvalidOperationException("this repository names no git identity to commit as");
                git.Commit(Message, by, by);
                steps.Add(new("commit", StepOutcome.Done));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or LibGit2SharpException or InvalidOperationException)
        {
            return Stop(step, Say(DeliveryWords.SetupFault, ("why", e.Message)), PutBack(main, ours));
        }
        if (!plan.Push) return [.. steps, new SetupStep("push", StepOutcome.Skipped)];
        try
        {
            await push(repo, plan.Line, ct);
            return [.. steps, new SetupStep("push", StepOutcome.Done)];
        }
        catch (Exception e) when (e is not OperationCanceledException) { return [.. steps, new SetupStep("push", StepOutcome.Refused, Say(DeliveryWords.SetupRefusedPush, ("why", e.Message)))]; }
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
            if (delivery["readers"]?["families"] is JsonArray families) values["readers"] = string.Join(", ", Items(families));
            if (delivery["generated"] is JsonArray generated) values["generated"] = string.Join('\n', Items(generated));
        }
        if (root?["gates"] is JsonArray gates) values["gates"] = string.Join('\n', gates.OfType<JsonObject>().Select(g => $"{Str(g["name"])}: {Str(g["run"])}"));
        return values;
    }

    static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string Normal(string key, string value) => key switch
    {
        "gates" => string.Join('\n', Lines(value).Select(l => l.Split(':', 2) is [var name, var run] ? $"{name.Trim()}: {run.Trim()}" : l)),
        "readers" => string.Join(", ", value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
        "generated" => string.Join('\n', Lines(value)),
        "push" or "doctrine" => value.Trim().ToLowerInvariant(),
        _ => value.Trim(),
    };

    static bool WellFormed(string key, string value) => key switch
    {
        "line" => Branch.IsMatch(value),
        "push" or "doctrine" => value is "yes" or "no",
        "gates" => Lines(value).All(l => l.Split(": ", 2) is [{ Length: > 0 }, { Length: > 0 }]),
        "readers" => value.Length == 0 || value.Split(", ").All(Family.IsMatch),
        _ => true,
    };

    /// <summary>The declaration with the chosen and cleared values written into it, every other key kept; null where it would hold the same. Each value is
    /// well formed.</summary>
    static string? Written(JsonObject read, Dictionary<string, string> declared, List<Choice> choices, IReadOnlyDictionary<string, string?> draft)
    {
        var root = read.DeepClone().AsObject();
        JsonObject Delivery() => root["delivery"] as JsonObject ?? (JsonObject)(root["delivery"] = new JsonObject())!;
        foreach (var choice in choices.Where(c => c.Key != "doctrine" && (c.Source == Source.Chosen || draft.TryGetValue(c.Key, out var d) && d is null && declared.ContainsKey(c.Key))))
        {
            var value = choice.Source == Source.Chosen ? choice.Value : null;
            switch (choice.Key)
            {
                case "line" when value is null: Delivery().Remove("line"); break;
                case "line": Delivery()["line"] = value; break;
                case "push" when value is null: Delivery().Remove("push"); break;
                case "push": Delivery()["push"] = value == "yes"; break;
                case "gates" when string.IsNullOrEmpty(value): root.Remove("gates"); break;
                case "gates":
                    var kept = (read["gates"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
                    root["gates"] = new JsonArray([.. Lines(value).Select(l => l.Split(": ", 2)).Select(p =>
                        kept.FirstOrDefault(g => Str(g["name"]) == p[0] && Str(g["run"]) == p[1])?.DeepClone() ?? new JsonObject { ["name"] = p[0], ["run"] = p[1] })]);
                    break;
                case "readers" when string.IsNullOrEmpty(value): Delivery().Remove("readers"); break;
                case "readers":
                    if (Delivery()["readers"] is not JsonObject readers) Delivery()["readers"] = readers = [];
                    readers["families"] = new JsonArray([.. value.Split(", ").Select(f => (JsonNode)f)]);
                    break;
                case "generated" when string.IsNullOrEmpty(value): Delivery().Remove("generated"); break;
                case "generated": Delivery()["generated"] = new JsonArray([.. Lines(value).Select(g => (JsonNode)g)]); break;
            }
        }
        if (root["delivery"] is JsonObject { Count: 0 }) root.Remove("delivery");
        return JsonNode.DeepEquals(read, root) ? null : root.ToJsonString(Indented) + "\n";
    }
}
