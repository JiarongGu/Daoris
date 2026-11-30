using System.Text.Json;

namespace Daoris.Work;

sealed record CastRow(string Role, string? Place, string Agent, string? Account);
sealed record CastFile(IReadOnlyList<CastRow>? Roles);

/// <summary>The cast: a small table in the home (`casting.json`: role, place, agent kind, account rule), read on each call. A role no
/// row fills is vacant. An unreadable table fills nothing, so every question reaches the final exit and says why.</summary>
sealed class Casting(string home)
{
    /// <summary>The holder of a role at a place: the narrowest row that covers the place, or the places above it.</summary>
    public Holder? Find(string role, string place) =>
        Load().Rows.Where(r => r.Role == role && Covers(r.Place, place)).OrderByDescending(r => Depth(r.Place ?? "machine")).Select(Hold).FirstOrDefault();

    /// <summary>The holder of the question's role, else the supervisor of its repository, its workspace, then the machine; what was
    /// tried, and why each could not, goes with a miss.</summary>
    public (Holder? Holder, IReadOnlyList<string> Tried) Walk(string role, string place)
    {
        var (rows, readable) = Load();
        var tried = new List<string>();
        var why = readable ? "nobody is cast" : "the casting table cannot be read";
        if (Find(role, place) is { } direct) return (direct, tried);
        tried.Add($"{role} at {place}: {why}");
        if (role == "supervisor") return (null, tried);
        for (var level = place; ; level = level[..level.LastIndexOf('/')])
        {
            if (rows.FirstOrDefault(r => r.Role == "supervisor" && (r.Place ?? "machine") == level) is { } row) return (Hold(row), tried);
            tried.Add($"supervisor at {level}: {why}");
            if (!level.Contains('/')) return (null, tried);
        }
    }

    (IReadOnlyList<CastRow> Rows, bool Readable) Load()
    {
        var path = Path.Combine(home, "casting.json");
        if (!File.Exists(path)) return ([], true);
        try
        {
            var file = JsonSerializer.Deserialize<CastFile>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return ((file?.Roles ?? []).Where(r => r is { Role.Length: > 0, Agent.Length: > 0 }).ToList(), true);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return ([], false); }
    }

    static Holder Hold(CastRow row) => new(row.Role, row.Place ?? "machine", row.Agent, row.Account ?? "any");

    static bool Covers(string? row, string place) => (row ?? "machine") is var r && (place == r || place.StartsWith(r + "/", StringComparison.Ordinal));

    static int Depth(string place) => place.Split('/').Length;
}
