using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>Variables as the system names them. Hal answers one for every start (`proc.environment@1`), read at that moment: what the person's own programs
/// are started with there, by name (the platform or the site says which), and the system's rule for telling two variables apart, which on
/// Windows ignores case (`Path` sets `PATH`) and on a case-sensitive system does not (`Path` beside `PATH`), never assumed to be the file names'. Every start
/// Daoris makes lays its own layers over Hal's here, so no caller picks a comparer. An agent, an account's program, a plugin, a check and the terminal
/// take it whole, as in direct use (NuGet, and so `dotnet restore`, fails without the person's folders). Daoris's own Git takes
/// <see cref="Bare"/>.</summary>
public sealed record ProgramEnvironment(IReadOnlyDictionary<string, string> Variables,
    [property: JsonConverter(typeof(JsonStringEnumConverter<StringComparison>))] StringComparison Names)
{
    /// <summary>Where these are a site's: how it names Daoris's folders. None for the system Daoris runs on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SitePaths? Site { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? LoopbackGet { get; init; }
    /// <summary>Which of these the system itself needs in every program. None said at a site.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? Needed { get; init; }

    /// <summary>A folder of Daoris's as a program started with these opens it.</summary>
    public string Folder(string path) => Site is null ? path
        : Site.ToSite(path) ?? throw new HalFault(Fault.NoWorkingFolder, $"{Site.Called} does not reach '{path}'");

    [JsonIgnore] public StringComparer Comparer => StringComparer.FromComparison(Names);

    /// <summary>What the system needs and the search path, so that no global configuration of the person's reaches the program. A site's, whose owner's folder
    /// is among what every program there needs, stay as they are.</summary>
    [JsonIgnore] public ProgramEnvironment Bare => Needed is null ? this
        : this with { Variables = new Dictionary<string, string>(Variables.Where(v => Comparer.Equals(v.Key, "PATH") || Needed.Contains(v.Key, Comparer))) };

    /// <summary>The person's own folder, where their programs keep what is theirs. None where the system names none.</summary>
    [JsonIgnore] public string? Profile => Site?.Home ?? (Binding(Variables, "USERPROFILE", Comparer) ?? Binding(Variables, "HOME", Comparer))?.Value;

    /// <summary>The winning spelling and value under the system's comparison, even for a layer read from a record.</summary>
    public static KeyValuePair<string, string>? Binding(IEnumerable<KeyValuePair<string, string>> entries, string name, StringComparer names) =>
        entries.LastOrDefault(p => names.Equals(p.Key, name)) is { Key: not null } match ? match : null;

    /// <summary>These variables less each whose name begins with the prefix, as the system reads names.</summary>
    public ProgramEnvironment Except(string prefix) =>
        this with { Variables = new Dictionary<string, string>(Variables.Where(v => !v.Key.StartsWith(prefix, Names))) };

    /// <summary>A start's environment: these variables, then each layer over them in turn, a later value replacing that of any name the system
    /// takes for the same variable. At a site a value may begin with `~/`.</summary>
    public Dictionary<string, string> Start(params IEnumerable<KeyValuePair<string, string>>?[] layers)
    {
        var environment = new Dictionary<string, string>(Comparer);
        foreach (var layer in layers.Prepend(Variables))
            foreach (var (name, value) in layer ?? []) environment[name] = Site?.Expand(value) ?? value;
        return environment;
    }
}
