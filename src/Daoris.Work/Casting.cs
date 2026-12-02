using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Work;

sealed record CastRow(string? Role, string? Place, string? Agent, string? Account, string? Model = null, string? Effort = null, string? Mode = null);
sealed record CastFile(IReadOnlyList<CastRow>? Roles, double? VacancyHours = null, double? TurnMinutes = null);

/// <summary>What one reading of the cast says. A table with any row missing a field or carrying an unknown one or value is unreadable as a
/// whole: it fills nothing, every role is vacant, and the walk says why. VacancyHours is how long a vacant role waits for a holder
/// before its question is the final exit (a day unless the file says); TurnMinutes is how long one holder has before the question moves up its
/// line (30 minutes unless the file says; never past the question's deadline).</summary>
sealed record CastTable(IReadOnlyList<Holder> Rows, bool Readable, double VacancyHours = Casting.DefaultVacancyHours, double TurnMinutes = Casting.DefaultTurnMinutes)
{
    /// <summary>The holder of a role at a place: the narrowest row that covers the place.</summary>
    public Holder? Find(string role, string place) => Covering(role, place).FirstOrDefault();

    /// <summary>Every holder of a role at a place, one an agent kind: of each kind's rows that cover the place, the narrowest (a panel's holders).</summary>
    public IReadOnlyList<Holder> All(string role, string place) => [.. Covering(role, place).GroupBy(r => r.Agent).Select(g => g.First())];

    /// <summary>The rows of a role that cover the place, the narrowest first, the table's order kept among equals.</summary>
    IEnumerable<Holder> Covering(string role, string place) =>
        Rows.Where(r => r.Role == role && (place == r.Place || place.StartsWith(r.Place + "/", StringComparison.Ordinal))).OrderByDescending(r => r.Place.Split('/').Length);

    /// <summary>Who answers after the holder failed: the supervisor at the question's place and each level above it, or, when the failed holder
    /// was a supervisor, the levels above its own; null at the end of the line. What was tried goes with the miss.</summary>
    public (Holder? Holder, IReadOnlyList<Tried> Tried) Above(Holder failed, string place, Func<Holder, bool> barred)
    {
        var tried = new List<Tried>();
        var level = failed.Role == "supervisor" ? failed.Place : place;
        if (failed.Role == "supervisor" && !level.Contains('/')) return (null, tried);
        if (failed.Role == "supervisor") level = level[..level.LastIndexOf('/')];
        for (; ; level = level[..level.LastIndexOf('/')])
        {
            if (Rows.FirstOrDefault(r => r.Role == "supervisor" && r.Place == level && !barred(r)) is { } row) return (row, tried);
            tried.Add(new Tried("supervisor", level, "unset"));
            if (!level.Contains('/')) return (null, tried);
        }
    }

    /// <summary>The holder of the question's role, else the supervisor of its repository, its workspace, then the machine; what was
    /// tried, and why each could not, goes with a miss. A normalized place always ends at the machine. A question put to one agent's row
    /// (<paramref name="agent"/>) stands there or nowhere. A holder <paramref name="failed"/> names is passed over, as one that already could not answer.</summary>
    public (Holder? Holder, IReadOnlyList<Tried> Tried) Walk(string role, string place, string? agent = null, Func<Holder, bool>? failed = null)
    {
        failed ??= _ => false;
        var tried = new List<Tried>();
        var why = Readable ? "unset" : "unreadable";
        if (agent is not null) return All(role, place).FirstOrDefault(h => h.Agent == agent && !failed(h)) is { } own ? (own, tried) : (null, [new Tried(role, place, why)]);
        if (Covering(role, place).FirstOrDefault(h => !failed(h)) is { } direct) return (direct, tried);
        tried.Add(new Tried(role, place, why));
        if (role == "supervisor") return (null, tried);
        for (var level = place; ; level = level[..level.LastIndexOf('/')])
        {
            if (Rows.FirstOrDefault(r => r.Role == "supervisor" && r.Place == level && !failed(r)) is { } row) return (row, tried);
            tried.Add(new Tried("supervisor", level, why));
            if (!level.Contains('/')) return (null, tried);
        }
    }
}

