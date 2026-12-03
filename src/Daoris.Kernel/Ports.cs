namespace Daoris.Kernel;

/// <summary>What the role's holder answered to a requirement, and the actor that answered (the owner's at a question's exit).</summary>
public sealed record HolderAnswer(Outcome Outcome, string? Findings, string? By = null);

/// <summary>What Delivery needs of the work unit: a question to the holder of a role as the last party of an ask, and who must review a landing. A question
/// is waited on as a fact, never inside a look: its answer comes as the question's answered fact, or `TimedOut` at its deadline, and the run takes it (the receipt)
/// only once its own fact records what it did with it, so a kill between the two loses nothing. A question is about one candidate: a new candidate's is its own,
/// and the run takes the one it superseded. Work implements it; the composition wires it into Delivery.</summary>
public interface IAnswerers
{
    /// <summary>The act kind of the one landing decision Delivery puts to a role (a conflict its rebases did not settle, a route's landing abandoned); a requirement passed up names none, and is asked as a review.</summary>
    public const string Land = "land", Denied = "deny";
    /// <summary>Puts a requirement on the run's candidate (its <paramref name="commit"/>) to the holder of the role that answers it, after the machine's answerers have not, at the place of the
    /// run's <paramref name="repo"/>: the question's id (the one asked before about that candidate while it is untaken). A role nobody holds waits vacant until its exit, its deadline past it;
    /// `owner` is the owner's question at once. Null only where no work unit answers. IfYes and IfNo, where given, say what a yes and a no do; <paramref name="kind"/> is <see cref="Land"/> for a landing's decision; <paramref name="paths"/> are the paths the change touches, which the owner's card for a landing reads its words from.</summary>
    Task<string?> AskAsync(RunId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null);
    /// <summary>The question's answer, once it has one: a pass is a yes, any other outcome a no.</summary>
    Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct);
    /// <summary>The run's receipt: the next ask about the same candidate is a new question. Taken before its answer, the question is withdrawn.</summary>
    Task TakeAsync(RunId run, string question, CancellationToken ct);
    /// <summary>Who the policy makes decide landing these paths on the line (an ask of a resolver), judged at the place of the <paramref name="repo"/>: `owner`, a role's name, <see cref="Denied"/> where a rule denies it, or null where none must (a string, so neither side sees Access). It is written as a decision only where <paramref name="once"/> (the run and candidate) is given, once for each rule that decided, at the act's start, since a run's requirements read it on every look.</summary>
    string? Reviewer(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null);
}

/// <summary>Who answers for a role when a line asks, by the line's id: the question's id, or null when nobody supervises it. An ask whose answer the
/// line reads names what it is `about`, which keeps its question apart from the line's others (each of those takes the last one's answer unread and is
/// asked anew). Work implements it; the composition wires it into Lines.</summary>
public interface ISupervision
{
    Task<string?> AskAsync(string role, string line, string question, CancellationToken ct, string? about = null);
    /// <summary>A builder's word for the role's holder (its `say`), each its own question: asked whoever holds the role, so one nobody holds waits vacant
    /// until its exit, the owner, whose card it then is; null only where no work unit answers.</summary>
    Task<string?> TellAsync(string role, string line, string words, CancellationToken ct);
    Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct);
    /// <summary>The line's receipt, once its own fact records what it did with the answer; taken before its answer, the question is withdrawn.</summary>
    Task TakeAsync(string line, string question, CancellationToken ct);
}

/// <summary>A seat: a role at a place and who fills it: the agent kind, the account rule (`any` or an account), the model and effort the row asks for, and the harness
/// mode (`own`, the default: none is set; `full`; `ask`).</summary>
public sealed record Seat(string Role, string Place, string Agent, string Account, string? Model = null, string? Effort = null, string Mode = "own");
/// <summary>The seats as one reading of them: every row, whether they are a fresh home's (it has no casting file yet), and whether they can be read at all. A plan reads them
/// once and asks this.</summary>
public sealed record SeatTable(IReadOnlyList<Seat> Rows, bool Fresh = false, bool Readable = true)
{
    /// <summary>The seat of the role at exactly this place; null when it has none.</summary>
    public Seat? Own(string role, string place) => Rows.FirstOrDefault(r => r.Role == role && r.Place == place);

    /// <summary>The narrowest seat of a wider place that covers this one.</summary>
    public Seat? Wider(string role, string place) => Rows.Where(r => r.Role == role && place.StartsWith(r.Place + "/", StringComparison.Ordinal)).OrderByDescending(r => r.Place.Split('/').Length).FirstOrDefault();

