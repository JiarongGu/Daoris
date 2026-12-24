using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Acp;

/// <summary>What one call or line of the conversation does: the lines to send, the reports to publish, and why the run is lost if it is.</summary>
public sealed record Step(ImmutableArray<string> Send, ImmutableArray<Report> Publish, string? Lost = null)
{
    /// <summary>It is lost because the program will not run the cast as it was asked.</summary>
    public bool Unsuited { get; init; }
    /// <summary>What the program said to a change of effort.</summary>
    public EffortAnswer? Effort { get; init; }
}

/// <summary>One agent over ACP (Agent Client Protocol, version 1), its session and the turn in it. It opens one new session with the cast's model and effort,
/// each set only to a value the session offers for it and kept only once a reply shows it. A turn is one session/prompt; its reply ends it. The program reports its
/// own actions as they run. Some wait for a permission request. An MCP tool of the doors' server is already decided through the runtime's door, so its echo
/// here is passed over. What a program does otherwise than the protocol is its <see cref="AcpDialect"/>.</summary>
sealed partial class AcpSession(RunStart start, AcpDialect dialect, string tree, object[] servers)
{
    enum Ask { Initialize, Session, Mode, Model, Setting, Effort, Prompt, Context }

    /// <summary>One thing the session is set to, and the names of its option (<see cref="AcpOptions"/>).</summary>
    sealed class Setting(string what, string? wanted, string[] names)
    {
        public string What => what;
        public string? Wanted => wanted;
        public string[] Names => names;
        public bool Sent;
    }

    /// <summary>What was told of a call so far. An update brings only what is new, and a program can show a call before its model has written the input.</summary>
    sealed class Call
    {
        public string? Kind { get; private set; }
        public string? Tool { get; private set; }
        public string? Title { get; private set; }
        public JsonElement Input { get; private set; }
        public JsonElement Locations { get; private set; }
        public JsonElement Content { get; private set; }

        public void Learn(JsonElement told, AcpDialect dialect)
        {
            (Kind, Tool, Title) = (dialect.Kind(told) ?? Kind, dialect.Tool(told) ?? Tool, told.Said("title") ?? Title);
            if (told.Has("rawInput")) Input = told.Field("rawInput");
            if (told.Has("locations")) Locations = told.Field("locations");
            // Its words can take the place of the change it showed, which is still what it does.
            if (told.Has("content") && (Changes(told.Field("content")).Any() || !Changes(Content).Any())) Content = told.Field("content");
        }
    }

    sealed class Prompting(int number, long prompt)
    {
        public int Number { get; } = number;
        public long Prompt { get; } = prompt;
        public bool Ran, Interrupted;
        public readonly StringBuilder Said = new(), Thinking = new();
        public readonly Dictionary<string, Call> Calls = [];
        public readonly Dictionary<ActId, (JsonElement Id, string Once, string? Reject)> Waiting = [];
        public readonly Dictionary<string, ActId> Tools = [];
        public readonly HashSet<string> Done = [], Doors = [];
        // The message its words are of, where the program gives each an id.
        public string? Message;
        // Keep a session reading ahead of any default window on the model card.
        public Fill? Reading;
    }

    /// <summary>The mode the session must be in and stay in, since a promise about its acts rests on it. None for the program's own.</summary>
    public string? Mode { get; init; }
    /// <summary>The one model the program runs, where it offers no choice of any.</summary>
    public string? Fixed { get; init; }
    /// <summary>What the session is given of the setup its person and project already have.</summary>
    public AcpSetup Setup { get; init; } = AcpSetup.Nothing;

