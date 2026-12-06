using System.Text.Json;
using Daoris.Agents;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Lines;
using Daoris.Map;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The Daoris assistant as this host composes it (`17-assistant.md`): her conversation is a standing line of Lines, stood at each start under her stable id (the one her earlier build kept, else `assistant`), cast as the
/// casting's `assistant` row at the machine says; her asks go to the one ruler a line's do; and her tools are decided as her role (`configure`, `ask.part`; a change to the declaration also as a landing) and then act, each through the very writer
/// the window and the console use (`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the set-up rows' press), answering with what was done or
/// the writer's refusal. *Get started* reads the machine from the home, the set-up's declarations, the casting and Work's asks. Its read tools answer a set-up question
/// (a repository's declaration and who holds each role there, the accounts) with nothing changed.</summary>
static class AssistantTools
{
    /// <summary>What a tool tells the agent of a failure: the words of a refusal its own checks or a writer made, and nothing of any other (a path, a system message).</summary>
    internal static string Told(Exception e) => e is ArgumentException or Refusal or WorkRefusedException ? "not done: " + e.Message : "not done: the tool failed";

    /// <summary>What Apply did, each step by its name and outcome alone: a step's why can carry a path or a remote's address, so the agent is sent to the set-up page for it.</summary>
    internal static string Applied(string repo, IReadOnlyList<SetupStep> steps)
    {
        var told = string.Join("; ", steps.Select(s => $"{s.Name} {s.Outcome.ToString().ToLowerInvariant()}"));
        return steps.Any(s => s.Outcome == StepOutcome.Refused) ? $"apply of {repo} stopped, with what it did: {told}; the repository's set-up page says why" : $"done: {repo}'s plan is applied: {told}";
    }

