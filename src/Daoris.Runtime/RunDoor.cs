using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>The tools a session is given, made from the declarations of the doors in force.</summary>
public static class RunDoors
{
    static readonly RunDoor AskDoor = Make(Arguments(RuntimeProtocol.Ask,
        [("text", "The question, whole: whoever answers sees nothing of your conversation. One you ask on still has what was said between you, so say only what is new.")],
        [("role", "The role to ask. Someone of it who is free answers, or a colleague joins you to. Name either a role or a session."),
        ("companion", "The one to ask in that role, by companion id, as your instructions or status with colleagues true name them. Leave it out for anyone of the role."),
        ("session", "The one session to ask, by its id: the one that asked you, or one whose answer you have, to ask on where it left off. Leave role and companion out then."),
        ("deadline", "Until when someone has to have taken it, as 2030-01-31T17:00:00Z. Leave it out unless the usual ten minutes are too short.")],
        [("materials", "Files that go along, each by the name you were given it under for its latest version, as \"name, version 1\" for that very one, or by its"
            + " place under .daoris. A path that begins with ./ is a file in your folder, copied as it is now. Whoever you ask finds them in their own folder,"
            + " whatever project they are in, so leave what a file says out of the text.")]),
        "Ask a colleague what they can judge or know better than you.", Question.Check);
    static readonly RunDoor HelperStartDoor = Make(Arguments(RuntimeProtocol.HelperStart,
        [("brief", "What to do and what to bring back, whole: the helper sees nothing of your conversation.")],
        [("provider", "Whose agent helps. Leave it out for one like you."), ("model", "Its model. Name its provider too."),
        ("effort", "How hard it thinks. Name its provider too."), ("account", "The account it runs on. Name its provider too.")]),
        "Start a helper on part of your work.", Helper.Check);
    static readonly RunDoor HandOverDoor = Make(Arguments(RuntimeProtocol.HandOver, [("text", "What you did and what is left.")], []),
        "Hand this unfinished work to another agent of your role, who goes on with this conversation. Say in text what you did and what is left. "
        + "It takes effect when your turn ends: end it then. Offered only while such an agent is left.", HandOffs.Check);

    static readonly RunDoor SourceDoor = Make(Schema(RuntimeProtocol.ReadSource, ["source"], new()
        {
            ["source"] = new { type = "string", description = "What to read: the address after a cut marked read_source, an entry number, or the full path of a file you were given." },
            ["find"] = new { type = "string", description = "Words to look for, as they stand in one line. You get the lines that have them, each with its number." },
            ["line"] = new { type = "integer", minimum = 1, description = "The line to begin at, or to look from. The first where you leave it out." },
            ["lines"] = new { type = "integer", minimum = 1, description = $"How many lines, {Sources.Lines} where you leave it out and at most {Sources.MostLines}." },
            ["at"] = new { type = "integer", minimum = 0, description = "Go on inside a very long line, at the number an answer gave for that." },
        }),
        "Read part of something long that you were given only the beginning of, or of a file you were given. Look for words in it, or name the lines you need. "
        + "Each line comes word for word with its number. Check a detail there before you rely on it.", given => Sources.Read(given));

    static RunDoor Make(Door door, string description, Action<JsonElement>? check = null, string? field = null) =>
        new(door.Kind, door.Description ?? description, door.Input!.Value, check is null ? door.ValidateInput : given => { door.ValidateInput(given); check(given); }, field);

    extension(RunDoor)
    {
        internal static RunDoor Ask => AskDoor;
        internal static RunDoor HelperStart => HelperStartDoor;
        internal static RunDoor HandOver => HandOverDoor;
        internal static RunDoor ReadSource => SourceDoor;

        internal static ImmutableSortedDictionary<string, RunDoor> Offered(Given given) => given.OfferedDoors()
            .ToImmutableSortedDictionary(pair => pair.Key, pair => RunDoor.Of(pair.Key, pair.Value) is var door && pair.Key == Session.HelperStart
                ? door with { Description = door.Description + Helper.Casts(given) } : door, StringComparer.Ordinal);

        public static RunDoor Of(string name, Door door) => name switch
        {
            Session.HandBack => Make(HandIn.Door(door), "Hand back the result and end your turn. If messages or answers still wait, read them and hand back the updated result on your next turn."
                + " Where you answer another session's question in a conversation of your own, it gives the answer with its files, and your conversation goes on.", field: "result"),
            Session.Ask => AskDoor with { Description = door.Description ?? AskDoor.Description },
            Session.HelperStart => HelperStartDoor with { Description = door.Description ?? HelperStartDoor.Description },
            Session.HandOver => HandOverDoor with { Description = door.Description ?? HandOverDoor.Description },
            Sources.Door => SourceDoor with { Description = door.Description ?? SourceDoor.Description },
            _ when door.Input is not null => Make(door, $"Call {name}."),
            _ => Make(Strings(door.Kind, ["input"]), door.Description ?? $"Send a text request to {name}.", field: "input"),
        };
    }

    static Door Strings(string kind, string[] required) => Schema(kind, required, required.ToDictionary(name => name, _ => (object)new { type = "string" }));

    // Each argument says what belongs in it, where the agent fills it in.
    static Door Arguments(string kind, (string Name, string Says)[] required, (string Name, string Says)[] optional, (string Name, string Says)[]? lists = null) =>
        Schema(kind, [.. required.Select(a => a.Name)], required.Concat(optional).Select(a => (a.Name, Is: (object)new { type = "string", description = a.Says }))
            .Concat((lists ?? []).Select(a => (a.Name, Is: HandIn.Names(a.Says)))).ToDictionary(a => a.Name, a => a.Is));

    static Door Schema(string kind, string[] required, Dictionary<string, object> properties) => new(kind, DoorIs.Tool, Cell.Allow)
    {
        Input = JsonSerializer.SerializeToElement(new { type = "object", properties, required, additionalProperties = false }),
    };
}