    // Each offered door under every name this program could call it by.
    readonly HashSet<string> names = [.. WireNames.Of(start.Doors.Keys).Keys.SelectMany(name => dialect.Joins.Select(form =>
        form.Replace("{server}", DoorServer.Name, StringComparison.Ordinal).Replace("{tool}", name, StringComparison.Ordinal)))];
    readonly Setting asksModel = new("model", start.Cast.Model, AcpOptions.Models), asksEffort = new("effort", start.Cast.Effort, AcpOptions.Efforts);
    Setting? mode;
    Setting AsksMode => mode ??= new("mode", Mode, AcpOptions.Modes);
    readonly Dictionary<long, Ask> asked = [];
    readonly List<string> send = [];
    readonly List<Report> publish = [];
    string? lost, session, model, effort, seed = start.Plain;
    // The model that answered by the program's own word, until the session is put on another. The one it is on can be a choice, such as `default`.
    string? answering;
    string? Answers => answering ?? model;
    bool configured, opened, unsuited;
    // ACP takes a picture in a prompt only from an agent that says so when it opens.
    bool pictures;
    // The first turn waits until the doors' tools can be called. A prompt sent before that is answered without them.
    readonly HashSet<string> starting = [.. servers.Select(s => JsonSerializer.SerializeToElement(s).Name("name"))];
    // What the session last said can be set. Its efforts are its model's, so those from before a change of model say nothing of the new one.
    JsonElement options, modes;
    bool outdated;
    // Where the session was on its model by itself, before a level was set.
    Tier? own;
    string? putting;
    EffortAnswer? effortAnswer;
    // The models listed beside the options, and the one the session is on by that list where no option says it.
    Model[] listed = [];
    string? named;
    // The protocol counts what a session has cost, and a turn is told its own part.
    decimal spent, billed;
    string? currency;
    long next = 1;
    Prompting? turn;
    // The last request for what fills the session, and the turn it was made in.
    (long Id, int Turn) weighing;
    // A count from before the model first answered holds only what the program put there itself.
    bool answered;

    public Step Open()
    {
        Request(Ask.Initialize, "initialize", AcpExchange.Hello);
        return Flush();
    }

    /// <summary>The session stands and only the word that its tools can be called is missing, which this program never gives by itself.</summary>
    public bool AwaitsTools => configured && !opened && starting.Count > 0 && !dialect.TellsServers;

    /// <summary>The tools were asked for, or nobody waits for that any longer.</summary>
    public Step Serve()
    {
        starting.Clear();
        Opened();
        return Flush();
    }

    public Step Turn(int number, Entry input)
    {
        if (turn != null || session == null) throw new InvalidOperationException("a turn is already open");
        var text = input.AfterPlain(seed);
        seed = null;
        turn = new(number, next);
        object[] prompt = [new { type = "text", text }, .. (pictures ? input.Images ?? [] : []).Where(i => !i.Bytes.IsEmpty)
            .Select(object (Image i) => new { type = "image", mimeType = i.Type, data = Convert.ToBase64String(i.Bytes.Span) })];
        Request(Ask.Prompt, "session/prompt", new { sessionId = session, prompt });
        return Flush();
    }

    /// <summary>What the session last said it is at, and whether it has levels at all.</summary>
    public string? Effort => effort;
    public bool HasEfforts => AcpOptions.Find(options, AcpOptions.Efforts) is not null;

    /// <summary>The level to ask for, for none the model's own. No level where nothing told what that is, and a refusal where the session does not have the one wanted.</summary>
    public (string? To, string? Refused) EffortFor(string? wanted)
    {
        if (AcpOptions.Find(options, AcpOptions.Efforts) is not { } option)
            return (null, wanted is null ? null : $"{dialect.Provider} offers no choice of effort, and {wanted} was asked for");
        var to = wanted ?? (own is { } first && first.Model == model ? first.Effort : listed.FirstOrDefault(m => m.Name == model)?.DefaultEffort);
        if (outdated || to == effort || AcpOptions.Values(option).Contains(to)) return (to, null);
        return (null, wanted is null ? null : $"{dialect.Provider} does not offer the effort {wanted}");
    }

