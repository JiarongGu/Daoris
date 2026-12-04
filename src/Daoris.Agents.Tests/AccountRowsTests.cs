using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Agents.Tests;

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
        accounts = new Accounts(store, clock, TestAgents.All);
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

    void Use(AccountId id, string window, double share, TimeSpan? resets) =>
        accounts.Record(id, new Used(clock.Now, [new WindowUse(window, share, resets is { } r ? clock.Now + r : null)]));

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
    [InlineData("ready", RowState.Idle, "switch-off,read-usage,allow-extra", false, false)]
    [InlineData("near", RowState.Idle, "switch-off,read-usage,allow-extra", false, false)]
    [InlineData("limited", RowState.Waiting, "switch-off,allow-extra", true, true)]
    [InlineData("unclear", RowState.Waiting, "switch-off,read-usage,allow-extra", true, false)]
    [InlineData("signed-out", RowState.NeedsYou, "sign-in,switch-off,allow-extra", true, false)]
    [InlineData("extra", RowState.NeedsYou, "switch-off,read-usage,allow-extra", true, false)]
    [InlineData("off", RowState.Off, "switch-on", false, false)]
    public async Task An_account_state_shows_as_a_row_state_with_the_acts_it_offers_what_it_waits_on_and_its_deadline(
        string kind, RowState state, string acts, bool waits, bool deadline)
    {
        accounts.Add(AgentId.CodexAcp, dir.Sub("o"));
        var id = kind == "signed-out" ? accounts.Add(AgentId.ClaudeCode, dir.Sub("a")) : Ready("a");
        switch (kind)
        {
            case "near": Use(id, "five_hour", 0.93, Min(60)); break;
            case "limited": accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(90), SecretRaw)); break;
            case "unclear": Use(id, "five_hour", 1, null); break;
            case "extra": Use(id, "extra", 0.2, null); break;
            case "off": accounts.Switch(id, false); break;
        }
        var row = await RowOf(id);
        Assert.Equal(("account", AccountWords.Title, null, "claude-code", 0), (row.Kind, row.Title.Words!.Key, row.Title.Authored, row.Detail!.Words!.Args!["agent"], row.Children.Count(c => c.Contains("/phase/", StringComparison.Ordinal))));
        Assert.Equal(state, row.State);
        Assert.Equal(acts.Split(',').Append("rename"), row.Acts.Select(a => a.Verb));
        Assert.Equal((waits, deadline), (row.WaitsOn is not null, row.Deadline == clock.Now + Min(90)));
        if (kind == "near") Assert.Equal("93", row.Detail!.Words!.Args!["share"]);
    }

    [Fact]
    public async Task Evidence_says_how_the_row_is_known_and_with_nothing_read_it_is_guessed_from_the_day_the_account_was_added()
    {
        Ready("none");
        clock.Now += Min(5);
        accounts.Record(Ready("said"), new Limited(clock.Now, null, clock.Now + Min(60), "x"));
        Use(Ready("read"), "five_hour", 0.1, Min(60));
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
    public async Task Read_usage_asks_the_agents_once_and_shows_what_was_read_and_a_read_that_found_nothing_is_refused_with_words()
    {
        var id = Ready("a");
        (agents.Reads, agents.Plan) = ([new WindowUse("five_hour", 0.95, clock.Now + Min(30)), new WindowUse("seven_day", 0.4, clock.Now + Min(600))], "team");
        await using var mirror = new Mirror(rows);
        var answer = await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        Assert.Equal((1, "read", "agents.account.act.read-usage"), (agents.ReadCount, answer.Row!.Evidence.How, answer.Row.Acts.Single(a => a.Verb == "read-usage").Label.Key));
        // Under the card: the plan the probe named, then each window with its share and reset.
        var shown = await mirror.Until(m => m.TryGetValue(id.Value, out var a) && a.Children.Count == 3 && a.Children.All(m.ContainsKey));
        var under = shown[id.Value].Children.Select(c => shown[c]).ToList();
        Assert.Equal((AccountWords.Plan, "team"), (under[0].Title.Words!.Key, under[0].Title.Words!.Args!["plan"]));
        Assert.Equal([(AccountWords.WindowFive, 95, clock.Now + Min(30)), (AccountWords.WindowWeek, 40, clock.Now + Min(600))], under.Skip(1).Select(w => (w.Title.Words!.Key, w.Figures!["share"], w.Deadline!.Value)));

        agents.Reads = null;
        var none = await rows.PressAsync(Press(answer.Row, "read-usage"), Guard());
        Assert.Equal(AccountWords.RefusedUnread, none.Refusal!.Key);

        // A limit is a window worded as one; a window past its reset is no row, so after a limit's reset the ring (the fullest window) no longer reads 100%.
        foreach (var family in new[] { null, "opus" }) accounts.Record(id, new Limited(clock.Now, family, clock.Now + Min(10), "x"));
        var limited = await mirror.Until(m => m.ContainsKey($"{id.Value}/window/limit") && m.ContainsKey($"{id.Value}/window/family:opus"));
        Assert.Equal((AccountWords.WindowLimit, AccountWords.WindowFamily, "opus"), (limited[$"{id.Value}/window/limit"].Title.Words!.Key, limited[$"{id.Value}/window/family:opus"].Title.Words!.Key, limited[$"{id.Value}/window/family:opus"].Title.Words!.Args!["family"]));
        Assert.Equal(100, limited.Values.Where(r => r.Kind == "window").Max(r => r.Figures!["share"]));
        clock.Now += Min(31);   // the limits and the five-hour window have reset
        rows.Refresh();
        var lapsed = await mirror.Until(m => !m.ContainsKey($"{id.Value}/window/limit") && m.Values.Where(r => r.Kind == "window").All(r => m[id.Value].Children.Contains(r.Id)));   // each removal of the refresh heard
        Assert.Equal(40, Assert.Single(lapsed.Values, r => r.Kind == "window").Figures!["share"]);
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
        Assert.All(new[] { own, before }, id => Assert.Equal((AccountWords.Title, null, "claude-code"), (Account(shown, id).Title.Words!.Key, Account(shown, id).Title.Authored, Account(shown, id).Title.Words!.Args!["agent"])));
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
    public async Task A_cancel_of_an_install_that_had_already_completed_is_refused_in_words_and_not_answered_as_cancelled()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        agents.SignInPhased = phase => { phase!(SignInPhase.Installing); return release.Task; };
        agents.InstallDone = true;
        var missing = new AccountRows(accounts, agents, clock) { Installed = _ => false };
        await using var mirror = new Mirror(missing);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        await missing.PressAsync(Press(row, "sign-in"), Guard()).WaitAsync(Harness.Guard);
        var installing = (await mirror.Until(m => m[id.Value].Detail!.Words!.Key == AccountWords.DetailInstalling))[id.Value];

        var late = await missing.PressAsync(Press(installing, "cancel-install"), Guard()).WaitAsync(Harness.Guard);

        Assert.Equal(AccountWords.RefusedInstallDone, late.Refusal!.Key);
        release.SetResult(true);
    }

    [Fact]
    public async Task A_cancel_while_the_adapter_installs_stops_it_and_the_card_goes_back_to_not_installed_saying_what_would_install_with_no_step_left_failed()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        agents.SignInPhased = phase => { phase!(SignInPhase.Installing); return release.Task; };
        agents.OnCancelInstall = kind => release.SetException(new AgentUnstarted(kind, UnstartedKind.InstallCancelled));
        var missing = new AccountRows(accounts, agents, clock) { Installed = _ => false };
        await using var mirror = new Mirror(missing);

        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        Assert.Equal((AccountWords.DetailNotInstalled, "@example/adapter", AccountWords.ActInstallSignIn), (row.Detail!.Words!.Key, row.Detail.Words.Args!["package"], row.Acts[0].Label.Key));   // said before anything runs
        Assert.Empty(agents.Cancelled);

        await missing.PressAsync(Press(row, "sign-in"), Guard()).WaitAsync(Harness.Guard);
        var installing = (await mirror.Until(m => m[id.Value].Detail!.Words!.Key == AccountWords.DetailInstalling))[id.Value];
        Assert.Equal(("cancel-install", "install:Working"), (installing.Acts[0].Verb, Phases(await mirror.Until(m => Phases(m, id) is not null), id)!.Split(' ')[0]));

        await missing.PressAsync(Press(installing, "cancel-install"), Guard()).WaitAsync(Harness.Guard);
        var back = (await mirror.Until(m => m[id.Value].Detail!.Words!.Key == AccountWords.DetailNotInstalled && m[id.Value].Children.Count == 0))[id.Value];
        Assert.Equal((AgentId.ClaudeCode, "sign-in", RowState.NeedsYou), (agents.Cancelled.Single(), back.Acts[0].Verb, back.State));
        Assert.DoesNotContain(back.Acts, a => a.Verb == "cancel-install");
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
    public async Task A_signed_out_account_of_an_agent_not_installed_says_so_and_its_one_act_installs_and_signs_in_and_while_the_install_runs_it_says_installing()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        Action<SignInPhase>? report = null;
        agents.SignInPhased = phase => { report = phase; phase!(SignInPhase.Installing); return release.Task; };
        var missing = new AccountRows(accounts, agents, clock) { Installed = _ => false };
        await using var mirror = new Mirror(missing);

        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        Assert.Equal((AccountWords.DetailNotInstalled, AccountWords.ActInstallSignIn, "sign-in"), (row.Detail!.Words!.Key, row.Acts[0].Label.Key, row.Acts[0].Verb));

        await missing.PressAsync(Press(row, "sign-in"), Guard()).WaitAsync(Harness.Guard);
        var installing = (await mirror.Until(m => m[id.Value].Detail!.Words!.Key == AccountWords.DetailInstalling))[id.Value];
        Assert.Equal((RowState.Working, AccountWords.DetailInstalling), (installing.State, installing.Detail!.Words!.Key));
        report!(SignInPhase.Starting);
        Assert.Equal(AccountWords.DetailSigningIn, (await mirror.Until(m => m[id.Value].Detail!.Words!.Key == AccountWords.DetailSigningIn))[id.Value].Detail!.Words!.Key);
        release.SetResult(true);
    }

    [Fact]
    public async Task A_signed_out_account_of_an_agent_that_is_installed_offers_plain_sign_in()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var row = await RowOf(id);   // no knowledge of an install: the account reads as it always did
        Assert.Equal((AccountWords.DetailSignedOut, AccountWords.ActSignIn), (row.Detail!.Words!.Key, row.Acts[0].Label.Key));
    }

    [Fact]
    public async Task A_sign_in_in_flight_is_shown_as_phase_rows_under_the_account_that_advance_as_the_agent_goes_and_leave_when_it_is_signed_in()
    {
        var id = accounts.Add(AgentId.ClaudeCode, dir.Sub("home-a"));
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        var release = new TaskCompletionSource<bool?>();
        Action<SignInPhase>? report = null;
        agents.SignInPhased = phase => { report = phase; phase!(SignInPhase.Installing); return release.Task; };   // its adapter is installed first
        await using var mirror = new Mirror(rows);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];

        var pressed = await rows.PressAsync(Press(row, "sign-in"), Guard()).WaitAsync(Harness.Guard);   // the press answers at once: the install and each step after it are the card's phases
        Assert.Equal((null, RowState.Working), (pressed.Refusal, pressed.Row!.State));
        Assert.Equal(AccountWords.PhaseInstall, (await mirror.Until(m => Phases(m, id) == "install:Working start:Todo browser:Todo check:Todo"))[id.Value + "/phase/install"].Title.Words!.Key);
        clock.Now += Min(2);
        report!(SignInPhase.Starting);
        var started = await mirror.Until(m => Phases(m, id) == "install:Done start:Working browser:Todo check:Todo");
        Assert.Equal((AccountWords.PhaseInstalled, "120"), (started[id.Value + "/phase/install"].Detail!.Words!.Key, started[id.Value + "/phase/install"].Detail!.Words!.Args!["seconds"]));   // with its time
        Assert.Equal(("phase", Shape.Phase), (started[id.Value + "/phase/browser"].Kind, started[id.Value + "/phase/browser"].Shape));
        // The account itself reads as working with no wait and no second sign-in to press (a reload or a second window sees the same).
        var working = started[id.Value];
        Assert.Equal((RowState.Working, null, AccountWords.DetailSigningIn), (working.State, working.WaitsOn, working.Detail!.Words!.Key));
        Assert.DoesNotContain(working.Acts, a => a.Verb == "sign-in");
        report(SignInPhase.Browser);
        await mirror.Until(m => Phases(m, id) == "install:Done start:Done browser:NeedsYou check:Todo");
        report(SignInPhase.Checking);
        var checking = await mirror.Until(m => Phases(m, id) == "install:Done start:Done browser:Done check:Working");
        Assert.NotNull(checking[id.Value + "/phase/start"].Since);   // a finished step shows its time too

        accounts.Record(id, new SignedIn(clock.Now));
        release.SetResult(true);
        var done = await mirror.Until(m => m[id.Value].Children.Count == 0 && !m.Keys.Any(k => k.Contains("/phase/")));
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
        agents.SignInAsking = (phase, asked) => { phase(SignInPhase.Starting); phase(SignInPhase.Browser); ask = asked; asked(new SignInAsk("https://login.test/a", null)); return release.Task; };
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
        agents.SignInPhased = phase => { phase!(SignInPhase.Installing); throw new AgentUnstarted(AgentId.ClaudeCode, UnstartedKind.InstallFailed, "E404"); };
        await using var mirror = new Mirror(rows);
        var row = (await mirror.Until(m => m.ContainsKey(id.Value)))[id.Value];
        Assert.Null((await rows.PressAsync(Press(row, "sign-in"), Guard())).Refusal);   // the cause is said on the step it stopped at
        var unstarted = (await mirror.Until(m => Phases(m, id) == "install:Failed start:Todo browser:Todo check:Todo"))[id.Value + "/phase/install"].Detail!.Words!;
        Assert.Equal((AccountWords.RefusedInstallFailed, false), (unstarted.Key, unstarted.Args!.Values.Any(v => v.Contains("E404"))));   // a short cause; the whole text is the log's
        agents.SignInPhased = phase => { phase!(SignInPhase.Starting); phase(SignInPhase.Browser); return Task.FromResult<bool?>(false); };

        var answer = await rows.PressAsync(Press(row, "sign-in"), Guard());

        // The sentence is said once, in the failed step; the press is not refused with it again, and the account says in a word that the sign-in failed.
        Assert.Null(answer.Refusal);
        Assert.Equal(AccountWords.DetailSignInFailed, answer.Row!.Detail!.Words!.Key);
        var failed = await mirror.Until(m => Phases(m, id) == "start:Done browser:Failed check:Todo");
        Assert.Equal(AccountWords.RefusedSignIn, failed[id.Value + "/phase/browser"].Detail!.Words!.Key);
        Assert.NotNull(failed[id.Value + "/phase/browser"].Since);
        Assert.Contains(failed[id.Value].Acts, a => a.Verb == "sign-in");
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
        agents.SignIn = () => { asked++; return release.Task; };
        var row = await RowOf(id);

        var first = rows.PressAsync(Press(row, "sign-in"), Guard());
        var second = await rows.SignInAsync(id, CancellationToken.None);   // the host's verb reaches it past the row
        Assert.Equal(AccountWords.RefusedSignInBusy, second.Words.Key);
        Assert.Equal(AccountWords.RefusedVerb, (await rows.PressAsync(Press(row, "sign-in"), Guard())).Refusal!.Key);   // the row no longer offers it
        release.SetResult(true);
        Assert.Null((await first).Refusal);
        Assert.Equal(1, asked);

        agents.SignIn = () => Task.FromResult<bool?>(null);
        accounts.Record(id, new SignedOut(clock.Now, "x"));
        Assert.Equal(AccountWords.RefusedSignInUnasked, (await rows.SignInAsync(id, CancellationToken.None)).Words.Key);
    }

    [Fact]
    public async Task A_verb_the_row_does_not_offer_now_is_refused_and_changes_nothing()
    {
        var id = Ready("a");
        var row = await RowOf(id);
        Assert.Equal("switch-on", (await rows.PressAsync(Press(row, "switch-on"), Guard())).Refusal!.Args!["verb"]);
        Assert.Equal(AccountWords.RefusedVerb, (await rows.PressAsync(Press(row, "delete"), Guard())).Refusal!.Key);

        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(30), "x"));
        var stale = await rows.PressAsync(Press(row, "read-usage"), Guard());
        Assert.Equal((AccountWords.RefusedVerb, 0), (stale.Refusal!.Key, agents.ReadCount));
        Assert.True(accounts.List().Single().On);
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

        agents.Reads = [new WindowUse("five_hour", 0.1, null)];
        agents.Before = () => Keep(a => a["id"]!.GetValue<string>() != other.Value);   // it vanishes while its usage is being read
        var read = await rows.PressAsync(Press(await RowOf(other), "read-usage"), Guard());
        Assert.Equal(AccountWords.RefusedRow, read.Refusal!.Key);
    }

    [Fact]
    public async Task Watch_gives_the_snapshot_then_each_change_with_a_higher_version_and_a_removed_account_that_comes_back_is_above_any_it_had()
    {
        var id = Ready("a");
        await using var watch = rows.Watch(Guard()).GetAsyncEnumerator();
        async Task<RowChange> Next() { Assert.True(await watch.MoveNextAsync()); return watch.Current; }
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
        var ticks = Channel.CreateUnbounded<bool>();   // the test is the clock's beat
        var timed = new AccountRows(accounts, agents, clock) { Ticks = ct => ticks.Reader.ReadAllAsync(ct), Log = e => faults.Writer.TryWrite(e) };
        await using var watch = timed.Watch(Guard()).GetAsyncEnumerator();
        await watch.MoveNextAsync();

        var broken = store.Read<JsonObject>("accounts")!;
        broken["accounts"]!.AsArray().Add(new JsonObject { ["id"] = "bad", ["agent"] = "claude-code", ["number"] = 9, ["on"] = true, ["signedIn"] = true });
        store.Write("accounts", broken);
        accounts.Switch(id, false);   // the writer's call returns though the rows cannot be read
        await faults.Reader.ReadAsync(Guard());   // the refresh the write set off said so
        ticks.Writer.TryWrite(true);
        await faults.Reader.ReadAsync(Guard());   // and the timer's refresh said so too, and went on

        Keep(a => a["id"]!.GetValue<string>() != "bad");   // mended: the next beat shows what the file now says
        ticks.Writer.TryWrite(true);
        Assert.True(await watch.MoveNextAsync());
        var shown = Assert.IsType<Upserted>(watch.Current).Row;
        Assert.Equal((id.Value, RowState.Off), (shown.Id, shown.State));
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
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
        }
        var named = new[] { typeof(AccountWords), typeof(DeskWords) }.SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Order();
        Assert.Equal(named, catalogue.Keys.Order());
    }

    sealed class CountingAgents(Accounts accounts, IClock clock) : IAgents
    {
        public Ticket Admit(StartRequest request, Seating seat) => throw new NotSupportedException();
        public int ReadCount;
        public IReadOnlyList<WindowUse>? Reads;
        public string? Plan;
        public Action? Before;

        public IReadOnlyList<AgentInfo> Known => [new AgentInfo(AgentId.ClaudeCode, [], Package: "@example/adapter")];
        public List<AgentId> Cancelled = [];
        public Action<AgentId>? OnCancelInstall;
        public Task<bool> CancelInstallAsync(AgentId kind) { Cancelled.Add(kind); OnCancelInstall?.Invoke(kind); return Task.FromResult(!InstallDone); }
        public bool InstallDone;
        public Task<Run> StartAsync(StartRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Func<Task<bool?>>? SignIn;
        public Func<Action<SignInPhase>?, Task<bool?>>? SignInPhased;
        public Func<Action<SignInPhase>, Action<SignInAsk>, Task<bool?>>? SignInAsking;
        public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) =>
            SignInAsking?.Invoke(phase!, asked!) ?? SignInPhased?.Invoke(phase) ?? SignIn?.Invoke() ?? throw new NotSupportedException();

        public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct)
        {
            ReadCount++;
            Before?.Invoke();
            if (Reads is null) return Task.FromResult<Used?>(null);
            var used = new Used(clock.Now, Reads, Plan);
            accounts.Record(account, used);   // throws for an account that has vanished
            return Task.FromResult<Used?>(used);
        }
    }
}
