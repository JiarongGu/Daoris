using System.Text.Json;
using Daoris.Agents;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The front desk as this host composes it: its agent is the casting's `desk` role at the machine (else the first ready account), its tools propose the
/// window's own presses (a repository, an account, a sign-in, a set-up setting, a role cast), each performed on the owner's yes through the very verb or set-up
/// press the window uses, as the actor that pressed, and *Get started* reads the machine from the home, the set-up's declarations, the casting and Work's asks. A
/// tool refuses in words, to the agent, what yes would refuse, so a card never says other than what yes does; no card names a machine path. Its read tools answer
/// a set-up question (a repository's declaration and who holds each role there, the accounts) with no card and nothing changed.</summary>
static class DeskTools
{
    public static Desk Open(Home home, Units units, Verbs verbs, SetupRows setup, IClock clock, Action<string>? openFolder, Action<string> record)
    {
        var desk = new Casts(units.Work, new Places(OfRepo: _ => "machine"));   // the desk serves the whole machine
        var seats = new Casts(units.Work, new Places(OfRepo: repo => $"machine/{repo.Value}"));
        DeskSeat? Cast() => desk.Seat("desk", new RepoId("desk")).Holder?.Holder is { } c ? new DeskSeat(new AgentId(c.Agent), c.Account == "any" ? null : new AccountId(c.Account), c.Model) : null;
        Machine Read()
        {
            var repositories = home.Repositories().OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
            return new Machine([.. repositories.Select(r => r.Key)],
                [.. repositories.Where(r => !File.Exists(Path.Combine(r.Value, "daoris.json")) && !File.Exists(Path.Combine(r.Value, "daoris.lock"))).Select(r => r.Key)],
                [.. repositories.Where(r => seats.Seat("builder", new RepoId(r.Key)).Holder is null).Select(r => r.Key)], units.Work.Asked);
        }
        static Text Say(string key, params (string Name, string Value)[] args) => Text.Of(key, args.ToDictionary(a => a.Name, a => a.Value));
        static void Check(string? why) { if (why is not null) throw new ArgumentException(why); }
        Func<Actor, CancellationToken, Task> Verb(params string[] words) => (by, ct) => verbs.RunAsync(words[0], words[1..], by, ct);
        string Registered(IReadOnlyDictionary<string, string> f) => home.Repositories().ContainsKey(f["repository"]) ? f["repository"] : throw new ArgumentException($"no repository named {f["repository"]}");

        // `repo add`'s own checks, made before the card is: the name rule and the name free, a full path (a relative one would be read against the host's folder),
        // a git repository's root. The card names the folder by its own name alone and opens it by an act.
        DeskProposal Repository(string name, string path)
        {
            Check(Verbs.Misnamed(name, "a repository") ?? (Path.IsPathFullyQualified(path) ? null : "give the folder's full path, never one relative to somewhere"));
            var root = Path.GetFullPath(path);
            Check(Verbs.Unrooted(root) ?? (home.Repositories().ContainsKey(name) ? $"a repository named {name} is registered; give this one another name" : null));
            return new DeskProposal(Say("host.desk.repository", ("name", name), ("folder", Path.GetFileName(root.TrimEnd('\\', '/')))), Say("host.desk.repository.yes"), "studio",
                () => home.Repositories().TryGetValue(name, out var at) ? $"taken:{at}" : "free", Verb("repo", "add", name, root), openFolder is null ? null : () => openFolder(root));
        }

        // `account add`'s own checks: the name rule, the name free, and an agent the window signs in.
        DeskProposal Account(string agent, string name)
        {
            var signable = units.Fleet.Known.Where(a => !a.KeySigned).Select(a => a.Id.Value).ToList();
            Check(Verbs.Misnamed(name, "an account") ?? (signable.Contains(agent) ? null : $"{agent} is not an agent the window signs in; those are {string.Join(", ", signable)}")
                ?? (units.Accounts.List().Any(a => a.Name == name) ? $"an account named {name} exists" : null));
            return new DeskProposal(Say("host.desk.account", ("agent", agent), ("name", name)), Say("host.desk.account.yes"), "studio",
                () => units.Accounts.List().FirstOrDefault(a => a.Name == name) is { } taken ? $"taken:{taken.Agent.Value}" : "free", Verb("account", "add", agent, name));
        }

        // A set-up setting: the row the window sets, read again before yes; a pick is the id of one of the row's own options, as the window sends it.
        DeskProposal Setting(string repo, string key, string value, Text title)
        {
            var id = $"setup/{repo}/{key}";
            string Now() => setup.Shown(id) is { } row ? row.Form?.Initial ?? "" : "absent";
            if (setup.Shown(id) is not { } shown) throw new ArgumentException($"{repo} has no set-up setting {key}");
            var picked = shown.Form?.Pick is not null ? $"{id}/{value}" : value;
            if (shown.Form?.Pick is not null && !shown.Children.Contains(picked)) throw new ArgumentException($"{value} is not one of {key}'s choices: {string.Join(", ", shown.Children.Select(c => c[(id.Length + 1)..]))}");
            return new DeskProposal(title, Say("host.desk.setting.yes"), $"repository/{repo}", Now, async (by, ct) =>
            {
                var answer = await setup.PressAsync(new Daoris.Kernel.Rows.Press(id, "set", JsonSerializer.SerializeToElement(new { value = picked }), By: by), ct);
                if (answer.Refusal is { } refused) throw new Refusal(RowsText.Say(refused));
            });
        }

        var keys = string.Join(", ", Setup.Keys);
        var roles = string.Join(", ", CastRoles.All);
        DeskTool[] tools =
        [
            new("propose_repository", "Propose registering a git repository of this machine: a name (lower-case letters, digits, '.', '_', '-') and the full path of its root.", ["name", "path"],
                f => Repository(f["name"], f["path"])),
            new("propose_account", "Propose adding an account of an agent (claude-code or codex-acp) by a name; it is signed in afterwards.", ["agent", "name"],
                f => Account(f["agent"], f["name"])),
            new("propose_sign_in", "Propose signing an account in through its agent's own sign-in, by the account's name.", ["account"],
                // An account not added yet reads as signed out, so a sign-in proposed beside the account's own adding is not stale once that is done.
                f => new DeskProposal(Say("host.desk.sign-in", ("name", f["account"])), Say("host.desk.sign-in.yes"), "studio",
                    () => units.Accounts.List().FirstOrDefault(a => a.Name == f["account"]) is { State: not AccountState.SignedOut } a ? a.State.ToString() : "signed out",
                    async (_, _) =>   // started as the Studio's press starts it, answered at once: the install and each step are the account card's phases
                    {
                        var id = units.Accounts.List().FirstOrDefault(a => a.Name == f["account"])?.Id ?? throw new Refusal($"there is no account named {f["account"]}");
                        if (await units.AccountRows.StartSignInAsync(id) is { } busy) throw new Refusal(RowsText.Say(busy));
                    })),
            new("propose_setting", $"Propose a value for one of a repository's set-up settings, by its key: {keys}. A setting that offers choices takes one of them, and a refusal names them.", ["repository", "setting", "value"],
                f => Setup.Keys.Contains(f["setting"]) ? Setting(Registered(f), f["setting"], f["value"], Say("host.desk.setting", ("repository", f["repository"]), ("setting", f["setting"]), ("value", f["value"])))
                    : throw new ArgumentException($"there is no set-up setting {f["setting"]}; the settings are {keys}")),
            new("propose_cast", $"Propose who holds a role ({roles}) at a repository: an agent, with any of its accounts.", ["repository", "role", "agent"],
                f => CastRoles.All.Contains(f["role"]) ? Setting(Registered(f), $"cast/{f["role"]}", $"{f["agent"]}/any", SetupRows.Parted(Say("host.desk.cast", ("repository", f["repository"]), ("agent", f["agent"])), ("role", Wording.Role(f["role"]))))
                    : throw new ArgumentException($"there is no role {f["role"]}; the roles are {roles}")),
        ];
        // What a set-up question needs, read now and changed by nothing: what a repository's daoris.json declares, who holds each role at its place (the narrowest
        // row that covers it, with its account, model, effort and mode, and where it is cast), and each account's state. No machine path is said.
        string NameOf(string id) => units.Accounts.List().FirstOrDefault(a => a.Id.Value == id)?.Name ?? id;
        string Held(string role, RepoId repo) => seats.Seat(role, repo).Holder is { } seat
            ? $"{role}: {seat.Holder.Agent}, {(seat.Holder.Account == "any" ? "any account" : $"account {NameOf(seat.Holder.Account)}")}{(seat.Holder.Model is { } m ? $", model {m}" : "")}"
                + $"{(seat.Holder.Effort is { } e ? $", effort {e}" : "")}, mode {seat.Holder.Mode}, cast at {(seat.Place == "machine" ? "the machine" : seat.Place["machine/".Length..])}"
            : $"{role}: nobody";
        string SetUp(string name)
        {
            if (!home.Repositories().TryGetValue(name, out var main)) throw new ArgumentException($"no repository named {name}; those are {string.Join(", ", home.Repositories().Keys)}");
            var text = Declaration.Committed(main);   // what a landing runs: the declaration at the main checkout's committed head
            Declaration declared;
            try { declared = Declaration.Parse(text); }
            catch (JsonException e) { throw new ArgumentException($"{name}'s committed {Declaration.File} cannot be read ({e.Message}), so nothing it declares is known"); }
            return string.Join('\n', [(text is null ? $"{name} has no {Declaration.File} committed, so Daoris's defaults hold" : $"{name}, as its committed {Declaration.File} declares")
                + $": line {declared.Line}, push {(declared.Push ? "yes" : "no")}",
                $"gates: {(declared.Gates.Count == 0 ? "none" : string.Join("; ", declared.Gates.Select(g => $"{g.Name} ({g.Run})")))}",
                $"readers: {(declared.Readers is { Families.Count: > 0 } r ? string.Join(", ", r.Families) : "none")}",
                "Who holds each role here, as this machine's casting says:", .. CastRoles.All.Select(role => Held(role, new RepoId(name)))]);
        }
        static Task<string> Answer(Func<string> read) { try { return Task.FromResult(read()); } catch (ArgumentException e) { return Task.FromResult("not read: " + e.Message); } }
        Tool[] reads =
        [
            new("read_setup", $"Read how a repository is set up now, by its name: what its daoris.json declares (line, push, gates, readers) and who holds each role there ({roles}) with its account, model and mode. Changes nothing.",
                ["repository"], (f, _) => Answer(() => SetUp(f["repository"]))),
            new("read_accounts", "Read each account: its name, its agent and its state now. Changes nothing.", [],
                (_, _) => Answer(() => string.Join('\n', units.Accounts.List().Select(a => $"{a.Name}: {a.Agent.Value}, {a.State}").DefaultIfEmpty("no accounts")))),
        ];
        var front = new Desk(units.Accounts, units.Fleet, clock, new DeskOptions(home.Sub("desk"), units.Actors, tools, Read, Cast, record, reads));
        setup.Pressed += () => _ = Task.Run(front.Refresh);   // an Apply moves what Get started reads; never inside the set-up's press
        return front;
    }
}
