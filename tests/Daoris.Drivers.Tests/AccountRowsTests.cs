using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>The accounts as rows, read through IRowSource only: what the window is shown, and what a press does.</summary>
public class AccountRowsTests : IDisposable
{
    const string SecretFolder = "folder-nobody-may-see";
    const string SecretRaw = "sk-secret-raw-words";

    readonly Scratch dir = new();
    readonly FakeClock clock = new();
    readonly FileStore store;
    readonly Accounts accounts;
    readonly CountingAgents agents;
    readonly AccountRows rows;

    public AccountRowsTests()
    {
        store = new FileStore(dir.Sub("store"));
        accounts = new Accounts(store, clock, TestAgents.All, TestAgents.Protection);
        agents = new CountingAgents(accounts, clock);
        rows = new AccountRows(accounts, agents, clock);
    }

    public void Dispose() => dir.Dispose();

    static TimeSpan Min(int m) => TimeSpan.FromMinutes(m);

    AccountId Ready(string name, AgentId? agent = null)
    {
        var id = accounts.Add(agent ?? AgentId.ClaudeCode, dir.Sub(SecretFolder + "-" + name));
        accounts.Record(id, new SignedIn(clock.Now));
        return id;
    }

    void Use(AccountId id, TimeSpan? length, double share, TimeSpan? resets, bool extra = false) =>
        accounts.Record(id, new Used(clock.Now, [new WindowUse(length, share, resets is { } r ? clock.Now + r : null, Extra: extra)], UsageSource.Cli));

    static CancellationToken Guard() => new CancellationTokenSource(Harness.Guard).Token;

    async Task<List<Row>> Snapshot()
    {
        var found = new List<Row>();
        var count = accounts.List().Count;
        if (count == 0) return found;
        await foreach (var change in rows.Watch(Guard()))
        {
            found.Add(Assert.IsType<Upserted>(change).Row);
            if (found.Count(r => r.Kind == AccountRows.RowKind) == count) break;
        }
        return found;
    }

    async Task<Row> RowOf(AccountId id) => (await Snapshot()).Single(r => r.Id == id.Value);

    static Press Press(Row row, string verb) => new(row.Id, verb, null);

    // The accounts are removed and put back by the file, as another writer would.
    void Keep(Func<JsonObject, bool> keep)
    {
        var file = store.Read<JsonObject>("accounts")!;
        store.Write("accounts", new JsonObject { ["accounts"] = new JsonArray([.. file["accounts"]!.AsArray().Where(a => keep(a!.AsObject())).Select(a => a!.DeepClone())]) });
    }

