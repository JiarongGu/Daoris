using System.Text.Json;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The front desk as this host composes it: its agent is the casting's `desk` role at the machine (else the first ready account), its tools propose the
/// window's own presses (a repository, an account, a sign-in, a set-up setting, a role cast), each performed on the owner's yes through the very verb or set-up
/// press the window uses, as the owner, and *Get started* reads the machine from the home, the set-up's declarations, the casting and Work's asks.</summary>
static class DeskTools
{
    public static Desk Open(Home home, Units units, Verbs verbs, SetupRows setup, IClock clock)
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
        Func<Actor, CancellationToken, Task> Verb(params string[] words) => (by, ct) => verbs.RunAsync(words[0], words[1..], by, ct);
        string Repository(IReadOnlyDictionary<string, string> f) => home.Repositories().ContainsKey(f["repository"]) ? f["repository"] : throw new ArgumentException($"no repository named {f["repository"]}");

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

        DeskTool[] tools =
        [
            new("propose_repository", "Propose registering a git repository of this machine: a name (lower-case letters, digits, '.', '_', '-') and the folder of its root.", ["name", "path"],
                f => new DeskProposal(Say("host.desk.repository", ("name", f["name"]), ("path", f["path"])), Say("host.desk.repository.yes"), "studio",
                    () => home.Repositories().ContainsKey(f["name"]) ? "taken" : "free", Verb("repo", "add", f["name"], f["path"]))),
            new("propose_account", "Propose adding an account of an agent (claude-code or codex-acp) by a name; it is signed in afterwards.", ["agent", "name"],
                f => new DeskProposal(Say("host.desk.account", ("agent", f["agent"]), ("name", f["name"])), Say("host.desk.account.yes"), "studio",
                    () => units.Accounts.List().Any(a => a.Name == f["name"]) ? "taken" : "free", Verb("account", "add", f["agent"], f["name"]))),
            new("propose_sign_in", "Propose signing an account in through its agent's own sign-in, by the account's name.", ["account"],
                f => new DeskProposal(Say("host.desk.sign-in", ("name", f["account"])), Say("host.desk.sign-in.yes"), "studio",
                    () => units.Accounts.List().FirstOrDefault(a => a.Name == f["account"])?.State.ToString() ?? "none", Verb("account", "sign-in", f["account"]))),
            new("propose_setting", "Propose a value for one of a repository's set-up settings: delivery.line, delivery.push (yes or no), gates (one 'name: command' a line), delivery.readers.families, delivery.generated, doctrine (yes or no).", ["repository", "setting", "value"],
                f => Setting(Repository(f), f["setting"], f["value"], Say("host.desk.setting", ("repository", f["repository"]), ("setting", f["setting"]), ("value", f["value"])))),
            new("propose_cast", "Propose who holds a role (builder, reader or supervisor) at a repository: an agent, with any of its accounts.", ["repository", "role", "agent"],
                f => Setting(Repository(f), $"cast/{f["role"]}", $"{f["agent"]}/any", Say("host.desk.cast", ("repository", f["repository"]), ("role", f["role"]), ("agent", f["agent"])))),
        ];
        var front = new Desk(units.Accounts, units.Fleet, clock, new DeskOptions(home.Sub("desk"), units.Actors, tools, Read, Cast));
        setup.Pressed += () => _ = Task.Run(front.Refresh);   // an Apply moves what Get started reads; never inside the set-up's press
        return front;
    }
}
