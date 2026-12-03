using System.Text;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Agents;

/// <summary>Every catalogue key the Daoris assistant's place emits; Words.json holds each in English and Chinese.</summary>
internal static class DeskWords
{
    public const string StartRepositoryWhen = "agents.desk.start.repository.when";
    public const string StartAccountWhen = "agents.desk.start.account.when";
    public const string StartRepository = "agents.desk.start.repository";
    public const string StartSetupWhen = "agents.desk.start.setup.when";
    public const string StartRolesWhen = "agents.desk.start.roles.when";
    public const string RefusedPayload = "agents.desk.refused.payload";
    public const string StartAskWhen = "agents.desk.start.ask.when";
    public const string RefusedPermission = "agents.desk.refused.permission";
    public const string StartAccount = "agents.desk.start.account";
    public const string RefusedNone = "agents.desk.refused.none";
    public const string RefusedBusy = "agents.desk.refused.busy";
    public const string RefusedVerb = "agents.desk.refused.verb";
    public const string StartSetup = "agents.desk.start.setup";
    public const string StartRoles = "agents.desk.start.roles";
    public const string FormWords = "agents.desk.form.words";
    public const string WhoUntold = "agents.desk.who.untold";
    public const string Answering = "agents.desk.answering";
    public const string StartAsk = "agents.desk.start.ask";
    public const string Composer = "agents.desk.composer";
    public const string ActSay = "agents.desk.act.say";
    public const string Failed = "agents.desk.failed";
    public const string Who = "agents.desk.who";
}

/// <summary>What the host reads of the machine for *Get started*: the repositories, those that hold no declaration yet, those whose builder nobody was cast
/// as, and whether anything was asked. The desk reads the accounts itself.</summary>
public sealed record Machine(IReadOnlyList<string> Repositories, IReadOnlyList<string> NotSetUp, IReadOnlyList<string> Uncast, bool Asked);

/// <summary>What a turn of hers is, as her tools are handed it: the owner's words that began it, who said them, and the agent that answers it.</summary>
public sealed record DeskTurn(string Words, Actor By, string Agent);

/// <summary>Her session and her agent's conversation, kept in the desk's state folder (`session.json`), never the agent's working directory: the id is hers across restarts, the conversation resumed while the same agent is cast.</summary>
sealed record DeskSession(string Id, string? Agent, string? Account, string? Conversation);

/// <summary>`Folder` is where the desk's agent runs (a folder of its own: its brief names no other); `Actors` mints its actor; `Tools` are the tools it is served for a turn, each
/// doing what it says when called and answering in text; `Cast` is the `assistant` role's row, null where nobody is cast, and then the first ready account answers;
/// `Permit` answers a permission ask of its harness for the actor that asked (denied where none is given).</summary>
public sealed record DeskOptions(string Folder, IActors Actors, Func<Actor, DeskTurn, IReadOnlyList<Tool>> Tools, Func<Machine> Machine, Func<Seat?>? Cast = null,
    Func<PermissionAsk, Actor, Seat, CancellationToken, Task<PermissionVerdict>>? Permit = null)
{
    /// <summary>Where her kept session lives (the working folder where none is given); `Taken` says an id is a session of the ledger's, which she never takes (a new one begins); `Log` is the host's.</summary>
    public string? State { get; init; }
    public Func<string, bool>? Taken { get; init; }
    public Action<string>? Log { get; init; }
}

/// <summary>The Daoris assistant's place (`17-assistant.md`; the code keeps the desk's name): the owner's conversation with one agent cast as the `assistant` role at
/// the machine. The conversation is an `Agent` actor of that role, started by the owner, minted at each start in her one stable session (`session.json` in her folder keeps its id and her agent's conversation, which a restart resumes); the tools it is served act when called, and its harness runs
/// in the mode its row says (`own` where none), its permission asks answered by the one ruler the host hands it. It also judges *Get started* (`start/1` to `start/5`: an
/// account signed in, a repository, set up, its builder cast, an ask), the floor that needs no model. Each turn says which tier ran. Her story rows live in this process.</summary>
public sealed class Desk : IRowSource, IDisposable
{
    public const string Composer = "composer/desk", RowKind = "desk", StartKind = "start", Role = "assistant";
    static readonly string[] Steps = [DeskWords.StartAccount, DeskWords.StartRepository, DeskWords.StartSetup, DeskWords.StartRoles, DeskWords.StartAsk],
        Whens = [DeskWords.StartAccountWhen, DeskWords.StartRepositoryWhen, DeskWords.StartSetupWhen, DeskWords.StartRolesWhen, DeskWords.StartAskWhen];

