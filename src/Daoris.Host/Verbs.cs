using System.Text.RegularExpressions;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Lines;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Host;

/// <summary>What the owner's verified presses do: each verb over the composed units, on the owner's channel. A verb that writes facts
/// asks for a look when it is done; one that is refused says why.</summary>
sealed class Verbs(Home home, Units units, Action look)
{
    static readonly Regex Name = new("^[a-z0-9][a-z0-9._-]*$");
    static readonly Daoris.Work.Channel Owner = new(Door.OwnerKey, LinesOptions.Owner);

    public async Task<string> RunAsync(string verb, string[] args, CancellationToken ct)
    {
        try
        {
            var text = (verb, args) switch
            {
                ("rows", _) => await RowsText.OfAsync(units.Sources, args.FirstOrDefault(), ct),
                ("repo", ["add", var name, var path]) => AddRepository(name, path),
                ("account", ["add", var agent, var name]) => AddAccount(agent, name),
                ("account", ["sign-in", var account]) => await SignInAsync(account, ct),
                ("ask", [var repo, var words]) => await AskAsync(repo, words, ct),
                ("answer", [var question, var yesNo, var words]) => await AnswerAsync(question, yesNo, words, ct),
                ("say", [var line, var words]) => await Done(units.Lines.SayAsync(new LineId(line), words, Level.Ordinary, LinesOptions.Owner, ct), "said"),
                ("stop", [var line, var why]) => await Done(units.Lines.StopAsync(new LineId(line), why, ct), "stopped"),
                ("hand-over", [var line, var agent]) => await Done(units.Lines.HandOverAsync(new LineId(line), new AgentId(agent), LinesOptions.Owner, ct), "handed over"),
                ("policy", ["propose", .. var rows]) when rows.Length > 0 => await ProposeAsync(rows, ct),
                ("policy", ["accept", var id, var digest]) => await Done(units.Work.AcceptAsync(id, digest, Owner, ct), "accepted"),
                _ => throw new Refusal($"not a verb of the host: {verb} {string.Join(' ', args)}; the verbs are repo add, account add|sign-in, ask, answer, say, stop, hand-over, rows, policy propose|accept"),
            };
            if (verb != "rows") look();
            return text;
        }
        catch (WorkRefusedException e) { throw new Refusal(e.Message); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException or Daoris.Copies.CopyRefusedException) { throw new Refusal(e.Message); }
    }

    static async Task<string> Done(Task task, string said)
    {
        await task;
        return said;
    }

    string AddRepository(string name, string path)
    {
        if (!Name.IsMatch(name)) throw new Refusal($"'{name}' is not a repository name (lower-case letters, digits, '.', '_' and '-')");
        var root = Path.GetFullPath(path);
        if (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git"))) throw new Refusal($"{root} is not the root of a git repository");
        home.AddRepository(name, root);
        return $"repository {name} at {root}";
    }

    string AddAccount(string agent, string name)
    {
        if (!Name.IsMatch(name)) throw new Refusal($"'{name}' is not an account name (lower-case letters, digits, '.', '_' and '-')");
        if (units.Accounts.List().Any(a => a.Name == name)) throw new Refusal($"an account named {name} exists");
        return units.Accounts.Add(new AgentId(agent), name, home.Sub($"agents/homes/{name}")).Value;
    }

    async Task<string> SignInAsync(string account, CancellationToken ct)
    {
        var found = units.Accounts.List().FirstOrDefault(a => a.Name == account || a.Id.Value == account) ?? throw new Refusal($"no account {account}");
        // The agent's own authentication; where it needs the owner it opens a browser, and the owner completes it there.
        return await units.Fleet.SignInAsync(found.Id, ct) switch
        {
            true => $"{found.Name} is signed in",
            false => throw new Refusal($"{found.Name} is signed out: the agent asked for authentication and it was not completed"),
            null => throw new Refusal($"{found.Name}: the sign-in did not finish in time"),
        };
    }

    async Task<string> AskAsync(string repo, string words, CancellationToken ct)
    {
        if (!home.Repositories().ContainsKey(repo)) throw new Refusal($"no repository named {repo}");
        var ask = await units.Work.AskAsync(words, [new Requirement(words, null)], ct);
        var title = words.Split('\n')[0].Trim();
        var quest = await units.Work.PublishAsync(ask, new RepoId(repo), title.Length > 80 ? title[..80] : title, words, ct);
        try { return $"quest {quest.Value} line {(await units.Lines.StartAsync(quest, new RepoId(repo), ct)).Value}"; }
        catch (Exception e) when (e is not OperationCanceledException) { throw new Refusal($"quest {quest.Value} is published but its line did not start: {e.Message}"); }
    }

    async Task<string> AnswerAsync(string question, string yesNo, string words, CancellationToken ct)
    {
        var outcome = yesNo switch { "yes" => Outcome.Pass, "no" => Outcome.Refused, _ => throw new Refusal("answer yes or no") };
        await units.Work.AnswerAsync(new QuestionId(question), outcome, words, Owner, ct);
        return "answered";
    }

    /// <summary>Rows as `kind:place:class[:role]`.</summary>
    async Task<string> ProposeAsync(string[] rows, CancellationToken ct)
    {
        var parsed = rows.Select(r => r.Split(':')).Select(p => p.Length is 3 or 4 ? new RiskRow(p[0], p[1], p[2], p.Length == 4 ? p[3] : null)
            : throw new Refusal($"'{string.Join(':', p)}' is not kind:place:class[:role]")).ToList();
        var proposal = await units.Work.ProposeAsync(parsed, ct);
        return $"proposal {proposal.Id} digest {proposal.Digest}";
    }
}