    public Step PutEffort(string? level)
    {
        if (level is null || AcpOptions.Find(options, AcpOptions.Efforts) is not { } option) lost = $"{dialect.Provider} cannot be put back to the effort it had";
        else
        {
            putting = level;
            Request(Ask.Effort, "session/set_config_option", new { sessionId = session, configId = option.Name("id"), value = level });
        }
        return Flush();
    }

    /// <summary>ACP's cancel is a notification; the prompt's reply still ends the turn, `cancelled`.</summary>
    public Step Interrupt(int? number)
    {
        if (turn is { Interrupted: false } open && (number == null || number == open.Number))
        {
            open.Interrupted = true;
            send.Add(JsonSerializer.Serialize(JsonRpc.Notice("session/cancel", new { sessionId = session })));
            CancelRequests(open);
        }
        return Flush();
    }

    void CancelRequests(Prompting open)
    {
        foreach (var (act, request) in open.Waiting)
        {
            open.Done.Add(act.Id);
            Reply(request.Id, null);
        }
        open.Waiting.Clear();
    }

    public bool Running(ActId act) => act.Run == start.Run && turn is { Interrupted: false } && act.Turn == turn.Number;

    public Step Door(ActProposed proposal)
    {
        Evidence();
        publish.Add(proposal);
        return Flush();
    }

    public Step Read(string line)
    {
        if (AcpExchange.Frame(line) is not { } frame)
        {
            publish.Add(new Malformed(line));
            return Flush();
        }
        try
        {
            if (frame.Optional("method") is { } method)
            {
                if (frame.Has("id")) Asked(frame.GetProperty("id"), method, frame.Field("params"));
                else if (method == "session/update") Update(frame.GetProperty("params"));
                else if (dialect.Server(method, frame.Field("params")) is { } server) Serving(server);
                else if (dialect.AsksContext(method, frame.Field("params")) is { } context) Weigh(context, frame.Field("params"));
            }
            else Replied(frame);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            if (!configured) lost ??= $"{dialect.Provider}'s opening was not understood: {e.Message}";
            else if (turn != null && !asked.ContainsKey(turn.Prompt)) lost ??= $"invalid {dialect.Provider} prompt reply: {e.Message}";
            else publish.Add(new Malformed(line));
        }
        return Flush();
    }

    void Replied(JsonElement frame)
    {
        var key = frame.GetProperty("id");
        if (key.ValueKind == JsonValueKind.String && frame.TryGetProperty("result", out var extra)
            && !frame.Has("error") && dialect.OwnReply(key.GetString()!, extra)) return;
        var id = key.GetInt64();
        if (!asked.Remove(id, out var ask)) throw new JsonException("a reply to nothing asked");
        if (ask == Ask.Context)
        {
            if (id == weighing.Id && dialect.Context(frame.Field("result")) is { } context) Weighed(context);
            return;
        }
        if (frame.Has("error"))
        {
            var error = frame.GetProperty("error");
            var why = error.Field("message").GetString() ?? error.GetRawText();
            if (ask == Ask.Prompt && dialect.Limit(error) is { } limit)
            {
                publish.Add(limit);
                End(new TurnEnded(turn!.Number, "limited"), default);
            }
            // Only a missing sign-in says who can help.
            else if (ask == Ask.Effort)
                effortAnswer = AcpExchange.Failed(frame, JsonRpc.UnknownMethod) ? new() { Unknown = true } : new() { Refused = $"{dialect.Provider} refused the effort {putting}: {why}" };
            else if (ask == Ask.Prompt) End(TurnEnded.ProviderFailure(turn!.Number, why, AcpExchange.NeedsSignIn(frame) ? Outage.Lasting : null), default);
            else lost = $"{dialect.Provider} refused {ask}: {why}";
            return;
        }
        var result = frame.GetProperty("result");
        switch (ask)
        {
            case Ask.Initialize:
                if (!AcpExchange.Speaks(result)) lost = $"{dialect.Provider} speaks another ACP version";
                else
                {
                    pictures = result.Field("agentCapabilities").Field("promptCapabilities").Field("image").ValueKind == JsonValueKind.True;
                    var kinds = result.Field("agentCapabilities").Field("mcpCapabilities");
                    handed = [.. Setup.Servers.Where(s => s["type"] is not { } kind || kinds.Flag(kind.ToString()))];
                    object[] all = [.. servers, .. handed];
                    Request(Ask.Session, "session/new", Setup.Meta is { } beside ? new { cwd = start.Folder, mcpServers = all, _meta = beside }
                        : new { cwd = start.Folder, mcpServers = all });
                }
                break;
            case Ask.Session:
                session = result.Name("sessionId");
                (options, modes, listed) = (result.Field("configOptions"), result.Field("modes"), AcpOptions.Listed(result.Field("models"), dialect));
                if (AcpOptions.Find(options, AcpOptions.Models) is null) named = result.Field("models").Said("currentModelId");
                if (Mode is null || AcpOptions.Find(options, AcpOptions.Modes) is not null) Configure();
                else Enter(Mode);
                break;
            case Ask.Mode: Configure(); break;
            // The reply is empty where the model was taken, and an error where it was not.
            case Ask.Model:
                named = asksModel.Wanted;
                Configure();
                break;
            case Ask.Setting:
                (options, outdated) = (result.GetProperty("configOptions"), false);
                Configure();
                break;
            // The whole list comes back, and the level in it is the one the next prompt runs at.
            case Ask.Effort when result.Field("configOptions").ValueKind == JsonValueKind.Array:
                Changed(result, "config_option_update");
                effortAnswer = new(effort);
                break;
            case Ask.Effort: lost = $"{dialect.Provider} did not say at what effort it runs"; break;
            case Ask.Prompt: End(null, result); break;
        }
    }

