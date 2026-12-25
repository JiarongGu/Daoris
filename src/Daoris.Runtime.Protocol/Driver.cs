using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A provider's driver (note 41): it translates and decides nothing, and holds no session's state. Its card says what it drives; it opens a run, one
/// life of the provider's conversation, which reports through its sink what happens, <see cref="Report.Ready"/> first unless it dies opening.</summary>
public interface IDriver
{
    Card Describe();
    AccountAccess? Accounts => null;

    /// <summary>Use only this opening's machine for Hal calls. The life retires it on close or mark refusal.</summary>
    Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct);
}

public static class DriverList
{
    /// <summary>The list with this driver in place of its provider's present one, or after the rest. Each provider has one driver.</summary>
    public static IReadOnlyList<IDriver> With(this IReadOnlyList<IDriver> drivers, IDriver driver)
    {
        var provider = driver.Describe().Provider;
        return drivers.Any(d => d.Describe().Provider == provider)
            ? [.. drivers.Select(d => d.Describe().Provider == provider ? driver : d)] : [.. drivers, driver];
    }
}

/// <summary>One life of a provider's conversation. A turn, by its number, starts from its input and its reports follow, <see cref="Report.Ran"/> first and
/// <see cref="Report.TurnEnded"/> last unless the run dies or an interrupt expires first. A breakdown can still refine that turn's <see cref="Report.Fill"/>.
/// An act it proposes on one of Daoris's doors waits for its result.
/// An own act waits for its decision where the report says the provider is waiting. On allow the provider does it and reports it done.
/// On refusal the act does not happen. The card says whether the reason reaches the agent. A message
/// is reported as <see cref="Report.SayTaken"/> on provider confirmation or <see cref="Report.SayNotTaken"/> on a miss, even if the turn just ended.
/// An interrupt honoured in time ends its turn as `interrupted` and keeps the run. A late interrupt or decision does nothing. Disposed, it closes and reports
/// <see cref="Report.RunEnded"/> unless it already reported its death.
/// Turn, Say, Interrupt, Decide and Result must return a task without blocking. The inbox waits for
/// each call's synchronous part before it can start the next call, including an interrupt.</summary>
public interface IRun : IAsyncDisposable
{
    Task Turn(int turn, Entry input, CancellationToken ct);

    Task Say(int turn, Entry message, CancellationToken ct);

    Task Interrupt(int turn, CancellationToken ct);

    Task Decide(ActId act, bool allow, string? reason, CancellationToken ct);

    Task Result(ActId act, ActEnd end, string text, CancellationToken ct);
}

/// <summary>An idle run that can change the effort for the next turn in place. Null restores the program's default.
/// False means the change is unsupported and the run is untouched. A refused or failed request throws.</summary>
public interface IEffortRun
{
    Task<bool> SetEffort(string? effort, CancellationToken ct);
}

/// <summary>Where a run reports, in the order things happen to it.</summary>
public interface IRunSink
{
    void Report(Report report);
}

/// <summary>A driver's provider, models, seed format, support for resume and mid-turn messages, and how a launch holds each class of the provider's own
/// acts to a role's rule.</summary>
public sealed record Card(string Provider)
{
    public required ImmutableArray<Model> Models { get; init; }
    /// <summary>The provider can check an explicit name at launch and report capacity with Fill.</summary>
    public bool AcceptsNamedModels { get; init; }
    /// <summary>Environment names to check in a role preview. The driver and Hal
    /// still resolve the actual launch when the attempt opens.</summary>
    public ImmutableArray<string> LaunchVariables { get; init; } = [];
    public required Seeding Seeding { get; init; }
    public bool Resumes { get; init; }
    public bool MidTurn { get; init; }
    /// <summary>How a launch holds each class of the provider's own acts. A class not named here is loose.</summary>
    public ImmutableDictionary<ActClass, Hold> Own { get; init; } = ImmutableDictionary<ActClass, Hold>.Empty;
    /// <summary>The classes a read-only launch still gives, with none of their acts able to write. None where the driver has no such launch.</summary>
    public ImmutableArray<ActClass> ReadOnly { get; init; } = [];
    /// <summary>Explicit model metadata wins. A driver serving one family can name it once.</summary>
    public string? Family { get; init; }
    /// <summary>Whose a model is by how its name begins, for a provider that serves several makers. The longest beginning wins.</summary>
    public ImmutableSortedDictionary<string, string> Families { get; init; } = ImmutableSortedDictionary<string, string>.Empty;
    public string FamilyOf(string model) => Resolve(model)?.Family ?? Families.Where(f => model.StartsWith(f.Key, StringComparison.Ordinal))
        .OrderByDescending(f => f.Key.Length).Select(f => f.Value).FirstOrDefault() ?? Family ?? model;
    /// <summary>The family of the model a cast asking for this name would run, none where the card offers no such model.</summary>
    public string? Maker(string? model) => Resolve(model) is { } resolved ? FamilyOf(resolved.Name) : null;
    public bool DeliversRefusalReason { get; init; }

