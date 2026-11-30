using System.Reflection;
using System.Text.Json;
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
    readonly Accounts accounts;
    readonly CountingAgents agents;
    readonly AccountRows rows;

    public AccountRowsTests()
    {
        accounts = new Accounts(new FileStore(dir.Sub("store")), clock, TestAgents.All);
        agents = new CountingAgents(accounts, clock);
        rows = new AccountRows(accounts, agents, clock);
    }

    public void Dispose() => dir.Dispose();

    static TimeSpan Min(int m) => TimeSpan.FromMinutes(m);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    AccountId Ready(string name, AgentId? agent = null)
    {
        var id = accounts.Add(agent ?? AgentId.ClaudeCode, name, dir.Sub(SecretFolder + "-" + name));
        accounts.Record(id, new Ended(clock.Now, EndKind.Done, null));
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
            if (found.Count == count) break;
        }
        return found;
    }

    async Task<Row> RowOf(AccountId id) => (await Snapshot()).Single(r => r.Id == id.Value);

    static Press Press(Row row, string verb) => new(row.Id, verb, null);

    [Fact]
    public async Task One_row_per_account_titled_with_its_name_as_written_and_no_children()
    {
        Ready("Work account");
        Ready("Second", AgentId.CodexAcp);
        var all = await Snapshot();
        Assert.Equal(["Work account", "Second"], all.Select(r => r.Title.Authored));
        Assert.All(all, r =>
        {
            Assert.Equal("account", r.Kind);
            Assert.Null(r.Title.Words);
            Assert.Empty(r.Children);
        });
        Assert.Equal("account", rows.Kind);
        Assert.Equal("claude-code", all[0].Detail!.Words!.Args!["agent"]);
        Assert.Equal("codex", all[1].Detail!.Words!.Args!["agent"]);
    }

    [Fact]
    public async Task Ready_is_idle_and_offers_the_four_acts()
    {
        var row = await RowOf(Ready("a"));
        Assert.Equal(RowState.Idle, row.State);
        Assert.Null(row.WaitsOn);
        Assert.Null(row.Deadline);
        Assert.Equal(["switch-off", "read-usage", "allow-extra"], row.Acts.Select(a => a.Verb));
        Assert.Equal([false, false, true], row.Acts.Select(a => a.Confirm));
    }

    [Fact]
    public async Task Near_limit_stays_idle_and_the_detail_says_the_share()
    {
        var id = Ready("a");
        Use(id, "five_hour", 0.93, Min(60));
        var row = await RowOf(id);
        Assert.Equal(RowState.Idle, row.State);
        Assert.Equal(AccountWords.DetailNear, row.Detail!.Words!.Key);
        Assert.Equal("93", row.Detail.Words.Args!["share"]);
    }

    [Fact]
    public async Task Limited_waits_with_the_deadline_at_the_reset_and_offers_no_usage_read()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(90), SecretRaw));
        var row = await RowOf(id);
        Assert.Equal(RowState.Waiting, row.State);
        Assert.Equal(clock.Now + Min(90), row.Deadline);
        Assert.NotNull(row.WaitsOn);
        Assert.NotNull(row.Since);
        Assert.DoesNotContain("read-usage", row.Acts.Select(a => a.Verb));
    }

    [Fact]
    public async Task A_full_window_with_no_reset_waits_with_no_deadline()
    {
        var id = Ready("a");
        Use(id, "five_hour", 1, null);
        var row = await RowOf(id);
        Assert.Equal(RowState.Waiting, row.State);
        Assert.Null(row.Deadline);
    }

    [Fact]
    public async Task Signed_out_and_extra_billing_need_the_owner()
    {
        var out_ = accounts.Add(AgentId.ClaudeCode, "out", dir.Sub("out"));
        var extra = Ready("extra");
        Use(extra, "extra", 0.2, null);
        var all = await Snapshot();
        Assert.Equal(RowState.NeedsYou, all.Single(r => r.Id == out_.Value).State);
        var billing = all.Single(r => r.Id == extra.Value);
        Assert.Equal(RowState.NeedsYou, billing.State);
        Assert.NotNull(billing.WaitsOn);
        Assert.Contains("allow-extra", billing.Acts.Select(a => a.Verb));
    }

    [Fact]
    public async Task Off_shows_off_and_offers_only_switching_on()
    {
        var id = Ready("a");
        accounts.Switch(id, false);
        var row = await RowOf(id);
        Assert.Equal(RowState.Off, row.State);
        Assert.Equal(["switch-on"], row.Acts.Select(a => a.Verb));
    }

    [Fact]
    public async Task Allowed_extra_offers_forbidding_it_instead_with_a_confirm()
    {
        var id = Ready("a");
        accounts.AllowExtra(id, true);
        var forbid = (await RowOf(id)).Acts.Single(a => a.Verb == "forbid-extra");
        Assert.True(forbid.Confirm);
    }

    [Fact]
    public async Task Evidence_comes_from_the_newest_window_and_says_how_it_is_known()
    {
        var none = Ready("none");
        Assert.Equal("guessed", (await RowOf(none)).Evidence.How);

        var said = Ready("said");
        accounts.Record(said, new Limited(clock.Now, null, clock.Now + Min(60), "x"));
        Assert.Equal(("said", clock.Now), ((await RowOf(said)).Evidence.How, (await RowOf(said)).Evidence.AsOf));

        clock.Now += Min(5);
        var read = Ready("read");
        Use(read, "five_hour", 0.1, Min(60));
        var evidence = (await RowOf(read)).Evidence;
        Assert.Equal(("read", clock.Now), (evidence.How, evidence.AsOf));
        Assert.Null(evidence.Tier);
    }

    [Fact]
    public async Task A_press_changes_the_account_and_answers_with_the_new_row()
    {
        var id = Ready("a");
        var before = await RowOf(id);
        var answer = await rows.PressAsync(Press(before, "switch-off"), Guard());
        Assert.Null(answer.Refusal);
        Assert.Equal(RowState.Off, answer.Row!.State);
        Assert.True(answer.Row.Version > before.Version);
        Assert.Equal(AccountState.Off, accounts.List().Single().State);

        answer = await rows.PressAsync(Press(answer.Row, "switch-on"), Guard());
        Assert.Equal(RowState.Idle, answer.Row!.State);
    }

    [Fact]
    public async Task Allow_and_forbid_extra_flip_the_owners_boolean()
    {
        var id = Ready("a");
        var row = await RowOf(id);
        var allowed = await rows.PressAsync(Press(row, "allow-extra"), Guard());
        Assert.Contains("forbid-extra", allowed.Row!.Acts.Select(a => a.Verb));
        Assert.True(accounts.List().Single().AllowExtra);
        var forbidden = await rows.PressAsync(Press(allowed.Row, "forbid-extra"), Guard());
        Assert.Contains("allow-extra", forbidden.Row!.Acts.Select(a => a.Verb));
        Assert.False(accounts.List().Single().AllowExtra);
    }

    [Fact]
    public async Task Read_usage_asks_the_agents_once_and_shows_what_was_read()
    {
        var id = Ready("a");
        agents.Reads = [new WindowUse("five_hour", 0.95, clock.Now + Min(30))];
        var answer = await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        Assert.Equal(1, agents.ReadCount);
        Assert.Equal(AccountWords.DetailNear, answer.Row!.Detail!.Words!.Key);
        Assert.Equal("read", answer.Row.Evidence.How);
    }

    [Fact]
    public async Task A_read_that_found_nothing_is_refused_with_words()
    {
        var id = Ready("a");
        agents.Reads = null;
        var answer = await rows.PressAsync(Press(await RowOf(id), "read-usage"), Guard());
        Assert.Null(answer.Row);
        Assert.Equal(AccountWords.RefusedUnread, answer.Refusal!.Key);
    }

    [Fact]
    public async Task A_verb_the_row_did_not_offer_is_refused_and_changes_nothing()
    {
        var id = Ready("a");
        var row = await RowOf(id);
        var answer = await rows.PressAsync(Press(row, "switch-on"), Guard());
        Assert.Null(answer.Row);
        Assert.Equal(AccountWords.RefusedVerb, answer.Refusal!.Key);
        Assert.Equal("switch-on", answer.Refusal.Args!["verb"]);

        var made_up = await rows.PressAsync(Press(row, "delete"), Guard());
        Assert.Equal(AccountWords.RefusedVerb, made_up.Refusal!.Key);

        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(30), "x"));
        var limited = await rows.PressAsync(Press(row, "read-usage"), Guard());
        Assert.Equal(AccountWords.RefusedVerb, limited.Refusal!.Key);
        Assert.Equal(0, agents.ReadCount);

        var unknown = await rows.PressAsync(new Press("acct-nobody", "switch-off", null), Guard());
        Assert.Equal(AccountWords.RefusedRow, unknown.Refusal!.Key);
        Assert.True(accounts.List().Single().On);
    }

    [Fact]
    public async Task Watch_gives_the_snapshot_then_each_change_with_a_higher_version_and_nothing_for_no_change()
    {
        var id = Ready("a");
        await using var watch = rows.Watch(Guard()).GetAsyncEnumerator();
        Assert.True(await watch.MoveNextAsync());
        var first = Assert.IsType<Upserted>(watch.Current).Row;

        accounts.Switch(id, false);
        Assert.True(await watch.MoveNextAsync());
        var second = Assert.IsType<Upserted>(watch.Current).Row;
        Assert.Equal(RowState.Off, second.State);
        Assert.True(second.Version > first.Version);

        rows.Refresh();   // nothing changed: nothing is sent
        accounts.Switch(id, true);
        Assert.True(await watch.MoveNextAsync());
        var third = Assert.IsType<Upserted>(watch.Current).Row;
        Assert.True(third.Version > second.Version);
        Assert.Equal(RowState.Idle, third.State);
    }

    [Fact]
    public async Task The_clock_alone_lifts_a_limit_and_the_row_follows()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(30), "x"));
        await using var watch = rows.Watch(Guard()).GetAsyncEnumerator();
        Assert.True(await watch.MoveNextAsync());
        Assert.Equal(RowState.Waiting, ((Upserted)watch.Current).Row.State);

        clock.Now += Min(60);
        rows.Refresh();
        Assert.True(await watch.MoveNextAsync());
        Assert.Equal(RowState.Idle, ((Upserted)watch.Current).Row.State);
    }

    [Fact]
    public async Task No_row_field_holds_a_machine_path_or_the_agents_raw_words()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, clock.Now + Min(30), SecretRaw));
        var signedOut = accounts.Add(AgentId.ClaudeCode, "b", dir.Sub(SecretFolder));
        accounts.Record(signedOut, new SignedOut(clock.Now, SecretRaw));
        var text = JsonSerializer.Serialize(await Snapshot(), Json);
        Assert.DoesNotContain(SecretFolder, text);
        Assert.DoesNotContain(dir.Path, text);
        Assert.DoesNotContain(SecretRaw, text);
        Assert.DoesNotContain(Path.DirectorySeparatorChar + "scratch", text);
    }

    // ---- the catalogue ----

    static Dictionary<string, Dictionary<string, string>> Catalogue()
    {
        var assembly = typeof(AccountRows).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }

    [Fact]
    public void Every_key_in_the_catalogue_has_english_and_chinese_text()
    {
        var catalogue = Catalogue();
        Assert.NotEmpty(catalogue);
        foreach (var (key, texts) in catalogue)
        {
            Assert.False(string.IsNullOrWhiteSpace(texts.GetValueOrDefault("en")), key + " lacks English");
            var zh = texts.GetValueOrDefault("zh");
            Assert.False(string.IsNullOrWhiteSpace(zh), key + " lacks Chinese");
            Assert.Contains(zh!, c => c >= 0x4e00 && c <= 0x9fff);
            Assert.Equal(["en", "zh"], texts.Keys.Order());
        }
    }

    [Fact]
    public void Every_key_the_unit_names_is_in_the_catalogue_and_the_catalogue_names_no_other()
    {
        var named = typeof(AccountWords).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, Catalogue().Keys.Order());
    }

    [Fact]
    public async Task Every_word_a_row_emits_is_in_the_catalogue()
    {
        var catalogue = Catalogue();
        var one = Ready("ready");
        var near = Ready("near"); Use(near, "five_hour", 0.95, Min(30));
        var limited = Ready("limited"); accounts.Record(limited, new Limited(clock.Now, null, clock.Now + Min(30), "x"));
        var unclear = Ready("unclear"); Use(unclear, "five_hour", 1, null);
        accounts.Add(AgentId.CodexAcp, "out", dir.Sub("out"));
        var extra = Ready("extra"); Use(extra, "extra", 0.5, null);
        var off = Ready("off"); accounts.Switch(off, false);
        accounts.AllowExtra(one, true);

        var all = await Snapshot();
        var emitted = new List<string>();
        foreach (var row in all)
        {
            emitted.AddRange(new[] { row.Detail, row.WaitsOn }.Where(t => t?.Words is not null).Select(t => t!.Words!.Key));
            emitted.AddRange(row.Acts.Select(a => a.Label.Key));
        }
        foreach (var verb in new[] { "delete" })
            emitted.Add((await rows.PressAsync(new Press(all[0].Id, verb, null), Guard())).Refusal!.Key);
        emitted.Add((await rows.PressAsync(new Press("nobody", "switch-off", null), Guard())).Refusal!.Key);
        agents.Reads = null;
        emitted.Add((await rows.PressAsync(new Press(all.Single(r => r.Title.Authored == "near").Id, "read-usage", null), Guard())).Refusal!.Key);
        Assert.NotEmpty(emitted);
        Assert.All(emitted, key => Assert.True(catalogue.ContainsKey(key), key + " is not in Words.json"));
    }

    sealed class CountingAgents(Accounts accounts, IClock clock) : IAgents
    {
        public int ReadCount;
        public IReadOnlyList<WindowUse>? Reads;

        public IReadOnlyList<AgentInfo> Known => [];
        public Task<Run> StartAsync(StartRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool?> CheckSignInAsync(AccountId account, CancellationToken ct) => Task.FromResult<bool?>(null);

        public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct)
        {
            ReadCount++;
            if (Reads is null) return Task.FromResult<Used?>(null);
            var used = new Used(clock.Now, Reads);
            accounts.Record(account, used);
            return Task.FromResult<Used?>(used);
        }
    }
}