    /// <summary>Who fills the role at the place: its own seat, else the wider one.</summary>
    public Seat? Of(string role, string place) => Own(role, place) ?? Wider(role, place);
}

/// <summary>Where a repository sits and who fills a role there, as a start, a set-up and the assistant read it: the narrowest row that covers the place. Work implements it; the
/// composition wires it into Lines, Delivery and the host. Every member answers nobody seated unless it is given, so a stand-in gives only what it uses.</summary>
public interface ISeats
{
    /// <summary>The place ("machine/group/repository") the policy and the seats read a repository at.</summary>
    string PlaceOf(RepoId repo) => "machine";
    /// <summary>The seats, read afresh.</summary>
    SeatTable Read() => new([]);
    /// <summary>Who fills the role at the repository; null when nobody does.</summary>
    Seat? Of(string role, RepoId repo) => Read().Of(role, PlaceOf(repo));
    /// <summary>Writes the seats at the repository's place and removes the named roles' own seats there, in one write, every other row and key kept; false, with nothing
    /// written, where the seats cannot be read.</summary>
    bool Write(RepoId repo, IReadOnlyList<Seat> put, IReadOnlyList<string> removed) => false;
}

/// <summary>The default: nobody is seated, and every repository sits at the machine.</summary>
public sealed class NobodySeats : ISeats;

/// <summary>What a landing through a route asks (D387): the run's repository, the branch the Host pushed, the line and the commit to bring onto it, the
/// key the plugin performs it under (`&lt;run&gt;/&lt;commit&gt;`), the same for every ask about that candidate, so asking again finds what was done, and the
/// address of the repository's push remote with no user-info (never a path on this machine, D388).</summary>
public sealed record RouteCall(string Route, string Repository, string Branch, string Line, string Commit, string Key, string Remote)
{
    /// <summary>Perform the landing under the key: open the pull request, or find the one opened under it.</summary>
    public const string Perform = "route.perform@1";
    /// <summary>What became of what was done under the key: a pass where it stands open or merged (its words say which, a merge with its commit), refused
    /// where it was abandoned, red where nothing was done. Refused means only abandoned: a state the plugin cannot read (its sign-in refused, its host
    /// unreachable) is answered broken.</summary>
    public const string State = "route.state@1";
}

/// <summary>The routes plugins declare (`<plugin>/<route>`): a landing performed outside the Host, a pull request opened or found. The plugin's answer
/// is the request's end on the bus; `Landed` is still written only where Copies finds the candidate on the line. The plugins unit implements it; the
/// composition wires it into Delivery.</summary>
public interface IRoutes
{
    /// <summary>Opens the request of <paramref name="kind"/> (<see cref="RouteCall.Perform"/> or <see cref="RouteCall.State"/>) about
    /// <paramref name="subject"/> to the plugin that declares the route, switched on and granted, and delivers it with the call's key; returns the
    /// request's id. Refused (an InvalidOperationException) where none serves it.</summary>
    string Ask(string kind, RouteCall call, string subject, Actor asker, DateTimeOffset deadline);
}

/// <summary>The roles a casting row names, the one list: a repository's set-up casts them and the Settings page offers them to the risk policy.</summary>
public static class CastRoles
{
    public const string Builder = "builder";
    public static readonly IReadOnlyList<string> All = [Builder, "reader", "permissions", "supervisor", "panel"];
    /// <summary>The harness modes a casting row names for the role whose holder runs in one, the builder (the others answer read-only): `own`, the default, is never written.</summary>
    public static readonly IReadOnlyList<string> Modes = ["own", "full", "ask"];
}

/// <summary>The one wording of a role and of a place, as `Actors.Worded` is of an actor: a role Daoris names is its catalogue word (`role.&lt;id&gt;`), one a workspace configured stands as written; the machine is `place.machine`, any other place `place.named` with its path past the machine (a repository's, `machine/&lt;name&gt;`, or a workspace's: the path alone never says which, so the words do not).</summary>
public static class Wording
{
    static readonly HashSet<string> Named = [.. CastRoles.All, "intake", "assistant"];
    public static Rows.Words Role(string role) => Named.Contains(role) ? new("role." + role) : new("role.named", new Dictionary<string, string> { ["role"] = role });
    public static Rows.Words Place(string place) => place == "machine" ? new("place.machine") : new("place.named", new Dictionary<string, string> { ["name"] = place.StartsWith("machine/", StringComparison.Ordinal) ? place[8..] : place });
}