/// <summary>The cast: a small table in the home (`casting.json`: role, place, agent kind, account rule, and a model, an effort and a harness `mode` when asked:
/// `own`, the default, sets none; `full` its full access; `ask` its ask mode, whose asks go to the judge), read afresh by each caller. The owner edits it by
/// hand, so a change is seen by a watch on that one file, never read on a beat.</summary>
sealed class Casting(string home)
{
    /// <summary>What a home with no `casting.json` casts: the machine's Claude (through ACP) answers `permissions`, so a fresh home is usable and nothing waits on the owner unless the policy makes it theirs;
    /// the machine's Codex, on the model the owner named for it, is the other family's `reader`. A model is a record in `casting.json` the owner changes; this is only the fresh-home default.</summary>
    static readonly Holder[] Fresh =
    [
        new("permissions", "machine", "claude-code", "any"),
        new("reader", "machine", "codex-acp", "any", Model: "gpt-6.2-sol"),
    ];

    public const double DefaultVacancyHours = 24, DefaultTurnMinutes = 30;

    /// <summary>The numbers the casting file may hold, each with its default and the range it takes (a wait of hours up to a month, a turn of minutes up to a day): the one
    /// rule, for the reading below and for the Settings rows alike. A value outside the range, or not a number, reads as the default.</summary>
    public static readonly IReadOnlyList<(string Name, double Default, double Min, double Max)> Numbers =
        [("vacancyHours", DefaultVacancyHours, 0, 720), ("turnMinutes", DefaultTurnMinutes, 1, 1440)];

    public static bool Valid(string name, double value) => Numbers.First(n => n.Name == name) is var n && double.IsFinite(value) && value >= n.Min && value <= n.Max;