    // A helper's session can answer under its own id.
    void Weigh(string method, JsonElement given)
    {
        if (turn == null || given.Optional("sessionId") != session) return;
        answered = true;
        weighing = (next, turn.Number);
        Request(Ask.Context, method, new { sessionId = session });
    }

    // The runtime still takes the parts of a turn that has just ended. Those of an earlier one would stand for the turn now open.
    void Weighed(ContextFacts context)
    {
        if (turn != null && turn.Number != weighing.Turn) return;
        var reading = new Fill(weighing.Turn, context.Tokens, context.Window, context.Model) { Categories = context.Parts };
        turn?.Reading = reading;
        if (turn is not { Ran: false }) publish.Add(reading);
    }

    // A program can offer its modes on their own, beside the options or without any.
    void Enter(string wanted)
    {
        if (modes.Optional("currentModeId") == wanted) Configure();
        else if (AcpOptions.Items(modes.Field("availableModes")).All(m => m.Optional("id") != wanted)) Refuse($"{dialect.Provider} does not offer the mode {wanted}");
        else Request(Ask.Mode, "session/set_mode", new { sessionId = session, modeId = wanted });
    }

    // The mode first, since it can bring settings with it, then the model, since the efforts a session offers are its model's, then the effort.
    // Each reply shows what the session now runs.
    void Configure()
    {
        foreach (var setting in (Setting[])[AsksMode, asksModel, asksEffort])
        {
            if (setting == asksEffort && !setting.Sent && !outdated) own = Shown;
            if (setting.Wanted is not { } wanted) continue;
            var option = AcpOptions.Find(options, setting.Names);
            // Without an option for it, the list beside the options has the models, and a request of its own sets one.
            var beside = option is null && setting == asksModel && listed.Length > 0;
            var current = option is null && setting == asksModel ? named : option?.Said("currentValue");
            var offers = beside ? listed.Select(m => m.Name) : AcpOptions.Values(option);
            var shown = setting.Sent || (setting == asksModel ? !dialect.Suggests : setting == AsksMode || !outdated);
            // A program can also be on a model it does not list.
            if (wanted == current && (shown || !outdated && !offers.Contains(wanted))) continue;
            if (setting.Sent) Refuse($"{dialect.Provider} did not take the {setting.What} {wanted}{(current is null ? "" : $" and kept {current}")}");
            else if (option is null && !beside)
            {
                if (setting == AsksMode || setting == asksModel && wanted == Fixed) continue;
                Refuse($"{dialect.Provider} offers no choice of {setting.What}, and {wanted} was asked for");
            }
            else if (!outdated && !offers.Contains(wanted)) Refuse($"{dialect.Provider} does not offer the {setting.What} {wanted}");
            else
            {
                setting.Sent = true;
                if (option is { } offered) Request(Ask.Setting, "session/set_config_option", new { sessionId = session, configId = offered.Name("id"), value = wanted });
                else
                {
                    outdated = true;
                    Request(Ask.Model, "session/set_model", new { sessionId = session, modelId = wanted });
                }
            }
            return;
        }
        Observe();
        configured = true;
        Opened();
    }