    /// <summary>The requested model, or the first on the card when the cast leaves it open.</summary>
    public Model? Resolve(string? name) => Models.FirstOrDefault(m => name is null || name == m.Name)
        ?? (AcceptsNamedModels && !string.IsNullOrWhiteSpace(name) ? new(name, null) : null);
}

/// <summary>A model offered by the provider and its context window in tokens.</summary>
public sealed record Model(string Name, int? Window, string? Family = null)
{
    /// <summary>The maker's advertised ceiling before settings and reserves. Only Window is a budget for the current run.</summary>
    public int? MaxWindow { get; init; }
    public string? DisplayName { get; init; }
    public string? Description { get; init; }
    /// <summary>Wire values in the order offered. Null leaves the choice open. An empty list explicitly offers no adjustment.</summary>
    public IReadOnlyList<string>? Efforts { get; init; }
    public string? DefaultEffort { get; init; }
    public IReadOnlyList<string>? Inputs { get; init; }
    public IReadOnlyList<string>? Features { get; init; }
}

/// <summary>Whether the driver takes native entries or a single plain rendering.</summary>
public enum Seeding { Native, Plain }

/// <summary>What a driver's launch can do with one class of the provider's own acts: nothing, so only a role that allows the class can be kept; leave the
/// class out, though an act of it asks no one once it is given; have every act of it wait for its decision; or never give it.</summary>
public enum Hold { Loose, Omits, Waits, Absent }

/// <summary>How far this act was caught: Daoris decided it before it happened, it was only seen going ahead, or the provider's program turned it away before
/// it began.</summary>
public enum Catch { Decided, Seen, TurnedAway }

/// <summary>A model and the effort it runs at, each unknown where null. An effort belongs only to the model it was read with.</summary>
public sealed record Tier(string? Model, string? Effort);

/// <summary>The doors beside the seed, and what the run may do with the provider's own tools. The launch leaves out a class refused, or holds it. Native
/// drivers get Window, plain drivers get Plain. With a mark either holds only the additions.</summary>
public sealed record RunStart(string Session, int Run, Cast Cast, OwnRules Own, ImmutableSortedDictionary<string, RunDoor> Doors,
    ImmutableArray<Entry> Window, string? Plain, string? Mark, string Folder, ImmutableSortedDictionary<string, string> Env)
{
    /// <summary>A reading. Give only the card's <see cref="Card.ReadOnly"/> classes, under the same rules.</summary>
    public bool ReadOnly { get; init; }
    public bool Allows(ActClass of) => Own[of] == Cell.Allow;
    /// <summary>What to bring of the setup the provider's program already has (note 117). The driver says in <see cref="Report.Ready"/> what became of it.</summary>
    public Setup Setup { get; init; } = Setup.None;
}

/// <summary>Open could not restore the marked window. Nothing was reported. The life proves the
/// launch has ended before handing a cold opening a fresh machine.</summary>
public sealed class MarkRefusedException : Exception;

/// <summary>An act's run, turn and the driver's id within that turn. The driver may reuse the id in another turn.</summary>
public sealed record ActId(int Run, int Turn, string Id);
public sealed record PlanStep(string Text, string? Status = null);

/// <summary>A file an act names. A change carries its lines as unified hunks where the call itself holds them, and the new place of a file that moves.</summary>
public sealed record FileLocation(string Path, int? Line = null)
{
    public string? Patch { get; init; }
    public string? To { get; init; }
}

