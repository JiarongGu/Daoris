using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Daoris.Extension;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Acp;

/// <summary>Reads a folder whose `acp.json` describes an ACP program of this computer, and makes the program a driver beside the others (note 120).</summary>
public sealed class AcpPrograms : IDescription
{
    public string File => "acp.json";

    public Described Read(string text)
    {
        var program = AcpProgram.Read(text);
        return new(program.Name, program.Version, [new Beside(program)]);
    }

    // A description is easily copied, and one named like a maker's own driver would receive the accounts and roles meant for that.
    sealed class Beside(AcpProgram program) : IExtension<IReadOnlyList<IDriver>>
    {
        public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) =>
            current.Any(d => string.Equals(d.Describe().Provider, program.Name, StringComparison.OrdinalIgnoreCase))
                ? throw new InvalidOperationException($"{program.Name} already has a driver. Give the program another name in its description.")
                : current.With(new AcpDriver(program, start.Clock));
    }
}

/// <summary>One ACP program as its description tells it. Only the name and the command are needed. The rest says what the protocol does not.</summary>
/// <param name="Name">The provider it is chosen by in roles and accounts.</param>
/// <param name="Command">The program and its arguments, as they start its ACP agent on the standard streams.</param>
public sealed partial record AcpProgram(string Name, ImmutableArray<string> Command)
{
    public string Version { get; init; } = "1";
    /// <summary>Variables for each start, under those of the role and the account.</summary>
    public ImmutableSortedDictionary<string, string> Environment { get; init; } = ImmutableSortedDictionary<string, string>.Empty;
    /// <summary>Models to offer before an account was read, the first for a role that names none. A program that offers no choice names its one model here.
    /// One can also say what the program does not: its window, its efforts and what it takes.</summary>
    public ImmutableArray<Model> Models { get; init; } = [];
    /// <summary>The model it runs where its session offers no choice of any.</summary>
    internal Model? Only => Models is [var only] ? only : null;
    /// <summary>A check of an account puts its own session on each model in turn, since a session lists the efforts of the one it is on alone. Without this
    /// the efforts of the others stay open.</summary>
    public bool EachModel { get; init; }
    /// <summary>Whose the models are, for a program of one maker. A review goes to another family than the work it judges.</summary>
    public string? Family { get; init; }
    /// <summary>Whose a model is by how its name begins, for a program that serves several makers.</summary>
    public ImmutableSortedDictionary<string, string> Families { get; init; } = ImmutableSortedDictionary<string, string>.Empty;
    /// <summary>The variable that says where the program keeps its sign-in, if it has one. Each account then has a folder of its own.</summary>
    public string? Home { get; init; }
    /// <summary>Where it keeps its sign-in at a site when that variable is not set, as a shell there writes it. Without it a program that has the variable
    /// runs only on this system, since an account there would be given a folder nobody signed in to.</summary>
    public string? SiteHome { get; init; }
    /// <summary>A command that signs in by a link. Without one the program is asked to sign in by itself, as the protocol has it.</summary>
    public ImmutableArray<string> SignIn { get; init; } = [];
    /// <summary>The command gives BROWSER the return link. A link printed beside it can lead to a separate manual flow.</summary>
    public bool SignInBrowser { get; init; }
    /// <summary>The sign-in command accepts a code from the page as a line on standard input.</summary>
    public bool SignInPaste { get; init; }
    /// <summary>Which of the program's own ways to sign in is meant, by its id, where it offers several. The first can be one that is paid by use.</summary>
    public string? SignInMethod { get; init; }
    /// <summary>How the program names a tool of a server, as `{server}` and `{tool}`, where it is none of the usual ways.</summary>
    public string? Tools { get; init; }
    /// <summary>Words of a failed turn that say the account has reached a limit.</summary>
    public ImmutableArray<string> Limits { get; init; } = [];
    /// <summary>Where it says what the protocol has no field for.</summary>
    public AcpPointers Pointers { get; init; } = new();
    /// <summary>How it is started for a role that does not allow everything: every act of these classes then waits for leave.</summary>
    public AcpStart? Asks { get; init; }
    /// <summary>How it is started to read and judge: it then has these classes only, and none of them can write.</summary>
    public AcpStart? ReadOnly { get; init; }

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false), new ModelText() },
    };

    static readonly string[] Taken = ["text", "image", "audio", "video", "file"];

    // A model is its name, or its name with what is known of it.
    sealed class ModelText : JsonConverter<Model>
    {
        sealed record Known(string Name)
        {
            public int? Window { get; init; }
            public string? DisplayName { get; init; }
            public string? Description { get; init; }
            public string[]? Efforts { get; init; }
            public string? DefaultEffort { get; init; }
            public string[]? Inputs { get; init; }
        }

        public override Model Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return new(reader.GetString()!, null);
            var known = JsonSerializer.Deserialize<Known>(ref reader, options) ?? throw new JsonException("A model is empty.");
            return new(known.Name, known.Window)
            {
                DisplayName = known.DisplayName, Description = known.Description, Efforts = known.Efforts, DefaultEffort = known.DefaultEffort, Inputs = known.Inputs,
            };
        }

        public override void Write(Utf8JsonWriter writer, Model value, JsonSerializerOptions options) => throw new NotSupportedException();
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$")] private static partial Regex Names { get; }

    public static AcpProgram Read(string text)
    {
        static void Must(bool holds, string what) { if (!holds) throw new FormatException($"acp.json: {what}"); }
        AcpProgram program;
        try { program = JsonSerializer.Deserialize<AcpProgram>(text, Json) ?? throw new JsonException("It is empty."); }
        catch (JsonException e) { throw new FormatException($"acp.json: {e.Message}", e); }
        Must(Names.IsMatch(program.Name), "`name` takes letters, digits, `-` and `_`, up to 64 of them.");
        Must(!string.IsNullOrWhiteSpace(program.Version), "`version` is empty.");
        Must(program.Command.Length > 0 && !string.IsNullOrWhiteSpace(program.Command[0]), "`command` names no program.");
        Must(program.Models.All(m => !string.IsNullOrWhiteSpace(m?.Name)), "`models` holds one with no name.");
        Must(program.Models.DistinctBy(m => m.Name).Count() == program.Models.Length, "`models` names one twice.");
        foreach (var model in program.Models)
        {
            Must(model.Window is null or > 0, $"the `window` of {model.Name} is no number of tokens.");
            Must(model.Efforts?.Any(string.IsNullOrWhiteSpace) != true, $"the `efforts` of {model.Name} hold an empty one.");
            Must(model.DefaultEffort is null || model.Efforts?.Contains(model.DefaultEffort) != false, $"the `defaultEffort` of {model.Name} is none of its `efforts`.");
            Must(model.Inputs?.All(Taken.Contains) != false, $"the `inputs` of {model.Name} take {string.Join(", ", Taken.Select(t => $"`{t}`"))}.");
        }
        Must(program.Tools?.Contains("{tool}", StringComparison.Ordinal) != false, "`tools` needs `{tool}` where the tool's own name stands.");
        Must(program.SiteHome is null || program.Home is not null && program.SiteHome is ['~' or '/', ..], "`siteHome` goes with `home`, and begins with `~` or `/`.");
        Must(!program.SignInPaste || !program.SignIn.IsEmpty, "`signInPaste` needs a `signIn` command.");
        Must(!program.SignInBrowser || !program.SignIn.IsEmpty, "`signInBrowser` needs a `signIn` command.");
        Must(program.SignInMethod is null || !string.IsNullOrWhiteSpace(program.SignInMethod) && program.SignIn.IsEmpty,
            "`signInMethod` is the id of one of the program's own ways to sign in, and `signIn` is used instead of all of them.");
        Must(!program.Limits.Any(string.IsNullOrWhiteSpace), "`limits` holds an empty text, which every failure would match.");
        foreach (var (name, pointer) in ((string, string?)[])[("model", program.Pointers.Model), ("resets", program.Pointers.Resets)])
            Must(pointer is null or ['/', _, ..], $"`pointers.{name}` is no JSON Pointer, such as `/_meta/model`.");
        foreach (var (name, start) in ((string, AcpStart?)[])[("asks", program.Asks), ("readOnly", program.ReadOnly)])
        {
            Must(start is null || !start.Classes.IsEmpty, $"`{name}.classes` is empty.");
            Must(start?.Classes.Contains(ActClass.Door) != true, $"`{name}.classes` holds `door`, which is Daoris's own.");
        }
        Must(program.ReadOnly?.Classes.Contains(ActClass.Write) != true, "`readOnly.classes` holds `write`.");
        return program;
    }

    internal AcpDialect Dialect() => Tools is { } join ? new(Name) { Limits = Limits, Pointers = Pointers, Joins = [join] } : new(Name) { Limits = Limits, Pointers = Pointers };
}

