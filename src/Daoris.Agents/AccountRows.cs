using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Agents;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
internal static class AccountWords
{
    public const string DetailReady = "agents.account.detail.ready", DetailNear = "agents.account.detail.near",
        DetailLimited = "agents.account.detail.limited", DetailUnclear = "agents.account.detail.unclear",
        DetailSignedOut = "agents.account.detail.signed-out", DetailExtra = "agents.account.detail.extra",
        DetailOff = "agents.account.detail.off";
    public const string WaitsLimit = "agents.account.waits.limit", WaitsUnclear = "agents.account.waits.unclear",
        WaitsSignIn = "agents.account.waits.sign-in", WaitsExtra = "agents.account.waits.extra";
    public const string ActSwitchOn = "agents.account.act.switch-on", ActSwitchOff = "agents.account.act.switch-off",
        ActReadUsage = "agents.account.act.read-usage", ActAllowExtra = "agents.account.act.allow-extra",
        ActForbidExtra = "agents.account.act.forbid-extra";
    public const string RefusedVerb = "agents.account.refused.verb", RefusedRow = "agents.account.refused.row",
        RefusedUnread = "agents.account.refused.unread";
}

/// <summary>The accounts as rows (kind "account"), one per account. State, wait and deadline are judged here from the account's
/// facts; a press names a verb the row offered or is refused. Nothing the account's folder or the agent's raw words hold is shown.</summary>
public sealed class AccountRows : IRowSource
{
    public const string RowKind = "account";

    readonly Accounts accounts;
    readonly IAgents agents;
    readonly IClock clock;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly long start;

    public AccountRows(Accounts accounts, IAgents agents, IClock clock)
    {
        this.accounts = accounts;
        this.agents = agents;
        this.clock = clock;
        start = clock.Now.ToUnixTimeMilliseconds();
        accounts.Changed += Refresh;
    }

    public string Kind => RowKind;

    /// <summary>How often a lapsed limit is looked for while someone watches; the clock changes a row with no write.</summary>
    internal TimeSpan Poll { get; init; } = TimeSpan.FromSeconds(30);

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        using var ticking = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Tick(ticking.Token);
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally
        {
            ticking.Cancel();
            lock (gate) watchers.Remove(channel);
        }
    }

    async Task Tick(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(Poll);
            while (await timer.WaitForNextTickAsync(ct)) Refresh();
        }
        catch (OperationCanceledException) { }
    }

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        Row? row;
        lock (gate)
        {
            Refresh();
            row = known.GetValueOrDefault(press.RowId).Row;
        }
        if (row is null) return Refuse(AccountWords.RefusedRow, ("id", press.RowId));
        if (row.Acts.All(a => a.Verb != press.Verb)) return Refuse(AccountWords.RefusedVerb, ("verb", press.Verb));

        var id = new AccountId(row.Id);
        switch (press.Verb)
        {
            case "switch-on": accounts.Switch(id, true); break;
            case "switch-off": accounts.Switch(id, false); break;
            case "allow-extra": accounts.AllowExtra(id, true); break;
            case "forbid-extra": accounts.AllowExtra(id, false); break;
            case "read-usage":
                if (await agents.ReadUsageAsync(id, ct) is null) return Refuse(AccountWords.RefusedUnread);
                break;
        }
        lock (gate)
        {
            Refresh();
            return new Answer(known[row.Id].Row, null);
        }
    }

    /// <summary>Reads the accounts again and sends each row that differs from the one last sent, with a higher version.</summary>
    internal void Refresh()
    {
        lock (gate)
        {
            var current = accounts.List().Select(a => Build(a)).ToList();
            foreach (var fresh in current)
            {
                var content = JsonSerializer.Serialize(fresh);
                var row = fresh;
                if (known.TryGetValue(row.Id, out var last))
                {
                    if (last.Content == content) continue;
                    row = row with { Version = last.Row.Version + 1 };
                }
                else row = row with { Version = start };   // a first sight starts at the clock, so a restart never falls below the page's last
                known[row.Id] = (content, row);
                Send(new Upserted(row));
            }
            foreach (var gone in known.Keys.Except(current.Select(r => r.Id)).ToList())
            {
                known.Remove(gone);
                Send(new Removed(gone));
            }
        }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }

    static Answer Refuse(string key, params (string, string)[] args) =>
        new(null, new Words(key, args.Length == 0 ? null : args.ToDictionary(a => a.Item1, a => a.Item2)));

    static Words Say(string key, params (string, string)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Item1, a => a.Item2));

    static Row Build(AccountView a)
    {
        var agent = ("agent", a.Agent.Value);
        var (state, detail, waits) = a.State switch
        {
            AccountState.Off => (RowState.Off, Say(AccountWords.DetailOff, agent), (string?)null),
            AccountState.SignedOut => (RowState.NeedsYou, Say(AccountWords.DetailSignedOut, agent), AccountWords.WaitsSignIn),
            AccountState.ExtraBilling => (RowState.NeedsYou, Say(AccountWords.DetailExtra, agent), AccountWords.WaitsExtra),
            AccountState.Limited => (RowState.Waiting, Say(AccountWords.DetailLimited, agent), AccountWords.WaitsLimit),
            AccountState.Unclear => (RowState.Waiting, Say(AccountWords.DetailUnclear, agent), AccountWords.WaitsUnclear),
            AccountState.NearLimit => (RowState.Idle,
                Say(AccountWords.DetailNear, agent, ("share", Math.Round(a.Used * 100).ToString(CultureInfo.InvariantCulture))), null),
            _ => (RowState.Idle, Say(AccountWords.DetailReady, agent), null),
        };
        var waiting = a.State is AccountState.Limited or AccountState.Unclear;
        var newest = a.Windows.Count == 0 ? null : a.Windows.MaxBy(w => w.ObservedAt);
        var canRead = a.State is AccountState.Ready or AccountState.NearLimit or AccountState.Unclear or AccountState.ExtraBilling;
        List<Act> acts =
        [
            a.On ? new("switch-off", Say(AccountWords.ActSwitchOff), false) : new("switch-on", Say(AccountWords.ActSwitchOn), false),
        ];
        if (canRead) acts.Add(new("read-usage", Say(AccountWords.ActReadUsage), false));
        acts.Add(a.AllowExtra ? new("forbid-extra", Say(AccountWords.ActForbidExtra), true) : new("allow-extra", Say(AccountWords.ActAllowExtra), true));
        if (!a.On) acts.RemoveAll(x => x.Verb is "allow-extra" or "forbid-extra" or "read-usage");

        return new Row(a.Id.Value, RowKind, 0, Text.Written(a.Name), new Text(detail, null), state,
            waits is null ? null : Text.Of(waits), waiting ? newest?.ObservedAt : null,
            a.State == AccountState.Limited ? a.LimitedUntil : null, acts,
            newest is null ? new Evidence("guessed", default, null) : new Evidence(newest.Source == "readout" ? "read" : "said", newest.ObservedAt, null), []);
    }
}