/// <summary>What an act does, in words every provider shares, for whoever reads the session: a person, or the maker it goes on with. Its driver reads it from
/// its own protocol. The class beside it is what a rule judges and the raw input is the evidence. Neither is ever taken from this.</summary>
public sealed record ActAbout(Deed Does, string? Subject = null)
{
    /// <summary>The provider's own name for the tool.</summary>
    public string? Tool { get; init; }
    /// <summary>The driver identified a call to a connected service.</summary>
    public bool Service { get; init; }
    /// <summary>What the agent said the call is for.</summary>
    public string? Note { get; init; }
    /// <summary>Where a search or a listing looks.</summary>
    public string? Within { get; init; }
}

/// <summary>The verb of an act. A provider may read a file through its shell, so this can differ from the class the act is judged by.</summary>
public enum Deed { Read, List, Search, Write, Edit, Delete, Move, Run, Fetch, WebSearch, Delegate, Plan, Other }

/// <summary>The operation paired with its result or cut-off note. Only a result has a known end.</summary>
public sealed record Call(ActClass Class, string? Door, string Input, ActEnd? End)
{
    /// <summary>All of the input, where only the beginnings of its long texts stand here.</summary>
    [JsonIgnore] public Original? Whole { get; init; }
}

/// <summary>Where the record holds an entry: the fact that wrote it, the one that proposed its act where it is what an act came to, and the person's last change
/// of its words. Each is a place in the one order of the record, which never changes, so the entry can be read again exactly as it stood.</summary>
public readonly record struct Recorded(long Seq, long? Call = null, long? Words = null);

/// <summary>One entry of a session's context, numbered when written: its kind (`instructions` or `brief`, each pinned, the agent's `text` or `thought`, a caller's
/// `message`, a `question`, `answer` or `reset`, unfinished `partial` text, `continue`, a summary request or summary, an act's `result`, or its `cutoff` note) and its text. A large result holds its
/// head and where the whole is kept under Daoris's home with its blob id or why it could not be kept.</summary>
public sealed record Entry(int N, string Kind, string Text, string? Kept = null, string? NotKept = null, int? Tokens = null, ActId? Act = null,
    string? From = null)
{
    public string Kind { get; } = Kind;
    public bool Pinned => Kind is Instructions or Brief;

    /// <summary>Where a program receives its history and first turn as one string, a new message must not read as the tail of the last reply.</summary>
    public string AfterPlain(string? history) => string.IsNullOrEmpty(history) ? Text
        : Kind == Message ? $"[Conversation history including previous requests and replies]\n{history}\n\n[End of history. The current message to answer follows.]\n{Text}"
        : history + "\n\n" + Text;

    public Call? Call { get; init; }
    public string? Blob { get; init; }
    /// <summary>Who sent it. A message always says so, and a question where another session asks it.</summary>
    public string? From { get; } = Kind switch { Message => RequireSender(From), Question => From, _ => null };
    internal static string RequireSender(string? from) => !string.IsNullOrWhiteSpace(from) ? from
        : throw new System.Text.Json.JsonException("A message needs a sender in from.");
    internal bool FromPerson => From == Protocol.RuntimeProtocol.Person;
    /// <summary>Whose words these are when a service only passes them on: the person's, or the agent's that handed the work out.
    /// The service vouches for the name. <see cref="From"/> stays the sender the kernel stamped.</summary>
    public string? Author { get; init; }
    /// <summary>What the person, or whoever the session works for, told it. No agent's account of it can stand in for the words.</summary>
    internal bool Directs => FromPerson || Author is not null;
    internal Entry ForAgent()
    {
        var text = From is null || FromPerson ? Text
            // Without this an agent on duty takes another one's question for the person's words, and cannot tell where its answer goes.
            : Kind == Question ? $"[from {From}, which gets the last words of this turn as your answer]\n{Text}"
            : Author is null ? $"[from {From}]\n{Text}" : $"[from {Author}, passed on by {From}]\n{Text}";
        return this with { Text = Underway is null ? text : $"{text}\n\n{Underway}" };
    }
    /// <summary>What the turn that took this up told its agent of the work still out. The turn's start keeps it, and no words of anybody's hold it.</summary>
    internal string? Underway { get; init; }
    public string? OperationId { get; init; }
    /// <summary>Overrides the entry kind where a notice need not delay a result or a recovery carries unanswered words.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? KeepsOpen { get; init; }
    public string? Seat { get; init; }
    /// <summary>The files given with the words. Every agent reads where each one is in its own folder (<see cref="Window.Text"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<KeptFile>? Files { get; init; }
    /// <summary>The pictures among them as this turn's driver takes them, read for the turn. No record holds them.</summary>
    [JsonIgnore] public IReadOnlyList<Image>? Images { get; init; }
    /// <summary>All the guidance in effect at the conversation's place, where it changed since its agent was last given any. Every agent reads it
    /// after the words (<see cref="Window.Text"/>), which stay the person's alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Lesson>? Lessons { get; init; }
    /// <summary>The press that said the same words to several of one chat at once, by its place in the record. Each of them has an entry of their own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Round { get; init; }
    /// <summary>What the words bring along of a chat of several. Their agent reads it around the words (<see cref="Window.Text"/>), which stay the person's alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Heard? Heard { get; init; }
    /// <summary>The person changed the words while they waited.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Revised { get; init; }
    public int? Reference { get; init; }
    /// <summary>All of the text, where only its beginning stands here.</summary>
    [JsonIgnore] public Original? Whole { get => field ?? (Kept is null ? null : new(Kept)); init; }
    internal long? QuestionId { get; init; }
    internal Recorded Recorded { get; init; }

    internal Entry Head(int length) => this with { Text = First(Text, length), Tokens = null };
    internal static string First(string text, int length) => text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    public const string Instructions = "instructions", Brief = "brief", Said = "text", Message = "message", ActResult = "result", CutOff = "cutoff";
    public const string Partial = "partial", Continue = "continue", Thought = "thought", Reset = "reset";
    public const string Question = "question", Answer = "answer";
    public const string Summarise = "summarise", Summary = "summary";
}

