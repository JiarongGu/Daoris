using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Agents;

/// <summary>Every catalogue key the front desk emits; Words.json holds each in English and Chinese.</summary>
internal static class DeskWords
{
    public const string StartRepositoryWhen = "agents.desk.start.repository.when";
    public const string StartAccountWhen = "agents.desk.start.account.when";
    public const string StartRepository = "agents.desk.start.repository";
    public const string ActOpenFolder = "agents.desk.act.open-folder";
    public const string StartSetupWhen = "agents.desk.start.setup.when";
    public const string StartRolesWhen = "agents.desk.start.roles.when";
    public const string RefusedPayload = "agents.desk.refused.payload";
    public const string StartAskWhen = "agents.desk.start.ask.when";
    public const string RefusedOwner = "agents.desk.refused.owner";
    public const string RefusedStale = "agents.desk.refused.stale";
    public const string StartAccount = "agents.desk.start.account";
    public const string WaitsUntold = "agents.desk.waits.untold";
    public const string RefusedNone = "agents.desk.refused.none";
    public const string RefusedBusy = "agents.desk.refused.busy";
    public const string RefusedVerb = "agents.desk.refused.verb";
    public const string ActConfirm = "agents.desk.act.confirm";
    public const string ActDecline = "agents.desk.act.decline";
    public const string StartSetup = "agents.desk.start.setup";
    public const string StartRoles = "agents.desk.start.roles";
    public const string FormWords = "agents.desk.form.words";
    public const string WhoUntold = "agents.desk.who.untold";
    public const string Answering = "agents.desk.answering";
    public const string StartAsk = "agents.desk.start.ask";
    public const string Composer = "agents.desk.composer";
    public const string Declined = "agents.desk.declined";
    public const string ActSay = "agents.desk.act.say";
    public const string Working = "agents.desk.working";
    public const string Refused = "agents.desk.refused";
    public const string Failed = "agents.desk.failed";
    public const string Waits = "agents.desk.waits";
    public const string Stale = "agents.desk.stale";
    public const string Done = "agents.desk.done";
    public const string Who = "agents.desk.who";
}

/// <summary>What the host reads of the machine for *Get started*: the repositories, those that hold no declaration yet, those whose builder nobody was cast
/// as, and whether anything was asked. The desk reads the accounts itself.</summary>
public sealed record Machine(IReadOnlyList<string> Repositories, IReadOnlyList<string> NotSetUp, IReadOnlyList<string> Uncast, bool Asked);

/// <summary>An act the front desk proposes: what it is, what yes and no do, the place to look, what its target reads now (read again before yes: a proposal
/// whose target moved is stale), the act itself, run only on the owner's yes and as the actor that pressed it, and where there is one, the folder it is about,
/// opened for the owner by a press, since no row names it.</summary>
public sealed record DeskProposal(Text Title, Text Detail, string? Opens, Func<string> Target, Func<Actor, CancellationToken, Task> Perform, Action? OpenFolder = null);

/// <summary>A tool the front desk is served: each field a required string, and a call only turns them into a proposal (an ArgumentException's words go back to
/// the agent instead).</summary>
public sealed record DeskTool(string Name, string Description, IReadOnlyList<string> Fields, Func<IReadOnlyDictionary<string, string>, DeskProposal> Propose);

/// <summary>Who answers at the desk, as the casting's `desk` role holds it.</summary>
public sealed record DeskSeat(AgentId Agent, AccountId? Account, string? Model);

/// <summary>`Folder` is where the desk's agent runs (a folder of its own: its brief names no other); `Actors` mints the desk's actor; `Cast` the `desk` role's
/// holder, null where nobody is cast, and then the first ready account answers; `Record` is told who proposed and who answered each card the owner settles.</summary>
public sealed record DeskOptions(string Folder, IActors Actors, IReadOnlyList<DeskTool> Tools, Func<Machine> Machine, Func<DeskSeat?>? Cast = null, Action<string>? Record = null);