    void Observe()
    {
        var before = model;
        (model, effort) = Shown;
        if (model != before) answering = null;
    }

    Tier Shown => new(AcpOptions.Find(options, AcpOptions.Models)?.Said("currentValue") ?? named,
        outdated ? null : AcpOptions.Find(options, AcpOptions.Efforts)?.Said("currentValue"));

    // The effort was set for the model the session is on. One that answered under a name the program also offers is another, and nothing says at what effort.
    string? EffortOf(string? ran) => ran == model
        || ran == answering && !AcpOptions.Values(AcpOptions.Find(options, AcpOptions.Models)).Concat(listed.Select(m => m.Name)).Contains(ran) ? effort : null;

    void Refuse(string why) => (lost, unsuited) = (why, true);

    void Serving(ServerState server)
    {
        if (!starting.Contains(server.Name))
        {
            told[server.Name] = server;
            Opened();
            return;
        }
        if (server.Failure is { } why) lost = $"{dialect.Provider} could not start the {server.Name} server: {why}";
        else if (server.Ready)
        {
            starting.Remove(server.Name);
            Opened();
        }
    }

    void Opened()
    {
        if (!configured || opened || starting.Count > 0 || Joining || lost != null) return;
        opened = true;
        publish.Add(new Ready(null, tree) { Expects = new(model, effort), Brought = [.. Setup.Found.Select(Became)] });
    }

    // The servers of the person's and project's own setup start beside the session. One that fails is told and ends nothing.
    ImmutableArray<JsonObject> handed = [];
    readonly Dictionary<string, ServerState> told = [];
    bool joined;

    /// <summary>Only servers of that setup are still starting, and the first turn waits a while for them.</summary>
    public bool Joining => configured && !opened && starting.Count == 0 && !joined && lost is null && dialect.TellsServers
        && handed.Any(s => told.GetValueOrDefault(s["name"]!.ToString()) is not ({ Ready: true } or { Failure: not null }));

    /// <summary>They had their time.</summary>
    public Step Join()
    {
        joined = true;
        Opened();
        return Flush();
    }

    Brought Became(Brought brought)
    {
        if (brought is not { Part: SetupPart.Mcp, State: BroughtState.Here }) return brought;
        bool Named(JsonObject server) => server["name"]!.ToString() == brought.Name;
        if (Setup.Servers.Any(Named) && !handed.Any(Named)) return brought with { State = BroughtState.Unsupported };
        return told.GetValueOrDefault(brought.Name) switch
        {
            { Failure: { } why } => brought with { State = BroughtState.Failed, Detail = why },
            { Ready: true } => brought,
            null when !dialect.TellsServers || !handed.Any(Named) => brought,
            _ => brought with { Detail = "starting" },
        };
    }