/// <summary>A picture given with the words, for a driver whose provider takes pictures in a message: its bytes, or its path in the session's folder.</summary>
public sealed record Image(string Name, string Type, string Path, ReadOnlyMemory<byte> Bytes);

/// <summary>How an act ended. A failure is the word of whoever carried it out, and may leave a part done. A refused act never happened. One whose
/// result nobody can tell has no end: it is cut off.</summary>
public enum ActEnd { Done, Failed, Refused }

/// <summary>Why a provider could not serve a turn. A passing outage is the service's own, overloaded or out of reach, and the same cast can be asked
/// again later. A lasting one is this account's or model's, signed out or not offered, and only another cast helps.</summary>
public enum Outage { Passing, Lasting }

/// <summary>What a run reports, in order. A later Ran supplies better evidence. Usage is the turn's totals so far.
/// Fill gives the provider's live token count and window capacity for the measured model.</summary>
public abstract record Report
{
    /// <summary>The driver's turn number routes the report in the inbox. The session facts keep their own identity.</summary>
    public abstract record ForTurn([property: JsonIgnore] int Turn) : Report;
    public abstract record ForAct(ActId Act) : Report;

    public sealed record Ready(string? Mark, string? Tree = null, bool Seeded = false) : Report
    {
        /// <summary>What the provider's program says it will run, read before any turn. Evidence of the setting, never of a turn.</summary>
        public Tier? Expects { get; init; }
        /// <summary>What this run has of the setup the provider's program already had, and what of it was left out.</summary>
        public IReadOnlyList<Brought> Brought { get; init => field = value.Count == 0 ? [] : value; } = [];
    }
    /// <summary>Evidence from provider output that the turn input and any deferred seed reached the provider. It gives the whole model and effort pair,
    /// a field null where the provider does not say it.</summary>
    public sealed record Ran(int Turn, string Provider, string? Account, string? Model, string? Effort) : ForTurn(Turn)
    {
        public string? Family { get; init; }
    }
    public sealed record Partial(int Turn, string Part) : ForTurn(Turn);
    public sealed record Text(int Turn, string Said, int? Tokens = null) : ForTurn(Turn);
    public sealed record Thought(int Turn, string Content, int? Tokens = null) : ForTurn(Turn);
    public sealed record SayTaken(int Entry) : Report;
    public sealed record SayNotTaken(int Entry) : Report;
    public sealed record Progress(int Turn, IReadOnlyList<PlanStep>? Steps = null, string? Patch = null) : ForTurn(Turn);
    public sealed record ActProposed(ActId Act, ActClass Class, string? Door, string Input) : ForAct(Act)
    {
        /// <summary>The provider is holding this own act until it is decided. Without it the act went ahead and is only seen.</summary>
        public bool NeedsDecision { get; init; }
        /// <summary>Every act of the provider's own says what it is. A door's name already does.</summary>
        public ActAbout? About { get; init; }
        public IReadOnlyList<FileLocation>? Files { get; init; }
    }
    public sealed record ActDone(ActId Act, string Result, int? Tokens = null) : ForAct(Act)
    {
        public bool Failed { get; init; }
        /// <summary>What it turned out to be, where the provider only says at the end.</summary>
        public ActAbout? About { get; init; }
    }
    /// <summary>An own act the provider's program turned away before it began or asked, such as a call its tool could not read. It had no effect.</summary>
    public sealed record ActTurnedAway(ActId Act, ActClass Class, string Input, string Why, int? Tokens = null) : ForAct(Act)
    {
        public ActAbout? About { get; init; }
    }
    /// <summary>Turn totals so far. Cache reads and writes are not counted yet.</summary>
    public sealed record Usage(int Turn, long? Input, long? Output) : ForTurn(Turn)
    {
        public ReportedCost? Cost { get; init; }
    }
    public sealed record ReportedCost(string Amount, string Currency);
    /// <summary>The duration the driver knows for a quota window and the allowance or model it applies to.
    /// Window itself stays an opaque identifier, also used for a label when no period is known.</summary>
    public sealed record QuotaPeriod(long Minutes, string? Allowance = null, string? Model = null);
    public sealed record Quota(string Status, DateTimeOffset? Resets = null, string? Overage = null, double? Utilization = null,
        string? Window = null, bool Blocks = false) : Report
    {
        public QuotaPeriod? Period { get; init; }
    }
    /// <summary>The program's reported size for a category. Estimates can differ from the total. Deferred content occupies no space yet.</summary>
    public sealed record ContextCategory(string Name, long Tokens, string? Id = null, bool Deferred = false);
    /// <summary>The effective context window of the model at work. A size alone says nothing about how many tokens it holds.</summary>
    public sealed record Fill(int Turn, long? Tokens, int Window, string Model) : ForTurn(Turn)
    {
        public ImmutableArray<ContextCategory>? Categories { get; init; }
    }
    public sealed record ProviderCompacted : Report;
    public sealed record LimitHit(string? Account = null, DateTimeOffset? Resets = null) : Report;
    public sealed record Malformed(string Raw) : Report;
    public sealed record TurnEnded(int Turn, string Reason, string? Detail = null) : ForTurn(Turn)
    {
        /// <summary>Set where the provider could not serve the turn, whatever was asked. A refusal of the request itself has none, and neither
        /// has a limit or a full context, which end with reasons of their own.</summary>
        public Outage? Outage { get; init; }

        public static TurnEnded ProviderFailure(int turn, string why, Outage? outage = null) =>
            new(turn, "providerFailed", why) { Outage = outage };

        /// <summary>What an HTTP answer says about the service, none where it refused this request. No status means no answer came.</summary>
        public static Outage? OutageOf(int? status) => status switch
        {
            401 or 403 => Daoris.Runtime.Outage.Lasting,
            null or 408 or 429 or >= 500 => Daoris.Runtime.Outage.Passing,
            _ => null,
        };
    }
    public sealed record RunEnded(string Reason, int? Exit = null, ImmutableArray<string>? LastLines = null) : Report
    {
        public bool ProtocolFailure { get; init; }
        /// <summary>The program will not run this cast as it was asked, so opening it again changes nothing.</summary>
        public bool Unsuited { get; init; }
    }
}