/// <summary>The front desk (`14-window-design.md` §2): the owner's conversation with one agent whose tools only propose. The conversation is an `Agent` actor of
/// its own (role `desk`, started by the owner), minted when it begins. A served tool's call becomes a proposal row (a decision card: what it is, what yes and no
/// do, who proposed it on which tier, acts `confirm` and `decline`); only a press by the owner settles it, and yes performs it as the actor that pressed, after its
/// target is read again. It also judges *Get started* (`start/1` to `start/5`: an account signed in, a repository, set up, its builder cast, an ask), the floor that
/// needs no model. The agent runs in its own default mode (`RunMode.Own`: none is set, whatever the `desk` role's row says, so it is never in the ask mode, where every
/// ask would be denied), whose review decides what it reads, and every permission ask that reaches the desk is denied
/// (`13-window.md`, slice 8, says why it is not the read-only mode); each turn says which tier ran. The conversation lives in this process.</summary>
public sealed class Desk : IRowSource, IDisposable
{
    public const string Composer = "composer/desk", RowKind = "desk", StartKind = "start", OpenFolder = "open-folder";
    static readonly string[] Steps = [DeskWords.StartAccount, DeskWords.StartRepository, DeskWords.StartSetup, DeskWords.StartRoles, DeskWords.StartAsk],
        Whens = [DeskWords.StartAccountWhen, DeskWords.StartRepositoryWhen, DeskWords.StartSetupWhen, DeskWords.StartRolesWhen, DeskWords.StartAskWhen];

    enum Standing { Open, Working, Done, Declined, Stale }

    /// <summary>A proposal as the desk holds it: by the desk's actor whose run made the call, and the tier its turn ran once the agent reports it.</summary>
    sealed class Pending(DeskProposal proposal, string target, string call, Actor by, string agent)
    {
        public readonly DeskProposal Proposal = proposal;
        public readonly string Target = target, Call = call, Agent = agent;
        public readonly Actor By = by;
        public string? Tier;
        public Standing State;
    }