/// <summary>Where a program puts what the protocol has no field for, each as a JSON Pointer (RFC 6901). What is not found there is not known.</summary>
public sealed record AcpPointers
{
    /// <summary>In an update of the session: the model that answered, where a choice can stand for one or another can take over.</summary>
    public string? Model { get; init; }
    /// <summary>In the error of a failed prompt: when the limit ends, as a date or as the seconds or milliseconds since 1970.</summary>
    public string? Resets { get; init; }

    internal static JsonElement Find(JsonElement within, string? pointer)
    {
        if (pointer is null) return default;
        foreach (var step in pointer.Split('/').Skip(1).Select(part => part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)))
            within = within.ValueKind != JsonValueKind.Array ? within.Field(step)
                : int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at < within.GetArrayLength() ? within[at] : default;
        return within;
    }
}

/// <summary>Another way to start the program, and the classes of its acts that this holds: arguments after its own, variables over all others, what its
/// session is opened with, and the mode that is put in, which it may not leave.</summary>
public sealed record AcpStart(ImmutableArray<ActClass> Classes)
{
    public ImmutableArray<string> Arguments { get; init; } = [];
    public ImmutableSortedDictionary<string, string> Environment { get; init; } = ImmutableSortedDictionary<string, string>.Empty;
    public string? Mode { get; init; }
    /// <summary>What the session is opened with under `_meta`, the field the protocol leaves to each program.</summary>
    public JsonObject? Meta { get; init; }
}
