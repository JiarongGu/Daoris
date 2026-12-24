using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver;

/// <summary>Reads the setup a person and a project already have for a maker's program (note 117), through the run's own machine, for the driver to hand
/// over in its program's own way. It keeps what became of each thing. A file that cannot be read is told there and never ends an opening.</summary>
public sealed partial class SetupReader(IMachine machine, ProgramEnvironment system, RunStart start, CancellationToken ct)
{
    static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    // Without the person's folder nothing of theirs can be looked for. That is told of each part that was to come, and never left out in silence.
    readonly List<Brought> found = system.Profile is { Length: > 0 } ? []
        : [.. start.Setup.Personal.Order().Select(part => new Brought(part, SetupFrom.Personal, "~", null, BroughtState.Unreadable, "This system names no folder of the person's own."))];

    public RunStart Start => start;
    public IReadOnlyList<Brought> Found => found;

    /// <summary>The person's home as their own programs find it, empty where the system names none.</summary>
    public string Home { get; } = Slashed(system.Profile ?? "");
    public string Project { get; } = Slashed(start.Folder);
    public string Root(SetupFrom from) => from == SetupFrom.Personal ? Home : Project;

    /// <summary>Whose setup there is to look at: none where the role brings nothing at all.</summary>
    public IEnumerable<SetupFrom> Places => start.Setup.Personal.IsEmpty && start.Setup.Project.IsEmpty ? []
        : Enum.GetValues<SetupFrom>().Where(from => Root(from).Length > 0 && (!start.ReadOnly || Enum.GetValues<SetupPart>().Any(p => start.Setup.Has(from, p))));

    public BroughtState? Look(SetupPart part, SetupFrom from) => start.Look(part, from);
    public bool Wants(SetupPart part, SetupFrom from) => Look(part, from) == BroughtState.Here;

    public void Add(SetupPart part, SetupFrom from, string name, string? path = null, BroughtState state = BroughtState.Here, string? detail = null) =>
        found.Add(new(part, from, name, path, state, detail));

    async Task<T?> Read<T>(SetupPart part, SetupFrom from, string path, Func<Task<T?>> read)
    {
        try { return await read().ConfigureAwait(false); }
        catch (Exception e) when (e is HalFault or IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            Add(part, from, path[(path.LastIndexOf('/') + 1)..], path, BroughtState.Unreadable, e.Message);
            return default;
        }
    }

    public Task<string?> TextAsync(SetupPart part, SetupFrom from, string path) => Read(part, from, path, async () =>
        await machine.ReadFileAsync(path, ct).ConfigureAwait(false) is { } bytes
            ? new UTF8Encoding(false, true).GetString(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? bytes.AsSpan(3) : bytes) : null);

    /// <summary>A file holding one JSON object, comments and last commas passed over as the makers' programs pass over them.</summary>
    public async Task<JsonObject?> ObjectAsync(SetupPart part, SetupFrom from, string path) =>
        await TextAsync(part, from, path).ConfigureAwait(false) is not { } text ? null
            : await Read(part, from, path, () => Object(JsonNode.Parse(text, null, Lenient), "It holds no JSON object.")).ConfigureAwait(false);

    static Task<JsonObject?> Object(JsonNode? value, string otherwise) => Task.FromResult<JsonObject?>(value as JsonObject ?? throw new FormatException(otherwise));

    /// <summary>The tool servers a file names under `mcpServers`, as every maker's program but Codex writes them.</summary>
    public async Task<JsonObject?> ServersAsync(SetupFrom from, string path) =>
        await ObjectAsync(SetupPart.Mcp, from, path).ConfigureAwait(false) is not { } file || file["mcpServers"] is not { } servers ? null
            : await Read(SetupPart.Mcp, from, path, () => Object(servers, "Its mcpServers is no object.")).ConfigureAwait(false);

    /// <summary>What a folder directly holds, each name with whether it is a folder. An absent folder holds nothing.</summary>
    public async Task<SortedDictionary<string, bool>> ListAsync(SetupPart part, SetupFrom from, string folder)
    {
        var names = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (name, holds) in await Read(part, from, folder, async () =>
            await machine.ListAsync(folder, ct).ConfigureAwait(false)).ConfigureAwait(false) ?? []) names[name] = holds;
        return names;
    }

    /// <summary>The skills, commands and agents under a maker's folder, told as they are found. A skill is a folder and the others are Markdown files.</summary>
    public async Task<bool> SkillsAsync(SetupFrom from, string folder, IReadOnlyDictionary<string, bool> inside, BroughtState state)
    {
        var any = false;
        foreach (var kind in new[] { "skills", "commands", "agents" })
            if (inside.GetValueOrDefault(kind))
                foreach (var (name, holds) in await ListAsync(SetupPart.Skills, from, $"{folder}/{kind}").ConfigureAwait(false))
                    if (kind == "skills" ? holds && !name.StartsWith('.') : name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                    {
                        any = true;
                        Add(SetupPart.Skills, from, holds ? name : name[..^3], $"{folder}/{kind}/{name}", state);
                    }
        return any;
    }

    /// <summary>A server's text with each `${NAME}` and `${NAME:-otherwise}` filled from the launch's variables, for a program that is handed the server
    /// itself. A name nobody set stays as written.</summary>
    public static JsonNode? Filled(JsonNode? value, IReadOnlyDictionary<string, string> variables) => value switch
    {
        JsonObject fields => new JsonObject(fields.Select(f => KeyValuePair.Create(f.Key, Filled(f.Value, variables)))),
        JsonArray items => new JsonArray([.. items.Select(item => Filled(item, variables))]),
        JsonValue text when text.TryGetValue<string>(out var words) => Variable.Replace(words, m =>
            variables.TryGetValue(m.Groups[1].Value, out var set) ? set : m.Groups[2].Success ? m.Groups[2].Value : m.Value),
        _ => value?.DeepClone(),
    };

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)(?::-([^}]*))?\}")] private static partial Regex Variable { get; }

    public static string Slashed(string path) => path.Replace('\\', '/').TrimEnd('/');
}

public static class SetupRules
{
    /// <summary>What a thing found in a place is told as: chosen, or there to be chosen. None where it is not looked for, since a reader is told only of its
    /// own. The tools of a server are among the program's other tools, which a role can refuse.</summary>
    public static BroughtState? Look(this RunStart start, SetupPart part, SetupFrom from) => start.Setup.Has(from, part)
        ? part == SetupPart.Mcp && start.Own[ActClass.Other] == Cell.Refused ? BroughtState.Role : BroughtState.Here
        : start.ReadOnly ? null : BroughtState.Unchosen;
}
