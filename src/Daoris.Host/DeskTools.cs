using System.Text.Json;
using Daoris.Agents;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Lines;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The Daoris assistant as this host composes it (`17-assistant.md`): its agent, account, model and mode are the casting's `assistant` row at the machine (else the
/// first ready account, in its own mode), its asks go to the one ruler a builder's do, at the repository its file paths name (else the machine), and its tools are decided as her role (`configure`, `ask.part`; a change to the declaration also as a landing) and then act, each through the very writer
/// the window and the console use (`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the set-up rows' press), answering with what was done or
/// the writer's refusal. *Get started* reads the machine from the home, the set-up's declarations, the casting and Work's asks. Its read tools answer a set-up question
/// (a repository's declaration and who holds each role there, the accounts) with nothing changed.</summary>
static class DeskTools
{
    /// <summary>What a tool tells the agent of a failure: the words of a refusal its own checks or a writer made, and nothing of any other (a path, a system message).</summary>
    internal static string Told(Exception e) => e is ArgumentException or Refusal or WorkRefusedException ? "not done: " + e.Message : "not done: the tool failed";

    /// <summary>What Apply did, each step by its name and outcome alone: a step's why can carry a path or a remote's address, so the agent is sent to the set-up page for it.</summary>
    internal static string Applied(string repo, IReadOnlyList<SetupStep> steps)
    {
        var told = string.Join("; ", steps.Select(s => $"{s.Name} {s.Outcome.ToString().ToLowerInvariant()}"));
        return steps.Any(s => s.Outcome == StepOutcome.Refused) ? $"apply of {repo} stopped, with what it did: {told}; the repository's set-up page says why" : $"done: {repo}'s plan is applied: {told}";
    }

    public static Desk Open(Home home, Units units, Verbs verbs, SetupRows setup, IClock clock, Action<string> log)
    {
        ISeats machine = new Seats(units.Work, _ => "machine");   // the assistant is cast at the machine, outside every repository
        ISeats seats = new Seats(units.Work, repo => $"machine/{repo.Value}");
        Seat? Cast() => machine.Of(Desk.Role, new RepoId(Desk.Role));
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
            verbs.Pressed();   // the Studio's list, the composer's picks and *Get started* read the new repository, as after the verb
            return Task.FromResult($"done: repository {name} is registered");
        }