    readonly Accounts accounts;
    readonly IAgents agents;
    readonly IClock clock;
    readonly DeskOptions o;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];
    readonly List<Row> story = [];
    readonly Dictionary<string, Pending> proposals = [];
    readonly List<string> heard = [];   // what came of the agent's proposals since its last turn, told with the owner's next words
    readonly CancellationTokenSource life = new();
    readonly DateTimeOffset begun;
    DeskSeat? seat;
    Actor? speaker;   // the conversation's actor, minted when it begins
    string? conversation, tier;   // the tier the turn running now ran, once the agent reports it
    bool turning;
    IReadOnlyList<Row> started;   // the steps as last read: read again on a refresh, never on each word the agent says
    int turnStart;

    public Desk(Accounts accounts, IAgents agents, IClock clock, DeskOptions options)
    {
        (this.accounts, this.agents, this.clock, o) = (accounts, agents, clock, options);
        begun = clock.Now;
        started = [.. Started()];
        accounts.Changed += () => _ = Task.Run(Refresh);   // never inside the writer's call
    }

    public string Kind => RowKind;

    public void Dispose() => life.Cancel();

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Publish();
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    /// <summary>Reads each open proposal's target again (one that moved is stale, and the agent hears so) and the steps, and sends what changed.</summary>
    public void Refresh()
    {
        lock (gate)
        {
            foreach (var p in proposals.Values.Where(p => p.State == Standing.Open && Moved(p))) Settle(p, Standing.Stale, "went stale, as what it is about moved");
            started = [.. Started()];
            Publish();
        }
    }

    /// <summary>A press is answered only where the channel it came through stood for the owner (`By`).</summary>
    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (press.By is not { Kind: ActorKind.Owner } by) return Refuse(DeskWords.RefusedOwner);
        Pending? p;
        lock (gate)
        {
            Publish();
            if (!known.TryGetValue(press.RowId, out var shown) || !shown.Row.Offers(press.Verb)) return Refuse(DeskWords.RefusedVerb);
            if (press.RowId == Composer) return Say(press, by);
            p = proposals[press.RowId];
            if (press.Verb == "decline") { Settle(p, Standing.Declined, "was declined by the owner", by); return Now(press.RowId); }
            if (press.Verb == "confirm" && Moved(p)) { Settle(p, Standing.Stale, "went stale, as what it is about moved"); return Refuse(DeskWords.RefusedStale); }
            if (press.Verb == "confirm") { p.State = Standing.Working; Publish(); }   // taken now, so a second yes finds nothing to confirm
        }
        if (press.Verb == OpenFolder)
        {
            p.Proposal.OpenFolder!();
            lock (gate) return Now(press.RowId);
        }
        try { await p.Proposal.Perform(by, ct); }
        catch (OperationCanceledException)
        {
            Reopen(p, "was confirmed by the owner, and its doing was interrupted before it was done; it waits on them again");
            throw;   // the press's own cancellation is its caller's
        }
        catch (Exception e)
        {
            Reopen(p, $"was confirmed by the owner and refused: {e.Message}");
            return new Answer(null, new Words(DeskWords.Refused, new Dictionary<string, string> { ["why"] = e.Message }));
        }
        lock (gate) { Settle(p, Standing.Done, "was confirmed by the owner and is done", by); return Now(press.RowId); }
    }

    void Reopen(Pending p, string heardAs)
    {
        lock (gate)
        {
            p.State = Standing.Open;
            heard.Add($"{p.Call} {heardAs}");
            Publish();
        }
    }

    Answer Say(Press press, Actor by)
    {
        var words = press.Payload is { ValueKind: JsonValueKind.Object } payload && payload.TryGetProperty("words", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString()?.Trim() : null;
        if (string.IsNullOrEmpty(words)) return Refuse(DeskWords.RefusedPayload);
        if (turning) return Refuse(DeskWords.RefusedBusy);
        var who = seat ?? Choose();
        if (who is null) return Refuse(DeskWords.RefusedNone);   // the first account is the Studio form's: no agent can propose it
        var actor = speaker ??= o.Actors.Mint(ActorKind.Agent, by, false, new ActorScope(Role: "desk", Agent: who.Agent.Value));
        (turning, tier, turnStart) = (true, null, story.Count);   // a new turn's rows carry no tier until this turn's is reported
        story.Add(Said(Shape.SaidOwner, Text.Written(words), null, "owner"));
        var told = string.Join('\n', heard.Select(h => $"Since your last turn: your proposal {h}."));
        heard.Clear();
        var prompt = (conversation is null ? Brief() + "\n\n" : "") + (told.Length > 0 ? told + "\n\n" : "") + words;
        Publish();
        _ = Task.Run(() => TurnAsync(who, actor, prompt));
        return Now(Composer);
    }

    /// <summary>One turn of the desk's agent: its words as they come, each message a row with the agent and the tier that ran; a turn that fails says so.</summary>
    async Task TurnAsync(DeskSeat who, Actor actor, string prompt)
    {
        Ended? end = null;
        try
        {
            var resume = conversation;
            var run = await agents.StartAsync(new StartRequest(who.Agent, resume is null ? who.Account : null, Directory.CreateDirectory(o.Folder).FullName, prompt,
                resume is null ? who.Model : null, null, resume, [.. o.Tools.Select(t => Serve(t, actor, who))], (_, _) => Task.FromResult(PermissionVerdict.Deny("the front desk proposes and changes nothing itself")), RunMode.Own), life.Token);
            lock (gate) (seat, conversation) = (who, run.Conversation.Length > 0 ? run.Conversation : resume);
            int? at = null;
            var message = new StringBuilder();
            try
            {
                await foreach (var fact in run.Facts.WithCancellation(life.Token))
                {
                    switch (fact)
                    {
                        case TierRan { Ran: { } ran }:
                            lock (gate)
                            {
                                // An agent reports the tier that ran as its turn ends: what this turn said and proposed is stamped with it, never with a tier asked for.
                                tier = ran;
                                for (var i = turnStart; i < story.Count; i++)
                                {
                                    if (proposals.TryGetValue(story[i].Id, out var p)) p.Tier = tier;
                                    if (story[i].Shape is Shape.SaidAgent or Shape.Card)
                                        story[i] = story[i] with { Evidence = story[i].Evidence with { Tier = tier }, Detail = story[i].Detail is { Words: { Key: DeskWords.WhoUntold } w } ? new Text(new Words(DeskWords.Who, w.Args, w.Parts), null) : story[i].Detail };
                                }
                                Publish();
                            }
                            break;
                        case Said s:
                            message.Append(s.Text);
                            lock (gate)
                            {
                                var row = Said(Shape.SaidAgent, Text.Written(message.ToString()), who, "turn");
                                if (at is { } i) story[i] = row with { Id = story[i].Id, Since = story[i].Since };
                                else { at = story.Count; story.Add(row); }
                                Publish();
                            }
                            break;
                        case MessageEnded: (at, message) = (null, new StringBuilder()); break;
                        case TurnEnded: await run.FinishAsync(); break;
                        case Ended e: end = e; break;
                    }
                }
            }
            finally { if (end is null) await run.CancelAsync(); }
            if (end is { Kind: not (EndKind.Done or EndKind.Cancelled) }) Failed(end.Raw ?? end.Kind.ToString());
        }
        catch (OperationCanceledException) when (life.IsCancellationRequested) { }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException) { Failed(e.Message); }
        finally { lock (gate) { turning = false; Publish(); } }
    }

    void Failed(string why)
    {
        lock (gate) story.Add(Said(Shape.SaidAgent, Text.Of(DeskWords.Failed, new Dictionary<string, string> { ["why"] = why }), seat, "failure"));
    }

    /// <summary>A tool served to one run: a call is that run's, so its proposal is by the actor the run was started for.</summary>
    Tool Serve(DeskTool tool, Actor by, DeskSeat who) => new(tool.Name, tool.Description, tool.Fields, (fields, _) =>
    {
        try
        {
            var proposal = tool.Propose(fields);
            lock (gate)
            {
                var id = $"desk/{story.Count + 1:D4}";
                proposals[id] = new Pending(proposal, proposal.Target(), $"{tool.Name} {JsonSerializer.Serialize(fields)}", by, who.Agent.Value);
                story.Add(new Row(id, RowKind, 0, proposal.Title, null, RowState.NeedsYou, null, clock.Now, null, [], new Evidence("said", clock.Now, null), [], Shape.Card));
                Publish();
            }
            return Task.FromResult("proposed to the owner as a card: nothing is done unless they confirm it, and you hear their answer with their next words");
        }
        catch (ArgumentException e) { return Task.FromResult("not proposed: " + e.Message); }
    });

    /// <summary>The agent of the casting's `desk` role, else the first agent with a ready account.</summary>
    DeskSeat? Choose() => o.Cast?.Invoke()
        ?? agents.Known.Select(a => accounts.Choose(a.Id, null) is { } account ? new DeskSeat(a.Id, account, null) : null).FirstOrDefault(s => s is not null);

    bool Moved(Pending p)
    {
        try { return p.Proposal.Target() != p.Target; }
        catch (Exception e) when (e is not OperationCanceledException) { return true; }   // a target that cannot be read is not the one proposed
    }

    /// <summary>A card settles; one the owner answered (`by`) is recorded with who proposed it and who answered.</summary>
    void Settle(Pending p, Standing state, string heardAs, Actor? by = null)
    {
        p.State = state;
        heard.Add($"{p.Call} {heardAs}");
        if (by is not null) o.Record?.Invoke($"desk: {p.Call} proposed by {p.By.Id} ({p.Agent} at the front desk), {(state == Standing.Done ? "confirmed" : "declined")} by the owner {by.Id}");
        Publish();
    }

    /// <summary>The machine as the agent reads it: what it has, with no folder named.</summary>
    string Brief()
    {
        var m = o.Machine();
        static string Listed(IEnumerable<string> names) => string.Join(", ", names.DefaultIfEmpty("none"));
        return "You are the front desk of Daoris, which runs AI coding agents for its owner on this machine. You help the owner add repositories and accounts, set a "
            + "repository up and change its settings by calling your tools: each call only shows the owner a card, and their yes alone performs it. Propose only what "
            + "they asked for. The first account is added in the Studio's form, never by you. Answer briefly, in the owner's language.\n"
            + $"Accounts: {Listed(accounts.List().Select(a => $"{a.Name} ({a.Agent.Value}, {a.State})"))}.\nRepositories: {Listed(m.Repositories)}.\n"
            + $"Not set up: {Listed(m.NotSetUp)}. Builder not cast: {Listed(m.Uncast)}. Asked anything yet: {(m.Asked ? "yes" : "no")}.";
    }

    Row Said(Shape shape, Text words, DeskSeat? who, string @class) =>
        new($"desk/{story.Count + 1:D4}", RowKind, 0, words, who is null ? null : new Text(new Words(tier is null ? DeskWords.WhoUntold : DeskWords.Who, null, new Dictionary<string, Words> { ["by"] = Actors.Worded(ActorKind.Agent, "desk", null, who.Agent.Value) }), null),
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

    /// <summary>A card as its proposal stands: open, being done, or settled to what came of it (an answer is Done, a stale one Off); its line names who proposed it
    /// and the tier that ran.</summary>
    Row Proposed(Row row, Pending p) => row with
    {
        Detail = p.State switch { Standing.Open => p.Proposal.Detail, Standing.Working => Text.Of(DeskWords.Working), Standing.Done => Text.Of(DeskWords.Done), Standing.Declined => Text.Of(DeskWords.Declined), _ => Text.Of(DeskWords.Stale) },
        State = p.State switch { Standing.Open => RowState.NeedsYou, Standing.Working => RowState.Working, Standing.Stale => RowState.Off, _ => RowState.Done },
        WaitsOn = p.Tier is { } ran ? Text.Of(DeskWords.Waits, new Dictionary<string, string> { ["agent"] = p.Agent, ["tier"] = ran }) : Text.Of(DeskWords.WaitsUntold, new Dictionary<string, string> { ["agent"] = p.Agent }),
        Opens = p.Proposal.Opens,
        Acts = p.State != Standing.Open ? [] : [new Act("confirm", new Words(DeskWords.ActConfirm), false), new Act("decline", new Words(DeskWords.ActDecline), false),
            .. p.Proposal.OpenFolder is null ? Array.Empty<Act>() : [new Act(OpenFolder, new Words(DeskWords.ActOpenFolder), false)]],
    };

    /// <summary>Sends each row that differs from the last sent, with a higher version; the story only grows.</summary>
    void Publish()
    {
        var composer = new Row(Composer, "composer", 0, Text.Of(DeskWords.Composer), turning ? Text.Of(DeskWords.Answering) : null, turning ? RowState.Working : RowState.Idle,
            null, null, null, [], new Evidence("measured", begun, null), [], Shape.Form, Form: new FormSpec(new Act("say", new Words(DeskWords.ActSay), false), "words", new Words(DeskWords.FormWords), 3));
        foreach (var fresh in story.Select(r => proposals.TryGetValue(r.Id, out var p) ? Proposed(r, p) : r).Concat(started).Prepend(composer))
        {
            var content = JsonSerializer.Serialize(fresh);
            if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) continue;
            var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : begun.ToUnixTimeMilliseconds();
            high[fresh.Id] = version;
            var row = fresh with { Version = version };
            known[row.Id] = (content, row);
            foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
        }
    }

    Answer Now(string id) => new(known[id].Row, null);

    static Answer Refuse(string key) => new(null, new Words(key));
}