    [Theory]
    [InlineData("ready", RowState.Idle, "switch-off,read-usage,read-all,allow-extra", false, false)]
    [InlineData("near", RowState.Idle, "switch-off,read-usage,read-all,allow-extra", false, false)]
    [InlineData("limited", RowState.Waiting, "switch-off,read-usage,read-all,allow-extra", true, true)]
    [InlineData("unclear", RowState.Waiting, "switch-off,read-usage,read-all,allow-extra", true, false)]
    [InlineData("signed-out", RowState.NeedsYou, "sign-in,switch-off,allow-extra", true, false)]
    [InlineData("extra", RowState.NeedsYou, "switch-off,read-usage,read-all,allow-extra", true, false)]
    [InlineData("off", RowState.Off, "switch-on", false, false)]
    public async Task An_account_state_shows_as_a_row_state_with_the_acts_it_offers_what_it_waits_on_and_its_deadline(
        string kind, RowState state, string acts, bool waits, bool deadline)
    {
        accounts.Add(AgentId.CodexAcp, dir.Sub("o"));
        var id = kind == "signed-out" ? accounts.Add(AgentId.ClaudeCode, dir.Sub("a")) : Ready("a");
        switch (kind)
        {
            case "near": Use(id, WindowUse.FiveHours, 0.93, Min(60)); break;
            case "limited": accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(90), SecretRaw)); break;
            case "unclear": Use(id, WindowUse.FiveHours, 1, null); break;
            case "extra": Use(id, null, 0.2, null, extra: true); break;
            case "off": accounts.Switch(id, false); break;
        }
        var row = await RowOf(id);
        Assert.Equal(("account", AccountWords.Title, null, "claude-code", 0), (row.Kind, row.Title.Words!.Key, row.Title.Authored, row.Detail!.Words!.Args!["agent"], row.Children.Count(c => c.Contains("/phase/", StringComparison.Ordinal))));
        Assert.Equal(state, row.State);
        Assert.Equal(acts.Split(',').Append("remove").Append("rename"), row.Acts.Select(a => a.Verb));
        Assert.Equal((waits, deadline), (row.WaitsOn is not null, row.Deadline == clock.Now + Min(90)));
        if (kind == "near") Assert.Equal("93", row.Detail!.Words!.Args!["share"]);
    }

    [Fact]
    public async Task Evidence_says_how_the_row_is_known_and_with_nothing_read_it_is_guessed_from_the_day_the_account_was_added()
    {
        Ready("none");
        clock.Now += Min(5);
        accounts.Record(Ready("said"), new Limited(clock.Now, null, clock.Now + Min(60), "x"));
        Use(Ready("read"), WindowUse.FiveHours, 0.1, Min(60));
        var all = (await Snapshot()).Where(r => r.Kind == AccountRows.RowKind).Select(r => (r.Evidence.How, r.Evidence.AsOf)).ToList();
        Assert.Equal([("guessed", clock.Now - Min(5)), ("said", clock.Now), ("read", clock.Now)], all);
    }

    [Fact]
    public async Task A_press_changes_the_account_answers_with_the_new_row_and_allow_and_forbid_extra_flip_root_s_boolean_with_a_confirm()
    {
        var id = Ready("a");
        var before = await RowOf(id);
        var off = await rows.PressAsync(Press(before, "switch-off"), Guard());
        Assert.Equal((RowState.Off, AccountState.Off), (off.Row!.State, accounts.List().Single().State));
        Assert.True(off.Row.Version > before.Version);
        var on = await rows.PressAsync(Press(off.Row, "switch-on"), Guard());
        Assert.Equal(RowState.Idle, on.Row!.State);

        var allowed = await rows.PressAsync(Press(on.Row, "allow-extra"), Guard());
        Assert.True(allowed.Row!.Acts.Single(a => a.Verb == "forbid-extra").Confirm);
        Assert.True(accounts.List().Single().AllowExtra);
        await rows.PressAsync(Press(allowed.Row, "forbid-extra"), Guard());
        Assert.False(accounts.List().Single().AllowExtra);
    }

    [Fact]
    public async Task The_owner_s_presses_read_as_the_owner_and_a_refusal_carries_the_reason_the_agents_gave_and_the_failed_row_shows_it()
    {
        var (a, b) = (Ready("a"), Ready("b"));
        agents.Why = UsageFailure.Of(UsageFailureKind.UsageUnavailable);
        var row = await RowOf(a);
        var refused = await rows.PressAsync(Press(row, "read-usage"), Guard());
        Assert.Equal("agents.read.empty", refused.Refusal!.Key);
        await rows.PressAsync(Press(row, "read-all"), Guard());
        Assert.Equal(3, agents.OwnerReads);   // the press, then both accounts
        var failed = (await Whole(rows, 2))[$"{a.Value}/read-failed"];
        Assert.Equal("agents.read.empty", failed.Detail!.Words!.Key);
        await rows.Look(true);
        Assert.Equal(3, agents.OwnerReads);   // an opening reads as no owner press does
        Assert.NotEmpty(agents.Asked);
    }

    [Fact]
    public async Task Read_usage_asks_the_agents_once_and_shows_what_was_read_and_a_read_that_found_nothing_is_refused_with_words()
    {
        var id = Ready("a");
        (agents.Reads, agents.Plan) = ([new WindowUse(WindowUse.FiveHours, 0.95, clock.Now + Min(30)), new WindowUse(WindowUse.Week, 0.4, clock.Now + Min(600))], "team");
        await using var mirror = new Mirror(rows);
        var answer = await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        Assert.Equal((1, "read", "agents.account.act.read-usage"), (agents.ReadCount, answer.Row!.Evidence.How, answer.Row.Acts.Single(a => a.Verb == "read-usage").Label.Key));
        // Under the card: the plan the probe named, the one age of the reading, then each window with its share and reset.
        var shown = await mirror.Until(m => m.TryGetValue(id.Value, out var a) && a.Children.Count == 4 && a.Children.All(m.ContainsKey));
        var under = shown[id.Value].Children.Select(c => shown[c]).ToList();
        Assert.Equal((AccountWords.Plan, "team"), (under[0].Title.Words!.Key, under[0].Title.Words!.Args!["plan"]));
        Assert.Equal([(AccountWords.WindowFive, 95, clock.Now + Min(30)), (AccountWords.WindowWeek, 40, clock.Now + Min(600))], under.Skip(2).Select(w => (w.Title.Words!.Key, w.Figures!["share"], w.Deadline!.Value)));

        agents.Reads = null;
        var none = await rows.PressAsync(Press(answer.Row, "read-usage"), Guard());
        Assert.Equal("agents.read.unknown", none.Refusal!.Key);

        // A limit is a window worded as one; after its reset the limit is no row, and a read window past its reset stands as free, so the ring (the fullest window) no longer reads 100%.
        foreach (var family in new[] { null, "opus" }) accounts.Record(id, new Limited(clock.Now, family, clock.Now + Min(10), "x"));
        var limited = await mirror.Until(m => m.ContainsKey($"{id.Value}/window/limit") && m.ContainsKey($"{id.Value}/window/family:opus"));
        Assert.Equal((AccountWords.WindowLimit, AccountWords.WindowFamily, "opus"), (limited[$"{id.Value}/window/limit"].Title.Words!.Key, limited[$"{id.Value}/window/family:opus"].Title.Words!.Key, limited[$"{id.Value}/window/family:opus"].Title.Words!.Args!["family"]));
        Assert.Equal(100, limited.Values.Where(r => r.Kind == "window").Max(r => r.Figures!["share"]));
        clock.Now += Min(31);   // the limits and the five-hour window have reset
        rows.Refresh();
        // The lapsed state itself, each removal of the refresh heard: the beat refreshes on its own task as the clock passes, and one that read it between the resets shows the window still full.
        var lapsed = await mirror.Until(m => m.TryGetValue($"{id.Value}/window/five_hour", out var five) && five.Detail?.Words?.Key == AccountWords.WindowFree
            && !m.ContainsKey($"{id.Value}/window/limit") && m.Values.Where(r => r.Kind == "window").All(r => m[id.Value].Children.Contains(r.Id)));
        Assert.Equal([0L, 40L], lapsed.Values.Where(r => r.Kind == "window").Select(r => r.Figures!["share"]).Order());
    }

    // What Claude's own sign-in writes beside its credential (never into it): who signed in, with the file's other keys, a key among them, which nothing reads.
    const string FullIdentity = "Owner · owner@example.invalid · Example Org";
    const string Profile = """{"oauthAccount":{"emailAddress":"owner@example.invalid","displayName":"Owner","organizationName":"Example Org","accountUuid":"u-1"},"primaryApiKey":"sk-secret-raw-words","userID":"x"}""";

    static string Home(string folder) => Directory.CreateDirectory(folder).FullName;

    // Every card the window holds, each with all it names under it: the snapshot whole, whatever order its rows arrive in.
    static async Task<Dictionary<string, Row>> Whole(IRowSource source, int cards)
    {
        await using var mirror = new Mirror(source);
        return await mirror.Until(m => m.Values.Count(r => r.Kind == AccountRows.RowKind) == cards && m.Values.Where(r => r.Kind == AccountRows.RowKind).All(a => a.Children.All(m.ContainsKey)));
    }

    [Fact]
    public async Task A_signed_in_account_shows_who_it_is_signed_in_as_read_from_its_agent_s_profile_in_its_home_and_nothing_else_the_file_holds()
    {
        var own = Ready("own");
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-own")), ".claude.json"), Profile);
        var signedOut = accounts.Add(AgentId.ClaudeCode, dir.Sub(SecretFolder + "-out"));   // what an old sign-in left is not who it is signed in as
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-out")), ".claude.json"), Profile);
        // The machine's own sign-in keeps its profile beside its folder (`~/.claude.json` by `~/.claude`) when it was made with no home named.
        var profile = Home(dir.Sub("profile"));
        var machineAccounts = new Accounts(new FileStore(dir.Sub("machine-store")), clock, profile);
        var machine = machineAccounts.Add(AgentId.ClaudeCode, machineAccounts.MachineHomeOf(AgentId.ClaudeCode)!);
        machineAccounts.Record(machine, new SignedIn(clock.Now));
        File.WriteAllText(Path.Combine(profile, ".claude.json"), Profile);

        var shown = await Whole(rows, 2);
        var identity = shown[$"{own.Value}/name"];
        Assert.Equal(("agents.account.name", "Owner", Shape.Fact), (identity.Title.Words!.Key, identity.Detail!.Authored, identity.Shape));   // the name is the display name, else the address
        Assert.Equal(FullIdentity, shown[$"{own.Value}/identity"].Detail!.Authored);   // the whole of who it is signed in as stays on its own row
        Assert.Contains(identity.Id, shown[own.Value].Children);
        Assert.Empty(shown[signedOut.Value].Children);
        Assert.DoesNotContain(SecretRaw, JsonSerializer.Serialize(shown.Values));
        var mine = await Whole(new AccountRows(machineAccounts, agents, clock), 1);
        Assert.Equal("Owner", mine[$"{machine.Value}/name"].Detail!.Authored);
    }

    [Fact]
    public async Task An_account_whose_home_keeps_no_profile_or_one_that_cannot_be_read_shows_no_identity_and_no_error()
    {
        var bare = Ready("bare");
        var broken = Ready("broken");
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-broken")), ".claude.json"), "{\"oauthAccount\":");
        var codex = Ready("codex", AgentId.CodexAcp);
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-codex")), "auth.json"), """{"tokens":{"id_token":"sk-secret-raw-words"}}""");   // a credential: never read

        var shown = await Whole(rows, 3);
        Assert.All(new[] { bare, broken, codex }, id => Assert.Equal((RowState.Idle, 0), (shown[id.Value].State, shown[id.Value].Children.Count)));
    }

    [Fact]
    public async Task A_card_is_named_by_its_provider_until_signed_in_then_by_who_it_is_signed_in_as_and_the_owner_s_label_wins_until_it_is_cleared()
    {
        var own = Ready("own");
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-own")), ".claude.json"), Profile);
        var before = accounts.Add(AgentId.ClaudeCode, dir.Sub(SecretFolder + "-before"));
        string? Said(Dictionary<string, Row> shown, AccountId id, string part) => shown.GetValueOrDefault($"{id.Value}/{part}")?.Detail?.Authored;
        Row Account(Dictionary<string, Row> shown, AccountId id) => shown[id.Value];

        var shown = await Whole(rows, 2);
        Assert.All(new[] { own, before }, id => Assert.Equal((AccountWords.Title, null, "Claude Code "), (Account(shown, id).Title.Words!.Key, Account(shown, id).Title.Authored, Account(shown, id).Title.Words!.Args!["tag"][..12])));   // its tag, never its id
        Assert.Equal(("Owner", FullIdentity, null), (Said(shown, own, "name"), Said(shown, own, "identity"), Said(shown, before, "name")));   // the identity is the name; before sign-in the provider's is
        Assert.Contains("rename", Account(shown, before).Acts.Select(a => a.Verb));

        var named = await rows.PressAsync(new Press(own.Value, "rename", JsonSerializer.SerializeToElement(new { label = "  Work  " })), Guard());
        Assert.Null(named.Refusal);
        shown = await Whole(rows, 2);
        Assert.Equal(("Work", FullIdentity), (Said(shown, own, "name"), Said(shown, own, "identity")));   // the label wins and the identity is still shown, as who it is signed in as

        await rows.PressAsync(new Press(own.Value, "rename", JsonSerializer.SerializeToElement(new { label = "" })), Guard());
        shown = await Whole(rows, 2);
        Assert.Equal(("Owner", FullIdentity), (Said(shown, own, "name"), Said(shown, own, "identity")));
        Assert.Equal(AccountWords.RefusedLabel, (await rows.PressAsync(new Press(own.Value, "rename", null), Guard())).Refusal!.Key);   // a rename with no label key is refused in words
    }

    [Fact]
    public async Task A_card_stands_by_its_rank_then_its_last_sign_in_or_else_when_it_was_added_so_a_new_sign_in_is_first_and_switched_off_ones_come_last()
    {
        var old = Ready("old");
        clock.Now += Min(5);
        var outside = accounts.Add(AgentId.ClaudeCode, dir.Sub("out"));   // added later, never signed in
        clock.Now += Min(5);
        var off = Ready("off");
        accounts.Switch(off, false);
        clock.Now += Min(5);
        var fresh = Ready("fresh");
        clock.Now += Min(5);
        accounts.Record(old, new SignedIn(clock.Now));   // signed in again, the newest

        var shown = (await Snapshot()).Where(r => r.Kind == AccountRows.RowKind).ToDictionary(r => r.Id);

        var order = shown.Values.OrderBy(r => r.Figures!["rank"]).ThenByDescending(r => r.Figures!["at"]).Select(r => r.Id);
        Assert.Equal([old.Value, fresh.Value, outside.Value, off.Value], order);
        Assert.Equal(new long?[] { 0, 0, 1, 2 }, new[] { old, fresh, outside, off }.Select(a => (long?)shown[a.Value].Figures!["rank"]));
    }

    [Theory]
    [InlineData("off", "sign-in,switch-on,remove")]
    [InlineData("midway", "sign-in,switch-off,allow-extra,remove")]
    public async Task A_card_whose_sign_in_never_completed_offers_sign_in_again_and_remove_whether_it_was_switched_off_or_stopped_midway(string how, string acts)
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        if (how == "off") accounts.Switch(id, false);
        else
        {
            accounts.Record(id, new SignedOut(clock.Now, "x"));
            agents.SignInPhased = phase => { phase!(SignInPhase.Starting); phase(SignInPhase.Browser); return Task.FromResult<bool?>(false); };
            var first = await RowOf(id);
            await rows.PressAsync(Press(first, "sign-in"), Guard());
        }
        var row = await RowOf(id);

        Assert.Equal(acts.Split(',').Append("rename"), row.Acts.Select(a => a.Verb));
        Assert.Equal(AccountWords.ActSignInAgain, row.Acts.Single(a => a.Verb == "sign-in").Label.Key);
        Assert.Equal(AccountWords.ActRemove, row.Acts.Single(a => a.Verb == "remove").Label.Key);
    }

    [Fact]
    public async Task Switching_an_account_off_during_its_sign_in_ends_the_sign_in_and_clears_its_steps_and_the_card_offers_sign_in_again()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var cancelled = new TaskCompletionSource();
        agents.SignInCt = async (phase, ct) => { phase(SignInPhase.Starting); phase(SignInPhase.Browser); try { await Task.Delay(Timeout.Infinite, ct); } catch (OperationCanceledException) { cancelled.SetResult(); throw; } return null; };
        await using var mirror = new Mirror(rows);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        await rows.PressAsync(Press(row, "sign-in"), Guard());
        var waiting = await mirror.Until(m => Phases(m, id) == "start:Done browser:NeedsYou check:Todo");

        var off = await rows.PressAsync(Press(waiting[id.Value], "switch-off"), Guard());

        await cancelled.Task.WaitAsync(Harness.Guard);   // the agent's process is told to end
        var after = await mirror.Until(m => m[id.Value].Children.Count == 0 && !m.Keys.Any(k => k.Contains("/phase/")));
        Assert.Equal((RowState.Off, AccountState.Off), (after[id.Value].State, accounts.List().Single().State));
        Assert.Equal(["sign-in", "switch-on", "remove", "rename"], after[id.Value].Acts.Select(a => a.Verb));
        Assert.Null(off.Refusal);
    }

    [Fact]
    public async Task Remove_asks_first_what_it_deletes_and_for_a_machine_s_own_sign_in_says_its_folder_stays_then_deletes_the_record_and_its_steps_and_ends_a_sign_in_in_flight()
    {
        var profile = dir.Sub("profile");
        var machineAccounts = new Accounts(store, clock, profile);
        var machineRows = new AccountRows(machineAccounts, agents, clock);
        var own = machineAccounts.Add(AgentId.ClaudeCode, dir.Sub("own-home"));
        var machineHome = Directory.CreateDirectory(machineAccounts.MachineHomeOf(AgentId.ClaudeCode)!).FullName;
        File.WriteAllText(Path.Combine(machineHome, "sign-in"), "x");
        var machine = machineAccounts.Add(AgentId.ClaudeCode, machineHome);
        machineAccounts.Record(own, new SignedOut(clock.Now, "x"));
        var cancelled = new TaskCompletionSource();
        agents.SignInCt = async (phase, ct) => { phase(SignInPhase.Starting); try { await Task.Delay(Timeout.Infinite, ct); } catch (OperationCanceledException) { cancelled.SetResult(); throw; } return null; };
        await using var mirror = new Mirror(machineRows);
        var shown = await mirror.Until(m => m.ContainsKey(own.Value) && m.ContainsKey(machine.Value));

        var ask = shown[own.Value].Acts.Single(a => a.Verb == "remove");
        var askMachine = shown[machine.Value].Acts.Single(a => a.Verb == "remove");
        Assert.Equal((true, AccountWords.AskRemove, AccountWords.AskRemoveMachine), (ask.Confirm && askMachine.Confirm, ask.Tip!.Key, askMachine.Tip!.Key));

        await machineRows.PressAsync(Press(shown[own.Value], "sign-in"), Guard());
        await mirror.Until(m => Phases(m, own) is not null);
        var gone = await machineRows.PressAsync(Press(shown[own.Value], "remove"), Guard());

        await cancelled.Task.WaitAsync(Harness.Guard);
        var left = await mirror.Until(m => !m.ContainsKey(own.Value) && !m.Keys.Any(k => k.StartsWith(own.Value + "/", StringComparison.Ordinal)));
        Assert.Equal([machine.Value], machineAccounts.List().Select(a => a.Id.Value));
        Assert.Equal((null, own.Value), (gone.Refusal, gone.Row!.Id));   // done: the answer is the card as it stood, which the window no longer shows
        Assert.True(left.ContainsKey(machine.Value));
        await machineRows.PressAsync(Press(shown[machine.Value], "remove"), Guard());
        Assert.Empty(machineAccounts.List());
        Assert.True(File.Exists(Path.Combine(machineHome, "sign-in")));   // the machine's folder is the agent's own, not Daoris's copy
    }

    [Fact]
    public async Task A_card_of_an_adapter_not_installed_says_so_offers_no_sign_in_and_still_offers_remove_where_one_installed_offers_plain_sign_in()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var missing = new AccountRows(accounts, agents, clock) { Installed = _ => false };
        await using var mirror = new Mirror(missing);

        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];

        Assert.Equal((AccountWords.DetailNotInstalled, "@example/adapter"), (row.Detail!.Words!.Key, row.Detail.Words.Args!["package"]));
        Assert.DoesNotContain(row.Acts, a => a.Verb is "sign-in" or "cancel-install");
        Assert.Contains(row.Acts, a => a.Verb == "remove");
        var installed = await RowOf(id);   // no knowledge of an install: the account reads as it always did
        Assert.Equal((AccountWords.DetailSignedOut, AccountWords.ActSignIn), (installed.Detail!.Words!.Key, installed.Acts[0].Label.Key));
    }

    [Theory]
    [InlineData(UnstartedKind.NotInstalled, AccountWords.RefusedNotInstalled)]
    [InlineData(UnstartedKind.NotStarted, AccountWords.RefusedNotStarted)]
    public async Task A_sign_in_that_cannot_start_its_agent_says_why_on_the_step_it_stopped_at_with_no_install(UnstartedKind kind, string words)
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        agents.SignInPhased = phase => throw new AgentUnstarted(AgentId.ClaudeCode, kind, "E404");

        var verdict = await rows.SignInAsync(id, CancellationToken.None);

        Assert.Equal((false, words), (verdict.SignedIn, verdict.Words.Key));
    }

    [Fact]
    public async Task A_sign_in_stopped_at_the_fleet_s_time_limit_says_that_limit_in_minutes_and_not_a_number_of_its_own()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        agents.SignInPhased = phase => throw new SignInStopped(AgentId.ClaudeCode, SignInWhy.Timeout, limit: TimeSpan.FromMinutes(2));

        var verdict = await rows.SignInAsync(id, CancellationToken.None);

        Assert.Equal((AccountWords.StoppedTimeout, "2"), (verdict.Words.Key, verdict.Words.Args!["minutes"]));
    }

    [Fact]
    public void The_name_a_card_takes_from_the_sign_in_is_the_display_name_else_the_address_and_never_the_organisation()
    {
        Assert.Equal(("Owner", "owner@example.invalid", null), (AccountIdentity.Of("Owner", "owner@example.invalid", "Example Org")!.Label, AccountIdentity.Of(null, "owner@example.invalid", "Example Org")!.Label, AccountIdentity.Of(null, null, "Example Org")!.Label));
    }

    [Fact]
    public async Task A_label_is_capped_and_stripped_of_control_and_bidi_characters_and_newlines_and_one_that_comes_to_nothing_is_refused_in_words()
    {
        var id = Ready("a");
        async Task<Answer> Rename(string label) => await rows.PressAsync(new Press(id.Value, "rename", JsonSerializer.SerializeToElement(new { label })), Guard());

        Assert.Null((await Rename("Wo\u202Ern\nk\u0007 \u2066x")).Refusal);
        Assert.Equal("Wornk x", accounts.List().Single().Label);
        Assert.Null((await Rename(new string('y', 90))).Refusal);
        Assert.Equal(60, accounts.List().Single().Label!.Length);
        Assert.Equal(AccountWords.RefusedLabelEmpty, (await Rename("\u202E\n\u0007")).Refusal!.Key);
        Assert.Equal(60, accounts.List().Single().Label!.Length);   // a refused rename changes nothing
        Assert.Null((await Rename("")).Refusal);   // empty on purpose goes back to the sign-in's name
        Assert.Null(accounts.List().Single().Label);
    }

    // The rows as the window holds them: each change applied as it arrives, and a wait that ends when the rows show what the test is after (or at the guard).
    sealed class Mirror : IAsyncDisposable
    {
        readonly Dictionary<string, Row> now = [];
        readonly object gate = new();
        readonly CancellationTokenSource stop = new(Harness.Guard);
        readonly Task pump;
        TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Mirror(IRowSource rows) => pump = Task.Run(async () =>
        {
            try
            {
                await foreach (var change in rows.Watch(stop.Token))
                {
                    lock (gate)
                    {
                        if (change is Upserted u) now[u.Row.Id] = u.Row; else if (change is Removed r) now.Remove(r.Id);
                        var done = changed;
                        changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        done.SetResult();
                    }
                }
            }
            catch (OperationCanceledException) { }
        });

        public async Task<Dictionary<string, Row>> Until(Func<Dictionary<string, Row>, bool> shows)
        {
            while (true)
            {
                Task next;
                lock (gate)
                {
                    if (shows(now)) return new(now);
                    next = changed.Task;
                }
                await next.WaitAsync(stop.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            stop.Cancel();
            await pump;
        }
    }

    // The account's phases as "key:State", in the order its row names them; null while a row it names has not arrived.
    static string? Phases(Dictionary<string, Row> rows, AccountId id) =>
        rows.TryGetValue(id.Value, out var account) && account.Children.All(rows.ContainsKey)
            ? string.Join(' ', account.Children.Select(c => $"{c.Split('/')[^1]}:{rows[c].State}")) : null;

    [Fact]
    public async Task A_sign_in_in_flight_is_shown_as_phase_rows_under_the_account_that_advance_as_the_agent_goes_and_leave_when_it_is_signed_in()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        var reporting = new TaskCompletionSource<Action<SignInPhase>>(TaskCreationOptions.RunContinuationsAsynchronously);
        agents.Reads = [];   // the read at the sign-in's end finds an answer with no window
        agents.SignInPhased = phase => { reporting.SetResult(phase!); return release.Task.WaitAsync(Guard()); };
        await using var mirror = new Mirror(rows);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];

        var pressed = await rows.PressAsync(Press(row, "sign-in"), Guard()).WaitAsync(Harness.Guard);   // the press answers at once: each step is the card's phase
        Assert.Equal((null, RowState.Working), (pressed.Refusal, pressed.Row!.State));
        var report = await reporting.Task.WaitAsync(Guard());
        var started = await mirror.Until(m => Phases(m, id) == "start:Working browser:Todo check:Todo");
        Assert.Equal(("phase", Shape.Phase), (started[id.Value + "/phase/browser"].Kind, started[id.Value + "/phase/browser"].Shape));
        // The account itself reads as working with no wait and no second sign-in to press (a reload or a second window sees the same).
        var working = started[id.Value];
        Assert.Equal((RowState.Working, null, AccountWords.DetailSigningIn), (working.State, working.WaitsOn, working.Detail!.Words!.Key));
        Assert.DoesNotContain(working.Acts, a => a.Verb == "sign-in");
        clock.Now += Min(2);
        report(SignInPhase.Browser);
        await mirror.Until(m => Phases(m, id) == "start:Done browser:NeedsYou check:Todo");
        report(SignInPhase.Checking);
        var checking = await mirror.Until(m => Phases(m, id) == "start:Done browser:Done check:Working");
        Assert.NotNull(checking[id.Value + "/phase/start"].Since);   // a finished step shows its time too

        accounts.Record(id, new SignedIn(clock.Now));
        release.SetResult(true);
        var done = await mirror.Until(m => m[id.Value].Children.Count == 0 && !m.Keys.Any(k => k.Contains("/phase/"))
            && m[id.Value].Evidence.AsOf == clock.Now && m[id.Value].Evidence.How == "read");
        Assert.Equal(AccountState.Ready, accounts.List().Single().State);
        Assert.Equal(Shape.Account, done[id.Value].Shape);
        Assert.Equal(("read", clock.Now, 1), (done[id.Value].Evidence.How, done[id.Value].Evidence.AsOf, agents.ReadCount));   // as of the sign-in, its plan and windows read once at its end
    }

    // What the agent's own sign-in asks of the owner (open its address, enter its code) is the browser step's words on the card, and the card offers to open the address
    // (the host opens it: no press names an address); the step goes with the sign-in, and its words are the failure's when the sign-in fails.
    [Fact]
    public async Task A_sign_in_that_asks_the_owner_to_act_says_it_on_the_browser_step_with_its_link_and_code_offers_to_open_the_link_and_the_step_goes_with_the_sign_in()
    {
        var opened = new List<string>();
        var shown = new AccountRows(accounts, agents, clock) { OpenLink = opened.Add };
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        Action<SignInAsk>? ask = null;
        agents.SignInAsking = (phase, asked) => { phase(SignInPhase.Starting); phase(SignInPhase.Browser); ask = asked; asked(new SignInAsk("https://login.test/a", null)); return release.Task.WaitAsync(Guard()); };
        await using var mirror = new Mirror(shown);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        Assert.DoesNotContain(row.Acts, a => a.Verb == "open-link");

        Assert.Null((await shown.PressAsync(Press(row, "sign-in"), Guard())).Refusal);
        var link = await mirror.Until(m => m.TryGetValue(id.Value + "/phase/browser", out var b) && b.Detail?.Words?.Key == AccountWords.StepLink);
        Assert.Equal("https://login.test/a", link[id.Value + "/phase/browser"].Detail!.Words!.Args!["url"]);
        Assert.Equal(RowState.NeedsYou, link[id.Value + "/phase/browser"].State);
        ask!(new SignInAsk("https://login.test/a", "AB-12"));
        var code = await mirror.Until(m => m[id.Value + "/phase/browser"].Detail?.Words?.Key == AccountWords.StepCode);
        Assert.Equal(("https://login.test/a", "AB-12"), (code[id.Value + "/phase/browser"].Detail!.Words!.Args!["url"], code[id.Value + "/phase/browser"].Detail!.Words!.Args!["code"]));
        Assert.Contains(code[id.Value].Acts, a => a.Verb == "open-link");

        var pressed = await shown.PressAsync(Press(code[id.Value], "open-link"), Guard());
        Assert.Null(pressed.Refusal);
        Assert.Equal(["https://login.test/a"], opened);   // the address the agent gave, which the press never carried

        release.SetResult(false);
        var failed = await mirror.Until(m => m[id.Value + "/phase/browser"].State == RowState.Failed);
        Assert.Equal(AccountWords.RefusedSignIn, failed[id.Value + "/phase/browser"].Detail!.Words!.Key);
        Assert.DoesNotContain(failed[id.Value].Acts, a => a.Verb == "open-link");
        Assert.Equal(AccountWords.RefusedVerb, (await shown.PressAsync(Press(code[id.Value], "open-link"), Guard())).Refusal!.Key);
    }

    [Fact]
    public async Task A_sign_in_that_did_not_come_to_pass_leaves_the_phase_it_stopped_at_failed_with_the_sentence_and_the_next_attempt_starts_again()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        agents.SignInPhased = phase => { phase!(SignInPhase.Starting); throw new AgentUnstarted(AgentId.ClaudeCode, UnstartedKind.NotStarted, "E404"); };
        await using var mirror = new Mirror(rows);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        Assert.Null((await rows.PressAsync(Press(row, "sign-in"), Guard())).Refusal);   // the cause is said on the step it stopped at
        var unstarted = (await mirror.Until(m => Phases(m, id) == "start:Failed browser:Todo check:Todo"))[id.Value + "/phase/start"].Detail!.Words!;
        Assert.Equal((AccountWords.RefusedNotStarted, false), (unstarted.Key, unstarted.Args!.Values.Any(v => v.Contains("E404"))));   // a short cause; the whole text is the log's
        agents.SignInPhased = phase => { phase!(SignInPhase.Starting); phase(SignInPhase.Browser); return Task.FromResult<bool?>(false); };

        var answer = await rows.PressAsync(Press(row, "sign-in"), Guard());

        // The sentence is said once, in the failed step; the press is not refused with it again, and the account says in a word that the sign-in failed.
        Assert.Null(answer.Refusal);
        Assert.Equal(AccountWords.DetailSignInFailed, answer.Row!.Detail!.Words!.Key);
        var failed = await mirror.Until(m => Phases(m, id) == "start:Done browser:Failed check:Todo");
        Assert.Equal(AccountWords.RefusedSignIn, failed[id.Value + "/phase/browser"].Detail!.Words!.Key);
        Assert.NotNull(failed[id.Value + "/phase/browser"].Since);
        Assert.Contains(failed[id.Value].Acts, a => a.Verb == "sign-in");
        agents.Reads = [];
        agents.SignInPhased = phase => { phase!(SignInPhase.Starting); accounts.Record(id, new SignedIn(clock.Now)); return Task.FromResult<bool?>(true); };
        Assert.Null((await rows.PressAsync(Press(row, "sign-in"), Guard())).Refusal);
        await mirror.Until(m => m[id.Value].Children.Count == 0);
    }

    [Fact]
    public async Task A_second_sign_in_for_an_account_while_one_is_in_flight_is_refused_with_words_and_the_first_runs()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        var asked = 0;
        agents.SignIn = () => { asked++; return release.Task.WaitAsync(Guard()); };
        await using var mirror = new Mirror(rows);
        var row = await RowOf(id);

        var first = rows.PressAsync(Press(row, "sign-in"), Guard());
        await mirror.Until(m => m.TryGetValue(id.Value, out var current) && current.State == RowState.Working);
        var second = await rows.SignInAsync(id, CancellationToken.None);   // the host's verb reaches it past the row
        Assert.Equal(AccountWords.RefusedSignInBusy, second.Words.Key);
        Assert.Equal(AccountWords.RefusedVerb, (await rows.PressAsync(Press(row, "sign-in"), Guard())).Refusal!.Key);   // the row no longer offers it
        release.SetResult(true);
        Assert.Null((await first).Refusal);
        await mirror.Until(m => m.TryGetValue(id.Value, out var after) && after.State != RowState.Working && asked == 1);
        Assert.Equal(1, asked);

        agents.SignIn = () => Task.FromResult<bool?>(null);
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        Assert.Equal(AccountWords.RefusedSignInUnasked, (await rows.SignInAsync(id, CancellationToken.None)).Words.Key);
    }

    // A card of an account signed in by a key takes the key again (what a refused key's words ask for): a confidential field whose send is the card's one Sign in, which
    // replaces the account's key and signs it in. The key is on no row.
    [Fact]
    public async Task A_keyed_account_s_card_takes_its_key_again_and_its_send_replaces_the_key_and_signs_in()
    {
        var id = accounts.Add(new AgentId("gemini-cli"), dir.Sub("keyed"));
        accounts.GiveKey(id, "AIza-old-key", "gemini-4-neon");
        accounts.Record(id, new SignedOut(clock.Now, "the API refused the key"));
        agents.SignIn = () => Task.FromResult<bool?>(true);
        var row = await RowOf(id);
        Assert.Equal(("sign-in", "key", true), (row.Form?.Send.Verb, row.Form?.Field, row.Form?.Confidential));
        Assert.DoesNotContain(row.Acts, a => a.Verb == "sign-in");   // the form's send is its one Sign in

        var answer = await rows.PressAsync(new Press(row.Id, "sign-in", JsonSerializer.SerializeToElement(new { key = "AIza-new-key" })), Guard());

        Assert.Null(answer.Refusal);
        Assert.Equal(("AIza-new-key", "gemini-4-neon"), (accounts.Key(id), accounts.CheckedModel(id)));
        Assert.DoesNotContain("AIza-new-key", JsonSerializer.Serialize(await Snapshot()));
    }

    // The words of a key check name the model the key was checked with, where the refusal is the model's.
    [Fact]
    public async Task A_sign_in_stopped_at_the_key_s_tier_says_the_model_it_was_checked_with()
    {
        var gemini = new AgentId("gemini-cli");
        var id = accounts.Add(gemini, dir.Sub("keyed"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        agents.SignInPhased = phase => throw new SignInStopped(gemini, SignInWhy.ModelOutOfTier, model: "gemini-4-neon");

        var verdict = await rows.SignInAsync(id, CancellationToken.None);

        Assert.Equal((AccountWords.StoppedModelOutOfTier, "gemini-4-neon"), (verdict.Words.Key, verdict.Words.Args!["model"]));
    }

    [Fact]
    public async Task A_verb_the_row_does_not_offer_now_is_refused_and_changes_nothing()
    {
        var id = Ready("a");
        var row = await RowOf(id);
        Assert.Equal("switch-on", (await rows.PressAsync(Press(row, "switch-on"), Guard())).Refusal!.Args!["verb"]);
        Assert.Equal(AccountWords.RefusedVerb, (await rows.PressAsync(Press(row, "delete"), Guard())).Refusal!.Key);

        accounts.Switch(id, false);   // a limited account may be read by the owner; one switched off offers no read
        var stale = await rows.PressAsync(Press(row, "read-usage"), Guard());
        Assert.Equal((AccountWords.RefusedVerb, 0), (stale.Refusal!.Key, agents.ReadCount));
        Assert.False(accounts.List().Single().On);
    }

    [Fact]
    public async Task A_press_on_an_account_that_has_vanished_is_refused_with_its_words_and_never_throws()
    {
        var gone = Ready("gone");
        var other = Ready("other");
        var row = await RowOf(gone);
        Keep(a => a["id"]!.GetValue<string>() != gone.Value);
        Assert.Equal(AccountWords.RefusedRow, (await rows.PressAsync(Press(row, "switch-off"), Guard())).Refusal!.Key);
        Assert.Equal(AccountWords.RefusedRow, (await rows.PressAsync(new Press("acct-nobody", "switch-off", null), Guard())).Refusal!.Key);

        agents.Reads = [new WindowUse(WindowUse.FiveHours, 0.1, null)];
        agents.Before = () => Keep(a => a["id"]!.GetValue<string>() != other.Value);   // it vanishes while its usage is being read
        var read = await rows.PressAsync(Press(await RowOf(other), "read-usage"), Guard());
        Assert.Equal(AccountWords.RefusedRow, read.Refusal!.Key);
    }

    [Fact]
    public async Task Watch_gives_the_snapshot_then_each_change_with_a_higher_version_and_a_removed_account_that_comes_back_is_above_any_it_had()
    {
        var id = Ready("a");
        await using var watch = rows.Watch(Guard()).GetAsyncEnumerator();
        async Task<RowChange> Next() { do Assert.True(await watch.MoveNextAsync()); while (watch.Current is Settled); return watch.Current; }   // past the snapshot's end
        var first = ((Upserted)await Next()).Row;

        rows.Refresh();   // nothing changed: nothing is sent
        accounts.Switch(id, false);
        var changed = ((Upserted)await Next()).Row;
        Assert.True(changed.Version > first.Version);

        var all = store.Read<JsonObject>("accounts")!;
        Keep(a => a["id"]!.GetValue<string>() != id.Value);
        rows.Refresh();
        var removed = Assert.IsType<Removed>(await Next());
        Assert.True(removed.Version > changed.Version);

        store.Write("accounts", all);
        rows.Refresh();
        Assert.True(((Upserted)await Next()).Row.Version > removed.Version);
    }

    [Fact]
    public async Task A_refresh_that_fails_is_logged_not_thrown_into_the_writer_and_the_timer_goes_on_to_the_next()
    {
        var id = Ready("a");
        var faults = Channel.CreateUnbounded<Exception>();
        var timed = new AccountRows(accounts, agents, clock) { Log = e => faults.Writer.TryWrite(e) };
        await using var watch = timed.Watch(Guard()).GetAsyncEnumerator();
        await watch.MoveNextAsync();
        Assert.True(await watch.MoveNextAsync() && watch.Current is Settled);   // the snapshot is whole

        var broken = store.Read<JsonObject>("accounts")!;
        broken["accounts"]!.AsArray().Add(new JsonObject { ["id"] = "bad", ["agent"] = "claude-code", ["number"] = 9, ["on"] = true, ["signedIn"] = true });
        store.Write("accounts", broken);
        accounts.Switch(id, false);   // the writer's call returns though the rows cannot be read
        await faults.Reader.ReadAsync(Guard());   // the refresh the write set off said so
        await Beat(Min(1));
        await faults.Reader.ReadAsync(Guard());   // and the timer's refresh said so too, and went on

        Keep(a => a["id"]!.GetValue<string>() != "bad");   // mended: the next beat shows what the file now says
        await Beat(Min(1));
        Assert.True(await watch.MoveNextAsync());
        var shown = Assert.IsType<Upserted>(watch.Current).Row;
        Assert.Equal((id.Value, RowState.Off), (shown.Id, shown.State));
    }

    [Fact]
    public async Task The_beat_keeps_its_cadence_so_a_refresh_that_runs_past_the_next_beat_is_followed_by_it_at_once()
    {
        Ready("a");
        var builds = Channel.CreateUnbounded<DateTimeOffset>();   // the clock's reading at each build of the rows once the snapshot is whole
        var counting = 0;
        var spanned = 0;
        TimeSpan poll = default;
        var timed = new AccountRows(accounts, agents, clock)
        {
            Installed = _ =>
            {
                if (Volatile.Read(ref counting) == 0) return true;
                builds.Writer.TryWrite(clock.Now);
                if (Interlocked.Exchange(ref spanned, 1) == 0) clock.Now += poll;   // the first refresh runs on past the next beat
                return true;
            },
        };
        poll = timed.Poll;
        await using var watch = timed.Watch(Guard()).GetAsyncEnumerator();
        while (await watch.MoveNextAsync() && watch.Current is not Settled) { }
        Volatile.Write(ref counting, 1);

        var beat = clock.Now + poll;
        await clock.UntilWaiting(beat, Guard());
        clock.Now = beat;
        Assert.Equal(beat, await builds.Reader.ReadAsync(Guard()));   // the beat's refresh
        Assert.Equal(beat + poll, await builds.Reader.ReadAsync(Guard()));   // the beat it ran past follows once it ends, and the clock is not moved again
    }

    [Fact]
    public async Task No_row_field_holds_a_machine_path_or_the_agents_raw_words()
    {
        accounts.Record(Ready("a"), new Limited(clock.Now, null, clock.Now + Min(30), SecretRaw));
        accounts.Record(accounts.Add(AgentId.ClaudeCode, dir.Sub(SecretFolder)), new SignedOut(clock.Now, SecretRaw));
        var text = JsonSerializer.Serialize(await Snapshot(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain(SecretFolder, text);
        Assert.DoesNotContain(dir.Path, text);
        Assert.DoesNotContain(SecretRaw, text);
    }

    // ---- the catalogue ----

    [Fact]
    public void The_catalogue_holds_english_and_chinese_for_exactly_the_keys_the_unit_names()
    {
        var assembly = typeof(AccountRows).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.All(texts.Values, text => Assert.False(string.IsNullOrWhiteSpace(text), key));
            Assert.True(texts["zh"].Any(c => c >= 0x4e00 && c <= 0x9fff) || texts["zh"] == texts["en"], key);   // a name stands in both languages
        }
        var named = new[] { typeof(AccountWords), typeof(AssistantWords), typeof(UsageFailure) }
            .SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Order();
        Assert.Equal(named, catalogue.Keys.Order());
    }

    [Fact]
    public void An_agents_display_name_is_one_word_in_both_languages_and_is_the_name_an_account_tag_carries()
    {
        var assembly = typeof(AccountRows).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        foreach (var id in new[] { AgentId.ClaudeCode, AgentId.CodexAcp })
        {
            var name = AgentAdapter.For(id)!.DisplayName;
            Assert.Equal([name, name], [catalogue["agents.provider." + id.Value]["en"], catalogue["agents.provider." + id.Value]["zh"]]);   // a product's name is not translated
        }
    }

    [Fact]
    public async Task A_row_that_needs_the_owner_or_is_signing_in_arrives_open_and_a_settled_one_closed_by_its_own_class()
    {
        var ready = Ready("ready");
        var off = Ready("off");
        accounts.Switch(off, false);
        var signedOut = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-out"));
        accounts.Record(signedOut, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        agents.SignInPhased = _ => release.Task.WaitAsync(Guard());
        await using var mirror = new Mirror(rows);
        var shown = await mirror.Until(m => m.Values.Count(r => r.Kind == AccountRows.RowKind) == 3);
        Assert.Equal(("fold", "fold", "fold-open"), (shown[ready.Value].Class, shown[off.Value].Class, shown[signedOut.Value].Class));   // ready and off are settled; signed out needs the owner

        await rows.PressAsync(Press(shown[signedOut.Value], "sign-in"), Guard());
        var working = await mirror.Until(m => m[signedOut.Value].State == RowState.Working);
        Assert.Equal("fold-open", working[signedOut.Value].Class);   // a sign-in under way is watched
        release.SetResult(false);
        await mirror.Until(m => m[signedOut.Value].State != RowState.Working);
    }

    [Fact]
    public async Task The_plan_and_at_most_two_windows_are_glance_facts_the_five_hour_and_the_weekly_first_and_the_identity_never_is()
    {
        var id = Ready("own");
        File.WriteAllText(Path.Combine(Home(dir.Sub(SecretFolder + "-own")), ".claude.json"), Profile);
        (agents.Reads, agents.Plan) = ([new WindowUse(WindowUse.FiveHours, 0.2, clock.Now + Min(30)), new WindowUse(WindowUse.Week, 0.4, clock.Now + Min(600)),
            new WindowUse(WindowUse.Week, 0.9, clock.Now + Min(600), Bucket: new("opus", "models"))], "max");
        await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        var shown = await Whole(rows, 1);
        var glance = shown.Values.Where(r => r.Class is "glance" or "glance-late").Select(r => r.Id.Replace(id.Value + "/", "")).Order().ToList();
        Assert.Equal(["age", "plan", "window/five_hour", "window/seven_day"], glance);   // the fullest is the opus family's, yet the two windows a reader knows stand on the line
        Assert.Equal(("glance", "glance-late"), (shown[id.Value + "/window/five_hour"].Class, shown[id.Value + "/window/seven_day"].Class));   // each kind has its own slot on the line: the five-hour first, the weekly second
        Assert.Null(shown[id.Value + "/identity"].Class);
        Assert.Null(shown[id.Value + "/name"].Class);

        // An account with only a weekly window still puts it in the weekly slot, so it stands where the others' weekly one does.
        var weekly = Ready("weekly");
        (agents.Reads, agents.Plan) = ([new WindowUse(WindowUse.Week, 0.3, clock.Now + Min(600))], null);
        await rows.PressAsync(Press(await RowOf(weekly), "read-usage"), Guard());
        Assert.Equal("glance-late", (await Whole(rows, 2))[weekly.Value + "/window/seven_day"].Class);

        // Where the account has neither, the two fullest.
        var other = Ready("other");
        (agents.Reads, agents.Plan) = ([new WindowUse(null, 0.1, clock.Now + Min(30), Label: "a"), new WindowUse(null, 0.5, clock.Now + Min(30), Label: "b"),
            new WindowUse(null, 0.8, clock.Now + Min(30), Extra: true)], null);
        await rows.PressAsync(Press(await RowOf(other), "read-usage"), Guard());
        var second = await Whole(rows, 3);
        Assert.Equal(["age", "window/extra", "window/label/b"], second.Values.Where(r => r.Class is "glance" or "glance-late" && r.Id.StartsWith(other.Value + "/", StringComparison.Ordinal)).Select(r => r.Id.Replace(other.Value + "/", "")).Order());
        Assert.Equal(("glance", "glance-late"), (second[other.Value + "/window/extra"].Class, second[other.Value + "/window/label/b"].Class));   // two of no known kind take the two slots, the fuller first

        // Two weekly windows and no five-hour one never share a slot.
        var two = Ready("two");
        (agents.Reads, agents.Plan) = ([new WindowUse(WindowUse.Week, 0.3, clock.Now + Min(600)),
            new WindowUse(WindowUse.Week, 0.6, clock.Now + Min(600), Bucket: new("opus", "models"))], null);
        await rows.PressAsync(Press(await RowOf(two), "read-usage"), Guard());
        var third = await Whole(rows, 4);
        Assert.Equal(["glance", "glance-late"], new[] { "seven_day", "seven_day_opus" }.Select(w => third[two.Value + "/window/" + w].Class).Order());
        Assert.Equal(("agents.window.other", "seven_day_opus"), (third[two.Value + "/window/seven_day_opus"].Title.Words!.Key,
            third[two.Value + "/window/seven_day_opus"].Title.Words!.Args!["name"]));
    }

    // Reading when the owner looks, the age of a reading, a window past its reset, and the order of the cards.

    // One beat of the page's timer, on the test's clock: once the timer is set (a poll after the watch opened, and every move while it beats is whole polls) the clock
    // is moved past it. Its work is known by what it shows.
    async Task Beat(TimeSpan by)
    {
        await clock.UntilWaiting(clock.Now + rows.Poll, Guard());
        clock.Now += by;
    }

    [Fact]
    public async Task A_window_past_its_reset_is_shown_free_since_the_reset_and_the_account_is_judged_with_room()
    {
        var id = Ready("a");
        Use(id, WindowUse.Week, 1, Min(60));
        clock.Now += Min(120);
        var shown = await Whole(rows, 1);
        var week = shown[$"{id.Value}/window/seven_day"];
        Assert.Equal((0L, "agents.window.free", "agents.window.reset"), (week.Figures!["share"], week.Detail!.Words!.Key, week.WaitsOn!.Words!.Key));
        Assert.Equal((RowState.Idle, 0L), (shown[id.Value].State, shown[id.Value].Figures!["used"]));
    }

    [Theory]
    [InlineData(0, "now", null)]
    [InlineData(5, "minutes", "5")]
    [InlineData(90, "hours", "1")]
    [InlineData(2880, "days", "2")]
    public async Task A_reading_says_how_long_ago_it_was_read_in_the_catalogue_s_words(int minutes, string unit, string? n)
    {
        var id = Ready("a");
        Use(id, WindowUse.FiveHours, 0.3, Min(10000));
        clock.Now += Min(minutes);
        var age = (await Whole(rows, 1))[$"{id.Value}/age"].Title.Words!;
        Assert.Equal(($"agents.window.age.{unit}", n), (age.Key, age.Args?.GetValueOrDefault("n")));
    }

    [Fact]
    public async Task A_window_says_its_share_and_when_it_resets_and_its_age_is_said_once_for_the_account_and_never_on_a_window()
    {
        var id = Ready("a");
        (agents.Reads, agents.Plan) = ([new WindowUse(WindowUse.FiveHours, 0.3, clock.Now + Min(234)), new WindowUse(WindowUse.Week, 0.5, null)], "max");
        await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        var shown = await Whole(rows, 1);
        var five = shown[$"{id.Value}/window/five_hour"];
        Assert.Equal((AccountWords.WindowUsed, "30", null), (five.Detail!.Words!.Key, five.Detail.Words.Args!["share"], five.Detail.Words.Parts));   // no age on the window
        Assert.Equal(("agents.window.resets", "agents.reset.in.hours-minutes"), (five.WaitsOn!.Words!.Key, five.WaitsOn.Words.Parts!["in"].Key));
        Assert.Equal("agents.window.reset-unknown", shown[$"{id.Value}/window/seven_day"].WaitsOn!.Words!.Key);
        Assert.Single(shown.Values, r => r.Kind == "age");
        Assert.Equal(("agents.window.age.now", "glance"), (shown[$"{id.Value}/age"].Title.Words!.Key, shown[$"{id.Value}/age"].Class!));
    }

    [Theory]
    [InlineData("currency")]
    [InlineData("credits")]
    public async Task An_extra_balance_is_shown_in_its_own_unit_and_does_not_hold_the_account(string unit)
    {
        var id = Ready(unit, unit == "currency" ? AgentId.ClaudeCode : AgentId.CodexAcp);
        var read = unit == "currency"
            ? UsageReads.Claude("""{"type":"control_response","response":{"response":{"rate_limits":{"extra_usage":{"currency":"USD","decimal_places":2,"monthly_limit":1000,"used_credits":1000}}}}}""", clock.Now)
            : UsageReads.Codex("""{"id":2,"result":{"rateLimits":{"credits":{"hasCredits":true,"unlimited":false,"balance":"7.5"}}}}""", clock.Now);
        Assert.True(read!.HasUsage);
        accounts.Record(id, read);

        var balance = Assert.Single((await Whole(rows, 1)).Values, row => row.Kind == "balance");
        if (unit == "currency")
            Assert.Equal(("USD", "10", "10"), (balance.Detail!.Words!.Args!["currency"], balance.Detail.Words.Args["spent"], balance.Detail.Words.Args["limit"]));
        else
            Assert.Equal("7.5", balance.Detail!.Words!.Args!["balance"]);
        Assert.Equal((AccountState.Ready, clock.Now), (accounts.List().Single().State, accounts.Find(id.Value)!.ReadAt));
    }

    [Theory]
    [InlineData("""{"unlimited":false,"balance":"0"}""", false)]
    [InlineData("""{"hasCredits":false,"unlimited":false,"balance":"0.00"}""", false)]
    [InlineData("""{"unlimited":false}""", false)]
    [InlineData("""{"unlimited":true,"balance":"0"}""", true)]
    [InlineData("""{"unlimited":false,"balance":"3"}""", true)]
    public async Task A_balance_shows_only_when_it_says_something(string credits, bool shown)
    {
        var id = Ready("credit", AgentId.CodexAcp);
        accounts.Record(id, UsageReads.Codex("""{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":20,"windowDurationMins":300,"resetsAt":1796130000},"credits":""" + credits + "}}}", clock.Now)!);

        Assert.Equal(shown, (await Whole(rows, 1)).Values.Any(row => row.Kind == "balance"));
    }

    [Fact]
    public async Task A_claude_extra_balance_with_no_limit_and_nothing_spent_shows_no_row()
    {
        var id = Ready("spent");
        accounts.Record(id, UsageReads.Claude("""{"type":"control_response","response":{"response":{"rate_limits":{"extra_usage":{"currency":"USD","decimal_places":2,"used_credits":0}}}}}""", clock.Now)!);

        Assert.DoesNotContain((await Whole(rows, 1)).Values, row => row.Kind == "balance");
    }

    [Fact]
    public async Task A_codex_window_of_an_unusual_length_keeps_its_slot_on_the_line_and_says_its_real_length()
    {
        var id = Ready("odd", AgentId.CodexAcp);
        var line = """
            {"id":2,"result":{"rateLimits":{"primary":{"usedPercent":10,"windowDurationMins":240,"resetsAt":1796130000},"secondary":{"usedPercent":20,"windowDurationMins":20160,"resetsAt":1796400000}}}}
            """;
        var read = UsageReads.Codex(line, clock.Now)!;
        accounts.Record(id, new Used(clock.Now, [.. read.Windows, new WindowUse(null, 0.9, clock.Now + Min(60), Label: "side")], read.Source));

        var windows = (await Whole(rows, 1)).Values.Where(row => row.Kind == "window").ToList();
        var hours = windows.Single(row => row.Title.Words!.Key == "agents.window.hours");
        var days = windows.Single(row => row.Title.Words!.Key == "agents.window.days");
        Assert.Equal(("4", "glance", "14", "glance-late"), (hours.Title.Words!.Args!["n"], hours.Class, days.Title.Words!.Args!["n"], days.Class));
        Assert.Null(windows.Single(row => row.Title.Words!.Key == "agents.window.other").Class);
    }

    [Fact]
    public async Task A_spend_cap_the_provider_reports_blocks_the_account_until_a_read_says_otherwise()
    {
        const string Head = """{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":1,"windowDurationMins":300,"resetsAt":1796130000},"secondary":{"usedPercent":16,"windowDurationMins":10080,"resetsAt":1796400000}""";
        var other = Ready("other", AgentId.CodexAcp);
        var id = Ready("capped", AgentId.CodexAcp);
        accounts.Record(id, UsageReads.Codex(Head + ""","spendControlReached":true,"individualLimit":{"limit":"0","used":"0.0","remainingPercent":0}}}}""", clock.Now)!);

        var shown = await Whole(rows, 2);
        Assert.Equal(AccountState.SpendCapped, accounts.Find(id.Value)!.State);
        Assert.Equal("agents.account.detail.spend-capped", shown[id.Value].Detail!.Words!.Key);
        Assert.Equal(other, accounts.Choose(AgentId.CodexAcp, null));
        accounts.Record(other, new Limited(clock.Now, null, clock.Now + Min(60), "x"));
        Assert.Null(accounts.Choose(AgentId.CodexAcp, null));

        accounts.Record(id, UsageReads.Codex(Head + "}}}", clock.Now)!);
        Assert.Equal((AccountState.Ready, id), (accounts.Find(id.Value)!.State, accounts.Choose(AgentId.CodexAcp, null)));
    }

    [Fact]
    public async Task A_prepaid_reading_shows_each_amount_and_counts_as_reading_usage_without_a_window()
    {
        var id = Ready("prepaid");
        var reading = new Used(clock.Now, [], UsageSource.Cli, Prepaid: [new("USD", 12, 3, 9)]);
        Assert.True(reading.HasUsage);
        accounts.Record(id, reading);

        var balance = Assert.Single((await Whole(rows, 1)).Values, row => row.Kind == "prepaid");
        var amounts = balance.Detail!.Words!.Args!;
        Assert.Equal(("USD", "12", "3", "9"), (amounts["currency"], amounts["total"], amounts["granted"], amounts["toppedUp"]));
        var view = accounts.Find(id.Value)!;
        Assert.Equal((clock.Now, UsageSource.Cli), (view.ReadAt, view.Balances!.Source));
    }

    [Fact]
    public async Task Different_nonstandard_windows_keep_their_headroom_and_are_worded_by_length()
    {
        var id = Ready("billing", AgentId.CodexAcp);
        var line = """
            {"id":2,"result":{"rateLimits":{"primary":{"usedPercent":95,"windowDurationMins":2400,"resetsAt":1796400000},"secondary":{"usedPercent":30,"windowDurationMins":43200,"resetsAt":1796400000}}}}
            """;
        accounts.Record(id, UsageReads.Codex(line, clock.Now)!);

        var shown = await Whole(rows, 1);
        Assert.Equal(95L, shown[id.Value].Figures!["used"]);
        Assert.Contains(shown.Values, row => row.Kind == "window" && row.Title.Words is { Key: "agents.window.days", Args: { } args } && args["n"] == "30");
    }

    [Fact]
    public async Task A_limited_account_says_in_its_own_words_until_when_it_waits_the_clock_and_the_countdown()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(90), "x"));
        var waits = (await Whole(rows, 1))[id.Value].WaitsOn!.Words!;
        Assert.Equal(("agents.account.waits.limit-until", "agents.reset.in.hours-minutes"), (waits.Key, waits.Parts!["in"].Key));
        Assert.Contains("at", waits.Parts.Keys);
    }

    [Fact]
    public async Task Opening_the_page_reads_the_signed_in_accounts_whose_reading_is_stale_and_skips_the_fresh_ones_and_those_off_or_signed_out()
    {
        var stale = Ready("stale");
        Use(stale, WindowUse.FiveHours, 0.1, Min(300));
        accounts.Switch(Ready("off"), false);
        accounts.Add(AgentId.ClaudeCode, dir.Sub("out"));
        var never = Ready("never");
        clock.Now += Min(20);
        Use(Ready("fresh"), WindowUse.FiveHours, 0.1, Min(300));
        agents.Reads = [new WindowUse(WindowUse.FiveHours, 0.2, clock.Now + Min(300))];

        await rows.Look(true);

        Assert.Equal(new[] { stale.Value, never.Value }.Order(), agents.Asked.Order());
    }

    [Fact]
    public async Task While_the_page_stays_open_a_beat_reads_the_stale_again_on_the_cadence_and_never_once_it_is_closed()
    {
        var id = Ready("a");
        agents.Reads = [new WindowUse(WindowUse.FiveHours, 0.2, clock.Now + Min(300))];
        await using var mirror = new Mirror(rows);   // someone watches: the timer beats
        await rows.Look(true);
        Assert.Equal(1, agents.ReadCount);

        // A move of the clock runs every beat it passes, and one sweep runs at a time, at most one in an interval: each move here is one interval, and the look
        // after it ends with the sweep its beats started (the page still open, it starts none within the interval).
        for (var minutes = 5; minutes <= 10; minutes += 5)   // read five, then ten minutes ago, under the bound: a beat reads nothing
        {
            await Beat(AccountRows.SweepEvery);
            await rows.Look(true);
            Assert.Equal(1, agents.ReadCount);
        }
        await Beat(AccountRows.SweepEvery);   // fifteen minutes ago, the bound: a beat reads it again
        await mirror.Until(m => m.TryGetValue(id.Value, out var account) && account.Evidence.AsOf == clock.Now
            && accounts.List().Single().ReadAt == clock.Now);
        Assert.Equal(2, agents.ReadCount);

        await rows.Look(false);
        await Beat(Min(60));
        await mirror.Until(shown => shown.TryGetValue($"{id.Value}/age", out var age) && age.Title.Words!.Key == AccountWords.AgeHours);   // the beat has built the page again
        Assert.Equal(2, agents.ReadCount);
    }

    [Fact]
    public async Task Looks_within_the_interval_start_no_new_reads_one_sweep_is_in_flight_at_a_time_and_a_kind_with_no_probe_is_never_asked()
    {
        Ready("a");
        Ready("keyed", TestAgents.StubNoModes);
        var release = new TaskCompletionSource();
        agents.Hold = () => release.Task.WaitAsync(Guard());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        agents.Before = () => entered.TrySetResult();
        var first = rows.Look(true);
        await entered.Task.WaitAsync(Guard());
        var again = rows.Look(true);   // a sweep is in flight
        release.SetResult();
        await Task.WhenAll(first, again);
        await rows.Look(true);   // read a moment ago, and within the interval
        await rows.Look(false);
        await rows.Look(true);
        Assert.Equal(1, agents.ReadCount);
        Assert.DoesNotContain(agents.Asked, id => accounts.List().Single(a => a.Id.Value == id).Agent.Value == "stub-no-modes");
    }

    [Fact]
    public async Task The_reading_mark_stays_until_the_last_of_two_overlapping_reads_ends()
    {
        var id = Ready("a");
        var held = new[] { new TaskCompletionSource(), new TaskCompletionSource() };
        var entered = Channel.CreateUnbounded<int>();
        agents.Hold = () =>
        {
            var index = agents.ReadCount - 1;
            entered.Writer.TryWrite(index);
            return held[index].Task.WaitAsync(Guard());
        };
        agents.Reads = [new WindowUse(WindowUse.FiveHours, 0.2, clock.Now + Min(300))];
        await using var mirror = new Mirror(rows);
        var press = rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        Assert.Equal(0, await entered.Reader.ReadAsync(Guard()));
        var look = rows.Look(true);
        Assert.Equal(1, await entered.Reader.ReadAsync(Guard()));
        held[0].SetResult();
        await press;
        Assert.Contains($"{id.Value}/reading", (await mirror.Until(m => m.ContainsKey($"{id.Value}/reading"))).Keys);
        held[1].SetResult();
        await look;
        await mirror.Until(m => !m.ContainsKey($"{id.Value}/reading"));
    }

    [Fact]
    public async Task Read_all_reads_every_account_that_can_be_read_fresh_or_not_and_is_offered_beside_read_usage()
    {
        var (a, b) = (Ready("a"), Ready("b"));
        Use(a, WindowUse.FiveHours, 0.1, Min(300));
        Use(b, WindowUse.FiveHours, 0.1, Min(300));
        accounts.Switch(Ready("off"), false);
        agents.Reads = [new WindowUse(WindowUse.FiveHours, 0.2, clock.Now + Min(300))];
        var row = await RowOf(a);
        Assert.Equal(["read-usage", "read-all"], row.Acts.Select(x => x.Verb).Where(v => v.StartsWith("read", StringComparison.Ordinal)));

        await rows.PressAsync(Press(row, "read-all"), Guard());

        Assert.Equal(new[] { a.Value, b.Value }.Order(), agents.Asked.Order());
    }

    [Fact]
    public async Task A_read_in_flight_shows_as_reading_and_a_failed_read_keeps_the_last_reading_marked_stale_with_its_reason()
    {
        var id = Ready("a");
        Use(id, WindowUse.FiveHours, 0.4, Min(300));
        clock.Now += Min(30);
        var release = new TaskCompletionSource();
        agents.Hold = () => release.Task.WaitAsync(Guard());   // and the read finds nothing
        await using var mirror = new Mirror(rows);
        var opening = rows.Look(true);
        var reading = await mirror.Until(m => m.ContainsKey($"{id.Value}/reading"));
        Assert.Equal("agents.account.reading", reading[$"{id.Value}/reading"].Title.Words!.Key);

        release.SetResult();
        await opening;
        var failed = await mirror.Until(m => !m.ContainsKey($"{id.Value}/reading") && m.ContainsKey($"{id.Value}/read-failed"));
        Assert.Equal(("agents.account.read-failed", "agents.read.unknown"), (failed[$"{id.Value}/read-failed"].Title.Words!.Key, failed[$"{id.Value}/read-failed"].Detail!.Words!.Key));
        Assert.Equal(40L, failed[$"{id.Value}/window/five_hour"].Figures!["share"]);
    }

    [Fact]
    public async Task The_cards_state_how_used_each_is_and_the_account_a_limit_would_move_to_is_tagged_next_by_the_one_choice()
    {
        var (full, roomy, mid) = (Ready("full"), Ready("roomy"), Ready("mid"));
        Use(full, WindowUse.FiveHours, 0.8, Min(300));
        Use(roomy, WindowUse.FiveHours, 0.1, Min(300));
        Use(mid, WindowUse.FiveHours, 0.5, Min(300));
        Ready("alone", AgentId.CodexAcp);
        var shown = await Whole(rows, 4);
        Assert.Equal([80L, 10L, 50L], new[] { full, roomy, mid }.Select(x => shown[x.Value].Figures!["used"]));
        Assert.Equal(roomy, accounts.Choose(AgentId.ClaudeCode, null));
        Assert.Equal([roomy.Value], shown.Values.Where(r => r.Kind == AccountRows.RowKind && r.Figures!.ContainsKey("next")).Select(r => r.Id));   // the mark is on the account row, which the line draws as a tag; the one of its kind that is alone has nowhere to move
        Assert.DoesNotContain(shown.Keys, k => k.EndsWith("/next", StringComparison.Ordinal));
    }

    sealed class CountingAgents(Accounts accounts, TimeProvider clock) : IAgents
    {
        public Ticket Admit(StartRequest request, Seating seat) => throw new NotSupportedException();
        public int ReadCount;
        public IReadOnlyList<WindowUse>? Reads;
        public string? Plan;
        public Action? Before;
        public List<string> Asked = [];
        public Func<Task>? Hold;

        public IReadOnlyList<AgentInfo> Known => [new AgentInfo(AgentId.ClaudeCode, [], Package: "@example/adapter")];
        public Task<Run> StartAsync(StartRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Func<Task<bool?>>? SignIn;
        public Func<Action<SignInPhase>?, Task<bool?>>? SignInPhased;
        public Func<Action<SignInPhase>, Action<SignInAsk>, Task<bool?>>? SignInAsking;
        public Func<Action<SignInPhase>, CancellationToken, Task<bool?>>? SignInCt;
        public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) =>
            SignInCt?.Invoke(phase!, ct) ?? SignInAsking?.Invoke(phase!, asked!) ?? SignInPhased?.Invoke(phase) ?? SignIn?.Invoke() ?? throw new NotSupportedException();

        public UsageFailure? Why;
        public int OwnerReads;
        public UsageFailure? WhyNoUsage(AccountId account) => Why;
        public Task<Used?> ReadNowAsync(AccountId account, CancellationToken ct)
        {
            OwnerReads++;
            return ReadUsageAsync(account, ct);
        }

        public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct)
        {
            ReadCount++;
            Asked.Add(account.Value);
            Before?.Invoke();
            return Read(account);
        }

        async Task<Used?> Read(AccountId account)
        {
            if (Hold is { } hold) await hold();
            if (Reads is null) return null;
            var used = new Used(clock.GetUtcNow(), Reads, UsageSource.Cli, Plan);
            accounts.Record(account, used);   // throws for an account that has vanished
            return used;
        }
    }
}