        // `account add`'s own checks, and an agent the window signs in.
        Task<string> Account(string agent, string name)
        {
            var signable = units.Fleet.Known.Where(a => !a.KeySigned).Select(a => a.Id.Value).ToList();
            Check(signable.Contains(agent) ? null : $"{agent} is not an agent the window signs in; those are {string.Join(", ", signable)}");
            verbs.AddAccount(agent, name, false);
            verbs.Pressed();
            return Task.FromResult($"done: account {name} of {agent} is added; sign it in next");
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

        // Configuration is changed only where the gate lets her: a rule of her role at the place, or the owner's card the first time (`configure`; once, always, or no). Root's own presses never ask.
        // What her tool writes into the declaration (`daoris.json`, `daoris.lock`), whose commands Delivery runs, is also a landing of those files at the repository's place: the starting rules put it to the owner.
        async Task<string> Configured(string name, string? repo, IReadOnlyDictionary<string, string> f, DeskTurn turn, Actor by, Func<Task<string>> run, CancellationToken ct, string? plan = null, bool declares = false)
        {
            var what = $"{name} {string.Join(", ", f.Select(p => $"{p.Key}: {p.Value}"))}" + (plan is null ? "" : "\n" + plan);
            var (at, id) = (repo ?? "the machine", repo is null ? null : new RepoId(repo));
            var acted = await units.Work.ActAsync(new ActAsk(Acts.Configure, id, $"The Daoris assistant asks to change configuration at {at}: {name}", turn.Agent, RoleAsk.Within, what), by, ct);
            if (acted.Outcome == Outcome.Pass && declares)
                acted = await units.Work.ActAsync(new ActAsk(Daoris.Access.Call.Land, id, $"The Daoris assistant asks to change what {at} declares: {name}", turn.Agent, RoleAsk.Within, what) { Paths = [Declaration.File, "daoris.lock"] }, by, ct);
            return acted.Outcome == Outcome.Pass ? await run() : acted.Answered is { } no ? $"not done: {no.Outcome}: {no.Words}" : "not done: denied by a rule";
        }
        // The plan an apply would write, as the window shows it: each change, said in English for the card.
        async Task<string?> PlanOf(string repo, CancellationToken ct)
        {
            await setup.RefreshAsync(ct);
            static string Plain(Text t) => t.Words is { } w ? RowsText.Say(w) : t.Authored ?? "";
            return setup.Shown($"setup/{repo}/apply") is { } row ? string.Join('\n', row.Children.Select(c => setup.Shown(c)).OfType<Row>().Select(r => Plain(r.Title))) : null;
        }

        // Her sessions as one turn opens them hang under one said, the owner's words of that turn, written at the first open and by root.
        async Task<string> OpenSession(IReadOnlyDictionary<string, string> f, Lazy<Task<SaidId>> said, DeskTurn turn, Actor by, CancellationToken ct)
        {
            var (repo, title, brief) = (Registered(f), f["title"], f["brief"]);
            Check(string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(brief) ? "a session has a title and a brief" : null);
            var ask = new PartAsk(new RepoId(repo), title, brief)
            {
                Said = said.IsValueCreated ? await said.Value : null, Saying = () => said.Value, From = new SessionId(by.Session),   // the turn's said is written at the first open the gate lets pass
                Put = resolver => units.Work.PutAsync(new ActAsk(Daoris.Access.Call.Part, new RepoId(repo), $"The Daoris assistant asks {repo} for a part: {title}", turn.Agent, RoleAsk.Within, $"{repo}: {title}\n{brief}"), resolver, by, ct),
            };
            var parted = await units.Work.PartAsync(ask, by, ct);
            return parted.Session is { } session ? $"asked part {session.Value} of {repo}; it starts now, and you read how it ended with read_sessions"
                : parted.Answered is { } no ? $"not asked: {no.Outcome}: {no.Words}" : "not asked: denied by a rule";
        }

        // A rule through the console's own parser, as her actor: the gate bounds it (never looser than she is herself).
        static async Task<string> Tidy(Func<Task<string>> write)
        {
            try { return await write(); }
            catch (Daoris.Access.AccessRefusedException e) when (e.Reason == Daoris.Access.Refusal.Wider) { throw new Refusal($"that would leave {e.Message} looser than you are allowed yourself"); }
            catch (Daoris.Access.AccessRefusedException e) { throw new Refusal(e.Message); }
        }
        static string[] Split(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // The tools as one run is served them: what they do is done as the actor of that run, and each waits on the door's token.
        Tool[] Served(Actor by, DeskTurn turn)
        {
            var said = new Lazy<Task<SaidId>>(() => units.Work.SayAsync(turn.Words, turn.By, CancellationToken.None));
            return
            [
                Act("add_repository", "Register a git repository of this machine: a name (lower-case letters, digits, '.', '_', '-') and the full path of its root.", ["name", "path"], (f, ct) => Configured("add_repository", null, f, turn, by, () => Repository(f["name"], f["path"]), ct)),
                Act("add_account", "Add an account of an agent (claude-code or codex-acp) by a name; it is signed in afterwards.", ["agent", "name"], (f, ct) => Configured("add_account", null, f, turn, by, () => Account(f["agent"], f["name"]), ct)),
                Act("sign_in", "Start signing an account in through its agent's own sign-in, by the account's name.", ["account"], (f, ct) => Configured("sign_in", null, f, turn, by, async () =>   // started as the Studio's press starts it: the install and each step are the account card's phases
                {
                    var id = units.Accounts.List().FirstOrDefault(a => a.Name == f["account"])?.Id ?? throw new Refusal($"there is no account named {f["account"]}");
                    if (await units.AccountRows.StartSignInAsync(id) is { } busy) throw new Refusal(RowsText.Say(busy));
                    return $"done: sign-in of {f["account"]} is started; the owner finishes it in the agent's own page";
                }, ct)),
                Act("set_setting", $"Set a value of one of a repository's set-up settings, by its key: {keys}. It changes the draft only, until apply_setup. A setting that offers choices takes one of them, and a refusal names them.", ["repository", "setting", "value"],
                    (f, ct) => Setup.Keys.Contains(f["setting"]) ? Configured("set_setting", Registered(f), f, turn, by, () => Setting(Registered(f), f["setting"], f["value"], by, ct), ct, null, f["setting"] == "checks") : throw new ArgumentException($"there is no set-up setting {f["setting"]}; the settings are {keys}")),
                Act("cast", $"Cast who holds a role ({roles}) at a repository: an agent, with any of its accounts. It changes the draft only, until apply_setup.", ["repository", "role", "agent"],
                    (f, ct) => CastRoles.All.Contains(f["role"]) ? Configured("cast", Registered(f), f, turn, by, () => Setting(Registered(f), $"cast/{f["role"]}", $"{f["agent"]}/any", by, ct), ct) : throw new ArgumentException($"there is no role {f["role"]}; the roles are {roles}")),
                Act("apply_setup", "Apply a repository's set-up draft: its plan as it reads now is written, committed and cast.", ["repository"], async (f, ct) => await Configured("apply_setup", Registered(f), f, turn, by, () => Apply(Registered(f), by, ct), ct, await PlanOf(Registered(f), ct), true)),
                Act("open_session", "Ask a registered repository for work: open a session there by its name, a title and a brief (what is wanted and the context it needs). It answers at once; read how it ended later with read_sessions.", ["repository", "title", "brief"], (f, ct) => OpenSession(f, said, turn, by, ct)),
                Act("set_rule", $"Write a rule of the gate as the console's `policy set` does, never leaving a role looser than you are yourself: a role (or *), an act (land, ask.part, configure, run:<pattern>, ...), a place (machine, or machine/<repository>), an effect (allow, deny, owner, ask:<role>) and, for a landing, its paths separated by spaces (else empty).", ["role", "act", "place", "effect", "paths"],
                    (f, _) => Tidy(() => verbs.SetPolicyAsync(["--role", f["role"], f["act"], f["place"], f["effect"], .. Split(f["paths"])], by, CancellationToken.None))),
                Act("remove_rule", "Remove a rule of the gate as the console's `policy remove` does, never leaving a role looser than you are yourself: its role, act (as in set_rule), place and its paths separated by spaces (else empty).", ["role", "act", "place", "paths"],
                    (f, _) => Tidy(() => verbs.RemovePolicyAsync(["--role", f["role"], f["act"], f["place"], .. Split(f["paths"])], by, CancellationToken.None))),
            ];
        }
        // What a set-up question needs, read now and changed by nothing: what a repository's daoris.json declares, who holds each role at its place (the narrowest
        // row that covers it, with its account, model, effort and mode, and where it is cast), and each account's state. No machine path is said.
        string NameOf(string id) => units.Accounts.List().FirstOrDefault(a => a.Id.Value == id)?.Name ?? id;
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
        static Task<string> Answer(Func<string> read) { try { return Task.FromResult(read()); } catch (ArgumentException e) { return Task.FromResult("not read: " + e.Message); } }
        // How a part stands: the ledger's exit first (landed, or its reason, scrubbed of machine paths), a reply of its request only while it is open.
        string Standing(SessionId part, bool open)
        {
            var (exited, landed, reason) = units.Work.ExitOf(part);
            string Scrubbed(string text) => home.Repositories().Values.Aggregate(text, (said, root) => Daoris.Copies.CopyPaths.Scrubbed(said, root));
            if (exited) return landed is not null ? $"landed as {landed}" : reason is null ? "finished with nothing to land" : "given up: " + Scrubbed(reason);
            return open && units.Work.ReplyOf(part) is { } reply ? $"{reply.Outcome}: {Scrubbed(reply.Words)}" : "running";
        }
        Tool[] Reads(Actor by) =>
        [
            new("read_setup", $"Read how a repository is set up now, by its name: what its daoris.json declares (line, push, checks) and who holds each role there ({roles}) with its account, model and mode. Changes nothing.",
                ["repository"], (f, _) => Answer(() => SetUp(f["repository"]))),
            new("read_sessions", "Read the sessions you opened: each with its repository and title, running or ended, and the reply of its request once it ended (what landed, or why it was given up). Changes nothing.", [], (_, _) => Answer(() =>
            {
                var running = units.Work.Open().Select(o => o.Session).ToHashSet();
                return string.Join('\n', units.Work.PartsOf(new SessionId(by.Session)).Select(p => $"{p.Part.Value} of {p.Repo}, {p.Title}: " + Standing(p.Part, running.Contains(p.Part))).DefaultIfEmpty("you opened no sessions"));
            })),
            new("read_accounts", "Read each account: its name, its agent and its state now. Changes nothing.", [],
                (_, _) => Answer(() => string.Join('\n', units.Accounts.List().Select(a => $"{a.Name}: {a.Agent.Value}, {a.State}").DefaultIfEmpty("no accounts")))),
        ];
        var folder = home.Sub("desk");
        var front = new Desk(units.Accounts, units.Fleet, clock, new DeskOptions(folder, units.Actors, (by, turn) => [.. Served(by, turn), .. Reads(by)], Read, Cast,
            (ask, by, who, ct) => RoleAsk.PermitAsync(units.Work, RoleAsk.Within, Desk.Role, RoleAsk.At(home.Repositories()), folder, who.Agent, ask, by, ct)) { State = home.Sub("desk-state"), Taken = id => units.Work.WordsOfSessions().ContainsKey(id), Log = log });
        setup.Pressed += () => _ = Task.Run(front.Refresh);   // an Apply moves what Get started reads; never inside the set-up's press
        return front;
    }
}