    void Asked(JsonElement id, string method, JsonElement p)
    {
        if (method != AcpExchange.Leave || turn is not { Interrupted: false } || p.Optional("sessionId") != session)
        {
            send.Add(AcpExchange.Declined(id, method));
            return;
        }
        var call = p.GetProperty("toolCall");
        var tool = call.Name("toolCallId");
        var options = p.GetProperty("options").EnumerateArray().ToArray();
        string? Kind(string kind) => options.FirstOrDefault(o => o.Optional("kind") == kind) is { ValueKind: JsonValueKind.Object } o ? o.Name("optionId") : null;
        var reject = Kind("reject_once");
        if (Kind("allow_once") is not { } once)
        {
            Reply(id, reject);
            return;
        }
        if (OfDoor(call, tool))
        {
            Reply(id, once);
            return;
        }
        if (turn.Tools.ContainsKey(tool)) { Reply(id, reject); return; }
        Propose(tool, true);
        turn.Waiting.Add(turn.Tools[tool], (id, once, reject));
    }

    public Step Decide(ActId act, bool allow)
    {
        if (turn != null && turn.Waiting.Remove(act, out var request))
        {
            if (!allow) turn.Done.Add(act.Id);
            Reply(request.Id, allow ? request.Once : request.Reject);
        }
        return Flush();
    }

    void Reply(JsonElement id, string? choice) => send.Add(AcpExchange.Chosen(id, choice));

    void Update(JsonElement p)
    {
        if (p.Optional("sessionId") != session) return;
        var update = p.GetProperty("update");
        var kind = update.Name("sessionUpdate");
        if (kind is "current_mode_update" or "config_option_update") Changed(update, kind);
        if (turn == null) return;
        switch (kind)
        {
            case "agent_message_chunk" when update.GetProperty("content").Name("type") == "text":
                var part = update.GetProperty("content").Text("text");
                Begin(update);
                Think();
                Evidence();
                turn.Said.Append(part);
                publish.Add(new Partial(turn.Number, part));
                break;
            case "agent_thought_chunk" when update.GetProperty("content").Name("type") == "text":
                var thought = update.GetProperty("content").Text("text");
                Begin(update);
                Say();
                Evidence();
                turn.Thinking.Append(thought);
                break;
            case "tool_call" or "tool_call_update":
                var tool = update.Name("toolCallId");
                if (OfDoor(update, tool) || update.Optional("status") is not ("completed" or "failed") || !turn.Done.Add(tool)) break;
                if (!turn.Tools.ContainsKey(tool)) Propose(tool, false);
                publish.Add(new ActDone(turn.Tools[tool], Output(update)) { Failed = update.Optional("status") == "failed" });
                break;
            case "usage_update":
                if (update.Field("cost") is { ValueKind: JsonValueKind.Object } cost && cost.Field("amount") is { ValueKind: JsonValueKind.Number } amount
                    && amount.TryGetDecimal(out var total)) (spent, currency) = (total, cost.Said("currency"));
                // Better evidence than the turn had is published with its next sign of life, and what was measured for another name is not this one's.
                if (dialect.Answering(update) is { } now && now != Answers) (answering, turn.Reading, turn.Ran) = (now, null, false);
                if (Answers != null && update.ReadCount("size") is > 0 and <= int.MaxValue and var size)
                {
                    turn.Reading = new Fill(turn.Number, update.ReadCount("used"), (int)size, Answers);
                    if (turn.Ran) publish.Add(turn.Reading);
                }
                break;
            case "plan":
                Evidence();
                publish.Add(new Progress(turn.Number, [.. update.GetProperty("entries").EnumerateArray()
                    .Select(e => new PlanStep(e.Text("content"), e.Optional("status")))]));
                break;
        }
    }

    // The program or its agent can change a setting. One that leaves the mode a promise rests on ends the run, before its next act.
    void Changed(JsonElement update, string kind)
    {
        var told = update.Field("configOptions");
        if (told.ValueKind == JsonValueKind.Array) (options, outdated) = (told, false);
        if (!configured) return;
        var now = kind == "current_mode_update" ? update.Optional("currentModeId") : AcpOptions.Find(told, AcpOptions.Modes)?.Said("currentValue");
        if (Mode is not null && now is not null && now != Mode) lost ??= $"{dialect.Provider} left the mode {Mode} for {now}";
        if (told.ValueKind != JsonValueKind.Array) return;
        var ran = (model, effort);
        Observe();
        if (turn != null && ran != (model, effort)) turn.Ran = false;
    }