    /// <summary>The assistant, and the task that stands her line (it ends once her first part opened, or at once where her line was stood before).</summary>
    public static (Assistant Assistant, Task Standing) Open(Home home, Units units, Verbs verbs, SetupRows setup, IClock clock, Action<string> log, CancellationToken life)
    {
        ISeats seats = new Seats(units.Work);
        var her = new SessionId("assistant");
        Assistant? front = null;
        Machine Read()
        {
            var repositories = home.Repositories().OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
            return new Machine([.. repositories.Select(r => r.Key)],
                [.. repositories.Where(r => !File.Exists(Path.Combine(r.Value, "daoris.json")) && !File.Exists(Path.Combine(r.Value, "daoris.lock"))).Select(r => r.Key)],
                [.. repositories.Where(r => seats.Of("builder", new RepoId(r.Key)) is null).Select(r => r.Key)], units.Work.Asked);
        }
        static void Check(string? why) { if (why is not null) throw new ArgumentException(why); }
        string Registered(IReadOnlyDictionary<string, string> f) => home.Repositories().ContainsKey(f["repository"]) ? f["repository"] : throw new ArgumentException($"no repository named {f["repository"]}");

        // A tool that acts: what it answers is its own sentence (done, or why not); what a writer or the call's own checks refuse is not done, in their words.
        static Tool Act(string name, string description, IReadOnlyList<Field> fields, Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<string>> run) => new(name, description, fields, async (f, ct) =>
        {
            try { return await run(f, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { return Told(e); }
        });

        // `repo add`'s own checks and the name free, with a full path (a relative one would be read against the host's folder).
        Task<string> Repository(string name, string path)
        {
            Check(Path.IsPathFullyQualified(path) ? null : "give the folder's full path, never one relative to somewhere");
            Check(home.Repositories().ContainsKey(name) ? $"a repository named {name} is registered; give this one another name" : null);
            verbs.AddRepository(name, path);
            verbs.Pressed();   // Settings' repositories, the composer's picks and *Get started* read the new repository, as after the verb
            return Task.FromResult($"done: repository {name} is registered");
        }

        // `account add`'s own checks, and an agent the window signs in.
        Task<string> Account(string agent)
        {
            var signable = units.Fleet.Known.Where(a => !a.KeySigned).Select(a => a.Id.Value).ToList();
            Check(signable.Contains(agent) ? null : $"{agent} is not an agent the window signs in; those are {string.Join(", ", signable)}");
            var added = units.Accounts.Find(verbs.AddAccount(agent, false))!;
            verbs.Pressed();
            return Task.FromResult($"done: account {added.Tag} is added; sign it in next");
        }

        // A set-up setting: the row the window sets, which changes the draft only; a pick is the id of one of the row's own options, as the window sends it.
        async Task<string> Setting(string repo, string key, string value, Actor by, CancellationToken ct)
        {
            var id = $"setup/{repo}/{key}";
            await setup.RefreshAsync(ct);   // a repository added a moment ago has its rows read now
            if (setup.Shown(id) is not { } shown) throw new ArgumentException($"{repo} has no set-up setting {key}");
            var picked = shown.Form?.Pick is not null ? $"{id}/{value}" : value;
            if (shown.Form?.Pick is not null && !shown.Children.Contains(picked)) throw new ArgumentException($"{value} is not one of {key}'s choices: {string.Join(", ", shown.Children.Select(c => c[(id.Length + 1)..]))}");
            var answer = await setup.PressAsync(new Daoris.Kernel.Rows.Press(id, "set", JsonSerializer.SerializeToElement(new { value = picked }), By: by), ct);
            if (answer.Refusal is { } refused) throw new Refusal(RowsText.Say(refused));
            return $"done: {key} of {repo} is {value} in its draft; nothing is written until apply_setup";
        }

        // Apply, as the window presses it: the plan as it reads now, under its own digest, which Delivery refuses to apply if the plan moved meanwhile. Each step is told as it came out.
        async Task<string> Apply(string repo, Actor by, CancellationToken ct)
        {
            var id = $"setup/{repo}/apply";
            await setup.RefreshAsync(ct);   // the plan as it reads now
            if (setup.Shown(id) is not { Acts.Count: > 0 } row) throw new ArgumentException($"{repo} has no plan ready to apply: nothing changes, or something stops it");
            var answer = await setup.PressAsync(new Daoris.Kernel.Rows.Press(id, "apply", null, row.Version, by), ct);
            if (answer.Refusal is { } refused) throw new Refusal(RowsText.Say(refused));
            return Applied(repo, setup.Applied(repo));
        }

        var keys = string.Join(", ", Setup.Keys);
        var roles = string.Join(", ", CastRoles.All);

        // The machine's configuration is changed only where the gate lets her (`configure`: a rule, or root's card the first time); the set-up's own presses decide for themselves (`SetupRows`), the
        // window's and hers alike. Root's own presses never ask.
        async Task<string> Configured(string name, IReadOnlyDictionary<string, string> f, Actor by, Func<Task<string>> run, CancellationToken ct) =>
            await Deciding.ActAsync(units.Work, Acts.Configure, null, $"{name} {string.Join(", ", f.Select(p => $"{p.Key}: {p.Value}"))}", null, false, by, ct) is { } why ? "not done: " + why : await run();

        // A rule's write by her asks for `grant` at the rule's place the first time, then is bound as hers (the answer never loosens a pattern act).
        async Task<string> Granted(string name, IReadOnlyDictionary<string, string> f, Actor by, Func<Task<string>> run, CancellationToken ct)
        {
            var repo = f["place"] == "machine" ? null : f["place"].Split('/') is ["machine", { Length: > 0 } named] ? named : throw new ArgumentException("a rule's place is the machine or machine/<repository>");
            return await Deciding.ActAsync(units.Work, Acts.Grant, repo, $"{name} {string.Join(", ", f.Select(p => $"{p.Key}: {p.Value}"))}", null, false, by, ct) is { } why ? "not done: " + why : await run();
        }

        // Her sessions that come of one ask of root's hang under one said, the words of that ask (root's latest on her line), written at the first open that passes and by root, who spoke them. A hand-back's turn opens under the said
        // already made: it comes of root's earlier ask. After a restart the said is written once more at the next open.
        var saids = new Dictionary<int, Lazy<Task<SaidId>>>();
        Lazy<Task<SaidId>> SaidOf((int Word, string Words) word)
        {
            lock (saids) return saids.TryGetValue(word.Word, out var made) ? made : saids[word.Word] = new(() => units.Work.SayAsync(word.Words, units.Actors.Root, CancellationToken.None));
        }
        async Task<string> OpenSession(IReadOnlyDictionary<string, string> f, Actor by, CancellationToken ct)
        {
            var (repo, title, brief) = (Registered(f), f["title"], f["brief"]);
            Check(string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(brief) ? "a session has a title and a brief" : null);
            var said = SaidOf(units.Lines.LastWord(her) ?? throw new ArgumentException("root has asked you nothing yet"));
            var ask = new PartAsk(new RepoId(repo), title, brief)
            {
                Said = said.IsValueCreated ? await said.Value : null, Saying = () => said.Value, From = new SessionId(by.Session),   // the said is written at the first open the gate lets pass
                Card = new ActAsk(Daoris.Access.Call.Part, new RepoId(repo), $"{Deciding.Who(by)} asks {repo} for a part: {title}", by.Agent ?? Assistant.Role, RoleAsk.Within, $"{repo}: {title}\n{brief}"),
            };
            var parted = await units.Work.PartAsync(ask, by, ct);
            if (parted.Session is not null) front!.Refresh();   // her stream lists it, and the sidebar nests it under her
            return parted.Session is { } opened ? $"asked part {opened.Value} of {repo}; it starts now, and when it ends a note wakes you"
                : parted.Answered is { } no ? $"not asked: {no.Outcome}: {no.Words}" : "not asked: denied by a rule";
        }

        // A rule through the console's own parser, as her actor: the gate bounds it (never looser than she is herself).
        static async Task<string> Tidy(Func<Task<string>> write)
        {
            try { return await write(); }
            catch (Daoris.Access.AccessRefusedException e) when (e.Reason == Daoris.Access.Refusal.Wider) { throw new Refusal($"that would loosen {e.Message} beyond what you may set yourself; root sets it"); }
            catch (Daoris.Access.AccessRefusedException e) { throw new Refusal(e.Message); }
        }
        static string[] Split(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // The tools as one part is served them: what they do is done as the actor of that part, and each waits on the door's token.
        Tool[] Served(Actor by)
        {
            return
            [
                Act("add_repository", "Register a git repository of this machine: a name (lower-case letters, digits, '.', '_', '-') and the full path of its root.", ["name", "path"], (f, ct) => Configured("add_repository", f, by, () => Repository(f["name"], f["path"]), ct)),
                Act("add_account", "Add an account of an agent (claude-code or codex-acp); it has no name, and you know it by its provider and number (Claude Code 1, Codex 1). It is signed in afterwards.", ["agent"], (f, ct) => Configured("add_account", f, by, () => Account(f["agent"]), ct)),
                Act("sign_in", "Start signing an account in through its agent's own sign-in, by its provider and number (Claude Code 1, Codex 1).", ["account"], (f, ct) => Configured("sign_in", f, by, async () =>   // started as the account's press starts it: each step is the account card's phase (an adapter not installed is said, not installed here)
                {
                    var id = units.Accounts.Find(f["account"])?.Id ?? throw new Refusal($"there is no account {f["account"]}");
                    if (await units.AccountRows.StartSignInAsync(id) is { } busy) throw new Refusal(RowsText.Say(busy));
                    return $"done: sign-in of {f["account"]} is started; root finishes it in the agent's own page";
                }, ct)),
                Act("set_setting", $"Set a value of one of a repository's set-up settings, by its key: {keys}. It changes the draft only, until apply_setup. A setting that offers choices takes one of them, and a refusal names them.", ["repository", "setting", "value"],
                    (f, ct) => Setup.Keys.Contains(f["setting"]) ? Setting(Registered(f), f["setting"], f["value"], by, ct) : throw new ArgumentException($"there is no set-up setting {f["setting"]}; the settings are {keys}")),
                Act("cast", $"Cast who holds a role ({roles}) at a repository: an agent, with any of its accounts. It changes the draft only, until apply_setup.", ["repository", "role", "agent"],
                    (f, ct) => CastRoles.All.Contains(f["role"]) ? Setting(Registered(f), $"cast/{f["role"]}", $"{f["agent"]}/any", by, ct) : throw new ArgumentException($"there is no role {f["role"]}; the roles are {roles}")),
                Act("apply_setup", "Apply a repository's set-up draft: its plan as it reads now is written, committed and cast.", ["repository"], (f, ct) => Apply(Registered(f), by, ct)),
                Act("open_session", "Ask a registered repository for work: open a session there by its name, a title and a brief (what is wanted and the context it needs). It answers at once; when it ends a note wakes you, and read_sessions tells how it ended.", ["repository", "title", "brief"], (f, ct) => OpenSession(f, by, ct)),
                Act("set_rule", $"Write a rule of the gate as the console's `policy set` does, never leaving a role looser than you are yourself: a role (or *), an act (land, ask.part, configure, run:<pattern>, ...), a place (machine, or machine/<repository>), an effect (allow, deny, root, ask:<role>) and, for a landing, its paths separated by spaces (else empty).", ["role", "act", "place", "effect", "paths"],
                    (f, ct) => Granted("set_rule", f, by, () => Tidy(() => verbs.SetPolicyAsync(["--role", f["role"], f["act"], f["place"], f["effect"], .. Split(f["paths"])], by, ct, granted: true)), ct)),
                Act("remove_rule", "Remove a rule of the gate as the console's `policy remove` does, never leaving a role looser than you are yourself: its role, act (as in set_rule), place and its paths separated by spaces (else empty).", ["role", "act", "place", "paths"],
                    (f, ct) => Granted("remove_rule", f, by, () => Tidy(() => verbs.RemovePolicyAsync(["--role", f["role"], f["act"], f["place"], .. Split(f["paths"])], by, ct, granted: true)), ct)),
            ];
        }
        // What a set-up question needs, read now and changed by nothing: what a repository's daoris.json declares, who holds each role at its place (the narrowest
        // row that covers it, with its account, model, effort and mode, and where it is cast), and each account's state. No machine path is said.
        string NameOf(string id) => units.Accounts.List().FirstOrDefault(a => a.Id.Value == id)?.Tag ?? id;
        string Held(string role, RepoId repo) => seats.Of(role, repo) is { } seat
            ? $"{role}: {seat.Agent}, {(seat.Account == "any" ? "any account" : $"account {NameOf(seat.Account)}")}{(seat.Model is { } m ? $", model {m}" : "")}"
                + $"{(seat.Effort is { } e ? $", effort {e}" : "")}, mode {seat.Mode}, cast at {(seat.Place == "machine" ? "the machine" : seat.Place["machine/".Length..])}"
            : $"{role}: nobody";
        string SetUp(string name)
        {
            if (!home.Repositories().TryGetValue(name, out var main)) throw new ArgumentException($"no repository named {name}; those are {string.Join(", ", home.Repositories().Keys)}");
            var text = Declaration.Committed(main);   // what a landing runs: the declaration at the main checkout's committed head
            Declaration declared;
            try { declared = Declaration.Parse(text); }
            catch (Exception e) when (e is JsonException or DeclarationRefused) { throw new ArgumentException($"{name}'s committed {Declaration.File} cannot be read ({e.Message}), so nothing it declares is known"); }
            return string.Join('\n', [(text is null ? $"{name} has no {Declaration.File} committed, so Daoris's defaults hold" : $"{name}, as its committed {Declaration.File} declares")
                + $": line {declared.Line}, push {(declared.Push ? "yes" : "no")}",
                $"checks: {(declared.Checks.Count == 0 ? "none" : string.Join("; ", declared.Checks.Select(c => c.Run is { } run ? $"{c.Name} ({run})" : $"{c.Name} (read by the role {c.Role})")))}",
                "Who holds each role here, as this machine's casting says:", .. CastRoles.All.Select(role => Held(role, new RepoId(name)))]);
        }
        static async Task<string> AnswerAsync(Func<Task<string>> read) { try { return await read(); } catch (ArgumentException e) { return "not read: " + e.Message; } }
        static Task<string> Answer(Func<string> read) { try { return Task.FromResult(read()); } catch (ArgumentException e) { return Task.FromResult("not read: " + e.Message); } }
        // How a part stands: the ledger's exit first (landed, or its reason, scrubbed of machine paths), a reply of its request only while it is open.
        string Scrubbed(string text) => home.Repositories().Values.Append(home.Sub("copies")).Aggregate(text, (said, root) => Daoris.Copies.CopyPaths.Scrubbed(said, root));   // a repository, the copies and the user's home read as relative or `~`
        // How a session of hers ended, as Lines reads it from Work's exit (its words scrubbed of machine paths): what the word told her line, her next turn and read_sessions are made of; null while it runs.
        Ending? EndingOf((SessionId Part, string Repo, string Title, DateTimeOffset Opened) p) => units.Lines.EndOf(p.Part) is not { } end ? null : new Ending(new Handout(p.Part.Value, p.Repo, CastRoles.Builder, p.Title),
            end.Kind, end.Line, end.Tip, end.Cause?.Authored is { } cause ? Text.Written(Scrubbed(cause)) : end.Cause, end.Closing is { } closing ? Scrubbed(closing) : null);
        string Standing((SessionId Part, string Repo, string Title, DateTimeOffset Opened) p, bool open) =>
            EndingOf(p) is { } end ? HandBacks.Said(end) : open && units.Work.ReplyOf(p.Part) is { } reply ? $"{reply.Outcome}: {Scrubbed(reply.Words)}" : "running";
        Tool[] Reads(Actor by) =>
        [
            new("read_setup", $"Read how a repository is set up now, by its name: what its daoris.json declares (line, push, checks) and who holds each role there ({roles}) with its account, model and mode. Changes nothing.",
                ["repository"], (f, _) => Answer(() => SetUp(f["repository"]))),
            new("read_dependencies", "Read what a registered repository uses and what uses it, by its name: each dependency with its rung (pinned, declared, resolved, inferred), the evidence of both halves (file, line, commit), whether it is stale, what the repository consumes that nothing provides, and what was read of it (the readers that ran, the files they could not read and the file types none understands). A repository not yet read says so. Changes nothing.",
                ["repository"], (f, ct) => AnswerAsync(() => units.Map.ReportAsync(new RepoId(Registered(f)), ct))),
            new("read_sessions", "Read the sessions you opened: each with its repository and title, running or ended, and the reply of its request once it ended (what landed, or why it was given up). Changes nothing.", [], (_, _) => Answer(() =>
            {
                var running = units.Work.Open().Select(o => o.Session).ToHashSet();
                return string.Join('\n', units.Work.PartsOf(new SessionId(by.Session)).Select(p => $"{p.Part.Value} of {p.Repo}, {p.Title}: " + Standing(p, running.Contains(p.Part))).DefaultIfEmpty("you opened no sessions"));
            })),
            new("read_accounts", "Read each account: its kind and number, its agent and its state now. Changes nothing.", [],
                (_, _) => Answer(() => string.Join('\n', units.Accounts.List().Select(a => $"{a.Tag}: {a.Agent.Value}, {a.State}").DefaultIfEmpty("no accounts")))),
        ];
        var folder = Directory.CreateDirectory(home.Sub("assistant")).FullName;   // where her agent runs: a folder of its own

        Action refresh = () => _ = Task.Run(() => front!.Refresh());   // never inside the caller's press or write
        Action poke = () => front!.Poke();   // her line moved: the assistant reads what follows root's speaking, once
        IReadOnlyList<(SessionId Part, string Repo, string Title, DateTimeOffset Opened)> Opened() => units.Work.PartsOf(her);
        front = new Assistant(her.Value, units.Accounts, clock, new AssistantOptions(Read,
            () => { var said = units.Work.WordsOfSessions(); return [.. Opened().Select(p => new Handout(p.Part.Value, p.Repo, CastRoles.Builder, p.Title, said.GetValueOrDefault(p.Part.Value)?.Said, p.Opened))]; },
            wanted => [.. Opened().Where(p => wanted(p.Part.Value)).Select(EndingOf).OfType<Ending>()],   // only those the assistant asks about are read to the end
            (key, words, ct) => units.Lines.TellAsync(her, key, words, ct))
            {
                Spoken = () => units.Lines.LastWord(her) is not null, Fresh = !units.Lines.Knows(her.Value), Log = log,
                Disposed = () => { setup.Pressed -= refresh; units.Work.Exited -= refresh; units.Lines.Moved -= poke; },
            });
        // Her conversation is a standing line: stood now (a line stood before goes on where it was), the casting's `assistant` row at the machine its cast, her served tools and her brief its own.
        var standing = units.Lines.StandAsync(new StandingLine(her.Value, Assistant.TitleKey, Assistant.Role, folder, by => [.. Served(by), .. Reads(by)], front.Brief), life);
        setup.Pressed += refresh;   // an Apply moves what Get started reads
        units.Work.Exited += refresh;   // the ledger wrote a session's exit: her line is told
        units.Lines.Moved += poke;
        _ = Task.Run(front.Refresh);   // an ending that waited before this start is told now
        return (front, standing);
    }
}