    readonly Accounts accounts;
    readonly IAgents agents;
    readonly IClock clock;
    readonly DeskOptions o;
    readonly RowFeed feed;
    readonly object gate;   // the feed's, so a build reads the story as a press leaves it
    readonly List<Row> story = [];
    readonly CancellationTokenSource life = new();
    readonly DateTimeOffset begun;
    Seat? seat;
    Actor? speaker;   // the conversation's actor, minted when it begins and again after a restart
    DeskSession? kept;   // her session as `session.json` holds it, read at her first turn
    readonly FileStore store;
    string? conversation, tier;   // the tier the turn running now ran, once the agent reports it
    bool turning;
    IReadOnlyList<Row> started;   // the steps as last read: read again on a refresh, never on each word the agent says
    int turnStart;

    public Desk(Accounts accounts, IAgents agents, IClock clock, DeskOptions options)
    {
        (this.accounts, this.agents, this.clock, o) = (accounts, agents, clock, options);
        store = new FileStore(o.State ?? o.Folder);
        begun = clock.Now;
        started = [.. Started()];
        feed = new(begun.ToUnixTimeMilliseconds(), Rows);
        gate = feed.Gate;
        accounts.Changed += () => _ = Task.Run(Refresh);   // never inside the writer's call
    }

    public string Kind => RowKind;

    public void Dispose() => life.Cancel();

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    /// <summary>Reads the steps again and sends what changed.</summary>
    public void Refresh()
    {
        lock (gate)
        {
            started = [.. Started()];
            feed.Refresh();
        }
    }