    // Only an offered door is decided through MCP. Every word of a call comes through here, and later ones may omit its name or its kind.
    bool OfDoor(JsonElement told, string tool)
    {
        if (turn!.Doors.Contains(tool)) return true;
        // What was said before a call stands before it.
        Say();
        Think();
        if (turn.Tools.ContainsKey(tool)) return false;
        if (!turn.Calls.TryGetValue(tool, out var call)) turn.Calls.Add(tool, call = new());
        call.Learn(told, dialect);
        return dialect.Called(told, call.Kind, call.Tool) is { } name && names.Contains(name) && turn.Doors.Add(tool);
    }

    // It is told with all that was learned of it until it waits, or until it is done where it asked nobody.
    void Propose(string tool, bool waiting)
    {
        turn!.Calls.Remove(tool, out var call);
        var (of, does) = call!.Kind switch
        {
            "read" => (ActClass.Read, Deed.Read),
            "search" => (ActClass.Read, Deed.Search),
            "edit" => (ActClass.Write, Deed.Edit),
            "delete" => (ActClass.Write, Deed.Delete),
            "move" => (ActClass.Write, Deed.Move),
            "execute" => (ActClass.Run, Deed.Run),
            "fetch" => (ActClass.Fetch, Deed.Fetch),
            _ => (ActClass.Other, Deed.Other),
        };
        var (raw, title, name) = (call.Input, call.Title, call.Tool);
        var command = of == ActClass.Run ? raw.Said("command") : null;
        var input = command ?? (raw.ValueKind == JsonValueKind.Object ? raw.GetRawText() : title ?? "");
        var act = new ActId(start.Run, turn.Number, tool);
        var files = Touched(call.Locations, call.Content);
        turn.Tools.Add(tool, act);
        Evidence();
        publish.Add(new ActProposed(act, of, null, input)
        {
            NeedsDecision = waiting, Files = files,
            About = new(does, does switch
            {
                Deed.Run => command ?? title,
                Deed.Search => raw.Said("pattern", "query") ?? title,
                Deed.Fetch => raw.Said("url", "query") ?? title,
                _ => files.Length == 0 ? title : null,
            })
            {
                Tool = name, Service = name is not null && dialect.Service(name, handed.Select(s => s["name"]!.ToString()).Concat(told.Keys)), Note = raw.Said("description"),
                Within = does == Deed.Search ? raw.Said("path") : null,
            },
        });
    }

    static IEnumerable<JsonElement> Changes(JsonElement content) => AcpOptions.Items(content).Where(c => c.Said("type") == "diff" && c.Said("path") is not null);

    // ACP names the files a tool touches, and shows a change as the text before and after.
    static FileLocation[] Touched(JsonElement locations, JsonElement content)
    {
        List<FileLocation> files = [.. AcpOptions.Items(locations).Select(l => new FileLocation(l.Name("path"),
            l.Field("line") is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : null))];
        foreach (var diff in Changes(content))
        {
            var path = diff.Said("path")!;
            var at = files.FindIndex(f => f.Path == path);
            var file = (at < 0 ? new(path) : files[at]) with { Patch = Patches.Between(diff.Said("oldText"), diff.Said("newText") ?? "") };
            if (at < 0) files.Add(file);
            else files[at] = file;
        }
        return [.. files];
    }