    static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    /// <summary>A place as machine/workspace/repository: blanks and doubled slashes dropped, the machine first.</summary>
    public static string Normalize(string? place)
    {
        var parts = (place ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (parts.Count == 0 || parts[0] != "machine") parts.Insert(0, "machine");
        return string.Join('/', parts);
    }

    public CastTable Read()
    {
        var path = Path.Combine(home, "casting.json");
        if (!File.Exists(path)) return new(Fresh, true);
        try
        {
            var file = JsonSerializer.Deserialize<CastFile>(FileStore.Text(path), Strict);
            var rows = file?.Roles ?? [];
            var hours = file?.VacancyHours is { } h && Valid("vacancyHours", h) ? h : DefaultVacancyHours;
            var turn = file?.TurnMinutes is { } m && Valid("turnMinutes", m) ? m : DefaultTurnMinutes;
            if (rows.Any(r => r is not { Role.Length: > 0, Place.Length: > 0, Agent.Length: > 0, Account.Length: > 0 } || r.Role.Trim().Length == 0 || r.Mode is not (null or "own" or "full" or "ask")))
                return new([], false, hours, turn);
            return new([.. rows.Select(r => new Holder(r.Role!, Normalize(r.Place), r.Agent!, r.Account!, r.Model, r.Effort, r.Mode ?? "own"))], true, hours, turn);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new([], false, Within("vacancyHours"), Within("turnMinutes")); }
    }

    /// <summary>A role at a place as a set-up reads it: the place's own row and the narrowest wider one that covers it.</summary>
    public CastSeat Seat(string role, string place)
    {
        var at = Normalize(place);
        var table = Read();
        static Seated Of(Holder h) => new(h.Place, new Casted(h.Agent, h.Account, h.Model, h.Effort, h.Mode));
        var own = table.Rows.FirstOrDefault(r => r.Role == role && r.Place == at);
        var wider = table.Rows.Where(r => r.Role == role && at.StartsWith(r.Place + "/", StringComparison.Ordinal)).OrderByDescending(r => r.Place.Split('/').Length).FirstOrDefault();
        return new(own is null ? null : Of(own), wider is null ? null : Of(wider), !File.Exists(Path.Combine(home, "casting.json")), table.Readable);
    }

    /// <summary>Writes each role's own row at a place (a null holder removes it) in one write; every other row and key stays as it was. The panel is a row an agent:
    /// its holder replaces only its own agent's row there (a null removes them all). A home with no file first takes the fresh home's rows, so what it cast stays
    /// cast. A table that cannot be read is left alone (false): it is mended first.</summary>
    public bool Write(string place, IReadOnlyList<(string Role, Casted? Holder)> rows)
    {
        var at = Normalize(place);
        return Edit(file =>
        {
            if (file["roles"] is not JsonArray roles) file["roles"] = roles = [];
            foreach (var (role, holder) in rows)
            {
                foreach (var old in roles.Where(r => r?["role"]?.GetValue<string>() == role && Normalize(r?["place"]?.GetValue<string>()) == at
                    && (role != Panel.Role || holder is null || r?["agent"]?.GetValue<string>() == holder.Agent)).ToList()) roles.Remove(old);
                if (holder is not null) roles.Add(Node(new Holder(role, at, holder.Agent, holder.Account, holder.Model, holder.Effort, holder.Mode)));
            }
        });
    }

    /// <summary>The number the file holds under a name when it is within its range, else the default.</summary>
    double Within(string name) => Setting(name) is { } v && Valid(name, v) ? v : Numbers.First(n => n.Name == name).Default;

    /// <summary>The number the file itself holds under a top-level name (`vacancyHours`, `turnMinutes`), or null where it holds none or cannot be read.</summary>
    public double? Setting(string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(FileStore.Text(Path.Combine(home, "casting.json")));
            return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    /// <summary>Sets the number under a top-level name, or removes it (null) so the default stands; every other key stays. False where the table cannot be read.</summary>
    public bool WriteSetting(string name, double? value) => Edit(file => { if (value is { } v) file[name] = v; else file.Remove(name); });

    bool Edit(Action<JsonObject> change)
    {
        var path = Path.Combine(home, "casting.json");
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        Directory.CreateDirectory(home);
        try
        {
            using (new FileStore(home).Lock("casting", TimeSpan.FromSeconds(2)))   // one edit at a time, so none loses another's change
            {
                if (File.Exists(path) && !Read().Readable) return false;
                var file = File.Exists(path) ? JsonNode.Parse(FileStore.Text(path)) as JsonObject : new JsonObject { ["roles"] = new JsonArray([.. Fresh.Select(Node)]) };   // a second read, under the lock
                if (file is null) return false;
                change(file);
                File.WriteAllText(temp, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
                File.Move(temp, path, true);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or TimeoutException) { File.Delete(temp); return false; }   // the lock not given, the file gone or broken since it was looked at, the write refused
    }

    static JsonObject Node(Holder h)
    {
        var row = new JsonObject { ["role"] = h.Role, ["place"] = h.Place, ["agent"] = h.Agent, ["account"] = h.Account };
        if (h.Model is not null) row["model"] = h.Model;
        if (h.Effort is not null) row["effort"] = h.Effort;
        if (h.Mode != "own") row["mode"] = h.Mode;
        return row;
    }

    /// <summary>Tells <paramref name="changed"/> each time the file is written, replaced or removed, and when the watch errs (it may have missed one),
    /// until disposed.</summary>
    public IDisposable Watch(Action changed)
    {
        var watcher = new FileSystemWatcher(home, "casting.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        watcher.Changed += (_, _) => changed();
        watcher.Created += (_, _) => changed();
        watcher.Deleted += (_, _) => changed();
        watcher.Renamed += (_, _) => changed();
        watcher.Error += (_, _) => changed();
        watcher.EnableRaisingEvents = true;
        return watcher;
    }
}