    /// <summary>A press is answered only where the channel it came through stood for the owner (`By`); the only one is the owner's words.</summary>
    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (press.By is not { } by) return Task.FromResult(Refuse(DeskWords.RefusedPermission));   // the press came through Views, which asked for `operate` of its caller
        lock (gate) return Task.FromResult(feed.Find(press.RowId) is not { } shown || !shown.Offers(press.Verb) ? Refuse(DeskWords.RefusedVerb) : Say(press, by));
    }

    Answer Say(Press press, Actor by)
    {
        var words = press.Payload is { ValueKind: JsonValueKind.Object } payload && payload.TryGetProperty("words", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString()?.Trim() : null;
        if (string.IsNullOrEmpty(words)) return Refuse(DeskWords.RefusedPayload);
        if (turning) return Refuse(DeskWords.RefusedBusy);
        var who = Choose();   // the row is read at each turn: a change to it applies from this one
        if (who is null) return Refuse(DeskWords.RefusedNone);   // the first account is the Studio form's: no agent can act for it
        kept ??= Loaded();
        if (kept.Agent != who.Agent || kept.Account != who.Account) { (conversation, speaker) = (null, null); Keep(kept with { Agent = who.Agent, Account = who.Account, Conversation = null }); }   // another agent or account starts a conversation of its own, in the same session
        else conversation ??= kept.Conversation;
        var actor = speaker ??= o.Actors.Mint(ActorKind.Agent, by, new ActorScope(Role: Role, Session: kept.Id, Agent: who.Agent));
        (turning, tier, turnStart) = (true, null, story.Count);   // a new turn's rows carry no tier until this turn's is reported
        story.Add(Said(Shape.SaidOwner, Text.Written(words), null, "owner"));
        var place = PlaceOf(press.Payload);
        Func<bool, string> prompt = fresh => (fresh ? Brief() + "\n\n" : "") + Prompt(place, words);
        feed.Refresh();
        _ = Task.Run(() => TurnAsync(who, actor, prompt, new DeskTurn(words, by, who.Agent)));
        return Now(Composer);
    }

    /// <summary>The place Views stamped on the words, as their payload carries it: one short line of printable characters (no control, line or paragraph separator, format or
    /// private-use character, no quote or backslash), else none.</summary>
    static string? PlaceOf(JsonElement? payload) =>
        payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("place", out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 and <= 200 } place && place.All(Printable) ? place : null;

    static bool Printable(char c) => c is not ('"' or '\\') && (c == ' ' || char.GetUnicodeCategory(c) is not (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator
        or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.SpaceSeparator or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.Surrogate or System.Globalization.UnicodeCategory.OtherNotAssigned));

    /// <summary>The turn's prompt: the place the owner is looking at, quoted, where there is one, then their words, so "this repository" needs no name.</summary>
    static string Prompt(string? place, string words) => place is null ? words : $"(The owner's window is showing the place \"{place}\".)\n{words}";

    /// <summary>One turn of the desk's agent: its words as they come, each message a row with the agent and the tier that ran; a turn that fails says so.</summary>
    /// <summary>Her kept session, or a new one where none is kept or its id is a session of the ledger's (the host log says so).</summary>
    DeskSession Loaded()
    {
        var read = store.Read<DeskSession>("session");
        if (read is not null && o.Taken?.Invoke(read.Id) != true) return read;
        if (read is not null) o.Log?.Invoke($"the assistant's kept session {read.Id} is a session of the ledger's: a new one begins");
        return new DeskSession("s-" + Guid.NewGuid().ToString("N")[..8], null, null, null);
    }

    void Keep(DeskSession now) => store.Write("session", kept = now);

    async Task TurnAsync(Seat who, Actor actor, Func<bool, string> prompt, DeskTurn told)
    {
        Ended? end = null;
        using var turn = CancellationTokenSource.CreateLinkedTokenSource(life.Token);   // an ask still waiting when the turn or the host ends is withdrawn
        try
        {
            var start = (string text, string? resuming) => agents.StartAsync(new StartRequest(new AgentId(who.Agent), resuming is null && who.Account != "any" ? new AccountId(who.Account) : null, Directory.CreateDirectory(o.Folder).FullName, text,
                resuming is null ? who.Model : null, resuming is null ? who.Effort : null, resuming, o.Tools(actor, told), (ask, ct) => PermitAsync(ask, actor, who, ct, turn.Token), Modes.Of(who.Mode)), life.Token);
            for (var resuming = conversation; ; resuming = null)   // the kept conversation first; one that cannot be resumed is dropped and a fresh one starts, the session kept
            {
            var text = prompt(resuming is null);
            var run = resuming is null ? await start(text, null) : await Tried(() => start(text, resuming));
            if (run is null) { Forget(); continue; }   // the agent would not start it (the account is off, the conversation is gone)
            end = null;
            var spoke = false;
            int? at = null;
            var message = new StringBuilder();
            try
            {
                lock (gate)   // kept inside the try that cancels the run, so a failed write leaks nothing
                {
                    (seat, conversation) = (who, run.Conversation.Length > 0 ? run.Conversation : resuming);
                    if (conversation != kept!.Conversation) Keep(kept with { Conversation = conversation });
                }
                await foreach (var fact in run.Facts.WithCancellation(life.Token))
                {
                    switch (fact)
                    {
                        case TierRan { Ran: { } ran }:
                            lock (gate)
                            {
                                // An agent reports the tier that ran as its turn ends: what this turn said is stamped with it, never with a tier asked for.
                                tier = ran;
                                for (var i = turnStart; i < story.Count; i++)
                                    if (story[i].Shape == Shape.SaidAgent)
                                        story[i] = story[i] with { Evidence = story[i].Evidence with { Tier = tier }, Detail = story[i].Detail is { Words: { Key: DeskWords.WhoUntold } w } ? new Text(new Words(DeskWords.Who, w.Args, w.Parts), null) : story[i].Detail };
                                feed.Refresh();
                            }
                            break;
                        case Said s:
                            spoke = true;
                            message.Append(s.Text);
                            lock (gate)
                            {
                                var row = Said(Shape.SaidAgent, Text.Written(message.ToString()), who, "turn");
                                if (at is { } i) story[i] = row with { Id = story[i].Id, Since = story[i].Since };
                                else { at = story.Count; story.Add(row); }
                                feed.Refresh();
                            }
                            break;
                        case MessageEnded: (at, message) = (null, new StringBuilder()); break;
                        case TurnEnded: await run.FinishAsync(); break;
                        case Ended e: end = e; break;
                    }
                }
            }
            finally { if (end is null) await run.CancelAsync(); }
            if (resuming is not null && !spoke && end is { Kind: not (EndKind.Done or EndKind.Cancelled) }) { Forget(); continue; }   // it started and failed before a word: not resumable
            break;
            }
            if (end is { Kind: not (EndKind.Done or EndKind.Cancelled) }) Failed(end.Raw ?? end.Kind.ToString());
        }
        catch (OperationCanceledException) when (life.IsCancellationRequested) { }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException) { Failed(e.Message); }
        catch (IOException) { Failed("her session could not be kept"); }
        finally
        {
            turn.Cancel();
            lock (gate) { turning = false; feed.Refresh(); }
        }
    }

    static async Task<T?> Tried<T>(Func<Task<T>> start) where T : class
    {
        try { return await start(); }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    /// <summary>The kept conversation is dropped, the session kept.</summary>
    void Forget() { lock (gate) { conversation = null; Keep(kept! with { Conversation = null }); } }

    async Task<PermissionVerdict> PermitAsync(PermissionAsk ask, Actor actor, Seat who, CancellationToken ct, CancellationToken over)
    {
        if (o.Permit is not { } permit) return PermissionVerdict.Deny("no ruler answers the assistant's asks");
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct, over);
        try { return await permit(ask, actor, who, bound.Token); }
        catch (OperationCanceledException) when (over.IsCancellationRequested) { return PermissionVerdict.Deny("the turn is over: take up nothing more"); }
    }

    void Failed(string why)
    {
        lock (gate) story.Add(Said(Shape.SaidAgent, Text.Of(DeskWords.Failed, new Dictionary<string, string> { ["why"] = why }), seat, "failure"));
    }

    /// <summary>The agent of the casting's `assistant` row, else the first agent with a ready account.</summary>
    Seat? Choose() => o.Cast?.Invoke()
        ?? agents.Known.Select(a => accounts.Choose(a.Id, null) is { } account ? new Seat(Role, "machine", a.Id.Value, account.Value) : null).FirstOrDefault(s => s is not null);

    /// <summary>The machine as the agent reads it: what it has, with no folder named.</summary>
    string Brief()
    {
        var m = o.Machine();
        static string Listed(IEnumerable<string> names) => string.Join(", ", names.DefaultIfEmpty("none"));
        return "You are the Daoris assistant, which runs AI coding agents for its owner on this machine. You help the owner add repositories and accounts, set a "
            + "repository up and change its settings by calling your tools: each does what it says at once, and answers with what was done or why it was refused. Do only "
            + "what they asked for. To answer how something is set up (who builds or reviews where, its checks, the accounts), call your read_ tools first: they change nothing. "
            + "Work on a repository's files is a session opened there: call open_session with the repository, a title and a brief (what is wanted and the context it needs); it answers at once, and how the session ended you read later with read_sessions, for nothing wakes you. "
            + "Changing configuration asks the owner the first time: where it is refused, say so and do not try again. You may tidy rules with set_rule and remove_rule, never leaving a role looser than you are yourself. "
            + "The first account is added in the Studio's form, never by you. Answer briefly, in the owner's language.\n"
            + $"Accounts: {Listed(accounts.List().Select(a => $"{a.Name} ({a.Agent.Value}, {a.State})"))}.\nRepositories: {Listed(m.Repositories)}.\n"
            + $"Not set up: {Listed(m.NotSetUp)}. Builder not cast: {Listed(m.Uncast)}. Asked anything yet: {(m.Asked ? "yes" : "no")}.";
    }

    Row Said(Shape shape, Text words, Seat? who, string @class) =>
        new($"desk/{story.Count + 1:D4}", RowKind, 0, words, who is null ? null : new Text(new Words(tier is null ? DeskWords.WhoUntold : DeskWords.Who, null, new Dictionary<string, Words> { ["by"] = Actors.Worded(ActorKind.Agent, Role, agent: who.Agent) }), null),
            RowState.Idle, null, clock.Now, null, [], new Evidence("said", clock.Now, shape == Shape.SaidAgent ? tier : null), [], shape, Class: @class);

    /// <summary>The steps in order, as of this reading: each done, the first not done the next (it needs the owner), the rest to come; each opens the screen that does it.</summary>
    IEnumerable<Row> Started()
    {
        var m = o.Machine();
        var now = clock.Now;
        var signedIn = accounts.List().Any(a => a.On && a.State is not (AccountState.SignedOut or AccountState.Off));
        bool[] done = [signedIn, m.Repositories.Count > 0, m.Repositories.Count > 0 && m.NotSetUp.Count == 0, m.Repositories.Count > 0 && m.Uncast.Count == 0, m.Asked];
        string[] opens = ["studio", "studio", m.NotSetUp.FirstOrDefault() is { } s ? $"repository/{s}" : "studio", m.Uncast.FirstOrDefault() is { } u ? $"repository/{u}" : "studio", "home"];
        var next = Array.IndexOf(done, false);
        return Steps.Select((step, i) => new Row($"start/{i + 1}", StartKind, 0, Text.Of(step), Text.Of(Whens[i]),
            done[i] ? RowState.Done : i == next ? RowState.NeedsYou : RowState.Todo, null, null, null, [], new Evidence("read", now, null), [], Shape.Line, Opens: opens[i]));
    }

    /// <summary>The desk's rows, the feed's build under its lock: the composer, the story and the steps as last read. The story only grows.</summary>
    List<Row> Rows()
    {
        var composer = new Row(Composer, "composer", 0, Text.Of(DeskWords.Composer), turning ? Text.Of(DeskWords.Answering) : null, turning ? RowState.Working : RowState.Idle,
            null, null, null, [], new Evidence("measured", begun, null), [], Shape.Form, Form: new FormSpec(new Act("say", new Words(DeskWords.ActSay), false), "words", new Words(DeskWords.FormWords), 3));
        return [composer, .. story, .. started];
    }

    Answer Now(string id) => new(feed.Find(id) ?? throw new KeyNotFoundException(id), null);

    static Answer Refuse(string key) => new(null, new Words(key));
}