    static string Output(JsonElement update)
    {
        var parts = update.Field("content") is { ValueKind: JsonValueKind.Array } content
            ? content.EnumerateArray().Where(c => c.Optional("type") == "content" && c.GetProperty("content").Optional("type") == "text")
                .Select(c => Unwrapped(c.GetProperty("content").Text("text"))).ToArray() : [];
        return parts.Length > 0 ? string.Join('\n', parts) : update.Field("rawOutput") switch
        {
            { ValueKind: JsonValueKind.String } words => words.GetString()!,
            { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => "",
            var raw => raw.GetRawText(),
        };
    }

    // Content is Markdown, so a program can put a tool's plain words in one block. The block is not what the tool said.
    static string Unwrapped(string text) => Block.Match(text) is { Success: true } block && block.Groups["text"].Value is var inside
        && !("\n" + inside).Contains("\n" + block.Groups["fence"].Value, StringComparison.Ordinal) ? inside : text;

    [GeneratedRegex(@"\A(?<fence>`{3,})[^`\n]*\n(?:(?<text>.*)\n)?\k<fence>\s*\z", RegexOptions.Singleline)] private static partial Regex Block { get; }

    void End(TurnEnded? failure, JsonElement result)
    {
        var n = turn!.Number;
        Say();
        Think();
        if (failure == null)
        {
            var facts = dialect.Facts(result);
            var ran = facts.Model ?? Answers;
            if (!turn.Ran || ran != Answers) publish.Add(new Ran(n, dialect.Provider, null, ran, EffortOf(ran)));
            var reading = turn.Reading?.Model == ran ? turn.Reading : null;
            if (!turn.Ran && reading != null) publish.Add(reading);
            var cost = currency is not null && spent > billed ? new ReportedCost((spent - billed).ToString(CultureInfo.InvariantCulture), currency) : null;
            billed = spent;
            if (facts is not { Input: null, Output: null } || cost is not null) publish.Add(new Usage(n, facts.Input, facts.Output) { Cost = cost });
            answered |= facts is not { Input: null, Output: null };
            var fill = answered ? facts.Fill : null;
            // The parts can be one answer behind the prompt's own count.
            var behind = reading?.Categories != null && reading.Tokens != fill;
            if (ran != null && (reading?.Tokens == null || behind) && (reading == null || fill != null)
                && (reading?.Window ?? listed.FirstOrDefault(m => m.Name == ran)?.Window) is > 0 and var window)
                publish.Add(new Fill(n, fill, window, ran));
            failure = result.Name("stopReason") switch
            {
                "end_turn" => new TurnEnded(n, "yielded"),
                "cancelled" when turn.Interrupted => new TurnEnded(n, "interrupted"),
                var other => TurnEnded.ProviderFailure(n, other),
            };
        }
        CancelRequests(turn);
        turn = null;
        publish.Add(failure);
    }

    void Evidence()
    {
        if (turn is not { Ran: false } open) return;
        open.Ran = true;
        publish.Add(new Ran(open.Number, dialect.Provider, null, Answers, EffortOf(Answers)));
        if (open.Reading is { } reading && reading.Model == Answers) publish.Add(reading);
    }

    // A new id ends the message before it, even where only a call stood between them that is told elsewhere.
    void Begin(JsonElement update)
    {
        if (update.Said("messageId") is not { } message || message == turn!.Message) return;
        Say();
        Think();
        turn.Message = message;
    }

    void Say()
    {
        if (turn!.Said.Length == 0) return;
        publish.Add(new Text(turn.Number, turn.Said.ToString()));
        turn.Said.Clear();
    }

    void Think()
    {
        if (turn!.Thinking.Length == 0) return;
        publish.Add(new Thought(turn.Number, turn.Thinking.ToString()));
        turn.Thinking.Clear();
    }

    void Request(Ask ask, string method, object @params)
    {
        var id = next++;
        asked.Add(id, ask);
        send.Add(AcpExchange.Request(id, method, @params));
    }

    Step Flush()
    {
        var step = new Step([.. send], [.. publish], lost) { Unsuited = unsuited, Effort = effortAnswer };
        effortAnswer = null;
        send.Clear();
        publish.Clear();
        return step;
    }
}
