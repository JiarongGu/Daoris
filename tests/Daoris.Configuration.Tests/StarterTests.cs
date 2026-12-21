using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

/// <summary>Starter roles (note 56 G, D39 point 3): templates copied into the person's machine settings the first time a task needs a role and no settings
/// at any scope declare one, never read as settings themselves.</summary>
public sealed class StarterTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Builder = "session=s attempt=1 role=builder", Lead = "session=t attempt=1 role=lead";
    const string TwoMakers = """{ "version": 1, "accounts": { "claude": [{"name":"c1","env":{"HOME":"/c1"}}], "codex": [{"name":"x1","env":{"HOME":"/x1"}}] } }""";

    static async Task<Rig> Running(params (string Name, string Text)[] files) =>
        await Rig.Open(await Rig.Holding(files.Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))));

    static async Task<string?> OnDisk(Rig rig, string name) =>
        await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / name) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    [Fact]
    public async Task The_first_need_of_a_role_copies_the_five_templates_into_the_machine_file_with_a_cast_from_the_signed_in_accounts_and_says_so()
    {
        await using var rig = await Running((Machine, TwoMakers));
        var given = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal(("claude", "c1"), (given.Cast.Provider, given.Cast.Account));
        var told = await rig.Told();
        Assert.Equal(Changed, told.Kind);
        var cause = JsonNode.Parse(told.Body)!["cause"]!;
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], cause["templates"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(Machine, cause["file"]!.GetValue<string>());
        Assert.Equal("s", cause["session"]!.GetValue<string>());   // the session that needed the role, whose task's notes say so
        var file = JsonNode.Parse((await OnDisk(rig, Machine))!)!;
        var roles = file["roles"]!.AsObject();
        Assert.Equal(["builder", "lead", "reader", "reviewer", "writer"], roles.Select(r => r.Key).Order());
        Assert.Equal("codex", roles["reviewer"]!["cast"]!["provider"]!.GetValue<string>());
        Assert.Equal("x1", roles["reviewer"]!["cast"]!["account"]!.GetValue<string>());
        Assert.All(roles, r => Assert.False(string.IsNullOrWhiteSpace(r.Value!["instructions"]!.GetValue<string>())));
        Assert.NotNull(file["accounts"]);
    }

    [Theory]
    [InlineData(true, "reader-model")]
    [InlineData(false, null)]
    public async Task Changing_maker_for_a_starter_never_sends_the_writers_model_to_the_reader(bool alternate, string? expected)
    {
        var settings = JsonNode.Parse(TwoMakers)!;
        settings["defaults"] = JsonNode.Parse("""
            { "cast": { "provider": "claude", "model": "writer-model", "effort": "medium",
              "next": [{ "provider": "codex", "model": "reader-model" }] } }
            """);
        if (!alternate) settings["defaults"]!["cast"]!.AsObject().Remove("next");
        await using var rig = await Running((Machine, settings.ToJsonString()));
        var writer = Given.FromBody((await rig.Served(Prepare, "session=w attempt=1 role=writer")).Body);
        var reader = Given.FromBody((await rig.Served(Prepare, "session=r attempt=1 role=reader")).Body);
        Assert.Equal(("claude", "writer-model", "medium"), (writer.Cast.Provider, writer.Cast.Model, writer.Cast.Effort));
        Assert.Equal(("codex", expected), (reader.Cast.Provider, reader.Cast.Model));
        Assert.Null(reader.Cast.Effort);
    }

    [Fact]
    public async Task Only_the_lead_holds_split_and_wait_and_every_role_keeps_hand_back_and_status()
    {
        await using var rig = await Running((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        var lead = Given.FromBody((await rig.Served(Prepare, Lead)).Body);
        Assert.Equal(Cell.Allow, lead.Doors["split"].Cell);
        Assert.Equal(Cell.Allow, lead.Doors["wait"].Cell);
        foreach (var role in new[] { "builder", "reviewer" })
        {
            var given = Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body);
            Assert.Equal(Cell.Refused, given.Doors["split"].Cell);
            Assert.Equal(Cell.Refused, given.Doors["wait"].Cell);
            Assert.Equal(Cell.Allow, given.Doors["hand_back"].Cell);
            Assert.Equal(Cell.Allow, given.Doors["status"].Cell);
        }
    }

    // A new piece of plain work can build on the project's past work with no edit: the starter writer and reader read it
    // through record, and no other role gains it.
    [Fact]
    public async Task The_starter_writer_and_reader_read_past_work_through_record_and_no_other_role_gains_it()
    {
        await using var rig = await Running((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        foreach (var (role, held) in new[] { ("writer", Cell.Allow), ("reader", Cell.Allow), ("builder", Cell.Refused), ("reviewer", Cell.Refused) })
        {
            var given = Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body);
            Assert.Equal(held, given.Doors["record"].Cell);
            if (held == Cell.Allow) Assert.Contains("record", given.Instructions);
        }
    }

    [Fact]
    public async Task The_preview_shows_a_copied_role_with_the_machine_file_as_its_origin()
    {
        await using var rig = await Running((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        var given = Given.FromBody((await rig.Served(Explain, "role=lead")).Body);
        Assert.Equal(Machine, given.Origins!["instructions"].File);
        Assert.Equal(Machine, given.Origins["doors.split"].File);
        Assert.Equal(Machine, given.Origins["cast.provider"].File);
    }

    [Fact]
    public async Task A_template_prefers_its_maker_else_any_ready_account_and_a_disabled_account_is_not_ready()
    {
        const string onlyClaude = """{ "version": 1, "accounts": { "claude": [{"name":"off","env":{},"enabled":false},{"name":"c2","env":{}}], "codex": [{"name":"x1","env":{},"enabled":false}] } }""";
        await using var rig = await Running((Machine, onlyClaude));
        await rig.Served(Prepare, Builder);
        var roles = JsonNode.Parse((await OnDisk(rig, Machine))!)!["roles"]!;
        foreach (var role in new[] { "lead", "builder", "reviewer" })
            Assert.Equal(("claude", "c2"), (roles[role]!["cast"]!["provider"]!.GetValue<string>(), roles[role]!["cast"]!["account"]!.GetValue<string>()));
    }

    /// <summary>The driver's evidence about each home: the named ones are signed out.</summary>
    sealed class SignedOut(params string[] accounts) : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) =>
            new(null, accounts.Contains(account.Name) ? "signed out" : null, null);
    }

    [Fact]
    public async Task An_account_the_driver_finds_signed_out_is_not_ready_and_the_cast_is_the_first_ready_one_of_any_maker()
    {
        await using var rig = await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(TwoMakers))]), accounts: new SignedOut("c1"));
        await rig.Served(Prepare, Builder);
        var roles = JsonNode.Parse((await OnDisk(rig, Machine))!)!["roles"]!;
        foreach (var role in new[] { "lead", "builder", "reviewer" })
            Assert.Equal(("codex", "x1"), (roles[role]!["cast"]!["provider"]!.GetValue<string>(), roles[role]!["cast"]!["account"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Accounts_the_driver_finds_all_signed_out_leave_the_casts_unfilled_and_nothing_is_copied()
    {
        await using var rig = await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(TwoMakers))]), accounts: new SignedOut("c1", "x1"));
        await rig.Served(Prepare, Builder);
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], JsonNode.Parse((await rig.Told()).Body)!["cause"]!["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(TwoMakers, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_read_of_the_machine_file_that_fails_before_the_copy_leaves_the_prepare_refused_and_the_next_prepare_takes_the_copy()
    {
        await using var rig = await Running((Machine, TwoMakers));
        rig.Platform.FailNextRead("machine.json");
        Assert.Null(Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        Assert.Equal(TwoMakers, await OnDisk(rig, Machine));
        Assert.Equal("claude", Given.FromBody((await rig.Served(Prepare, Lead)).Body).Cast.Provider);
        Assert.Equal("starter", JsonNode.Parse((await rig.Told()).Body)!["cause"]!["is"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_cause_kept_from_a_write_whose_read_failed_is_told_with_the_copy_and_the_copy_is_told_by_its_own_record_too()
    {
        await using var rig = await Running((Machine, TwoMakers), ("settings/workspaces/w.json", """{ "version": 1 }"""));
        rig.Platform.FailReads("w.json", 2);   // the write's reload, then the watch's read of the same save
        var written = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(TwoMakers)}", TwoMakers.Replace("/x1", "/x2"));
        Assert.Equal(Written, written.Kind);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        Assert.Equal("claude", Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        var kept = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal("write", kept["cause"]!["is"]!.GetValue<string>());
        var starter = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal("starter", starter["cause"]!["is"]!.GetValue<string>());
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], starter["cause"]!["templates"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Empty(starter["changed"]!.AsObject());
    }

    [Fact]
    public async Task With_no_ready_account_nothing_is_copied_and_the_role_is_refused_as_before()
    {
        const string signedOut = """{ "version": 1, "accounts": { "claude": [{"name":"off","env":{},"enabled":false}] } }""";
        await using var rig = await Running((Machine, signedOut));
        var given = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Null(given.Cast.Provider);
        Assert.Equal(signedOut, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_cast_that_cannot_be_filled_is_said_once_in_the_record_naming_the_templates_and_why()
    {
        const string signedOut = """{ "version": 1, "accounts": { "claude": [{"name":"off","env":{},"enabled":false}] } }""";
        await using var rig = await Running((Machine, signedOut));
        await rig.Served(Prepare, Builder);
        var told = await rig.Told();
        Assert.Equal(Changed, told.Kind);
        var cause = JsonNode.Parse(told.Body)!["cause"]!;
        Assert.Equal("starter", cause["is"]!.GetValue<string>());
        Assert.Empty(cause["templates"]!.AsArray());
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], cause["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Contains("no ready account", cause["reason"]!.GetValue<string>());
        await rig.Served(Prepare, "session=t attempt=1 role=builder");
        await rig.Edit(Machine, signedOut.Replace("\"enabled\":false", "\"enabled\":true"));
        var next = await rig.Told();
        Assert.Equal("edit", JsonNode.Parse(next.Body)!["cause"]!["is"]!.GetValue<string>());
    }

    [Fact]
    public async Task Roles_on_disk_not_yet_in_force_are_never_replaced_by_a_copy()
    {
        await using var rig = await Running((Machine, TwoMakers));
        var own = TwoMakers.Replace("""{ "version": 1,""", """{ "version": 1, "roles": { "mine": { "cast": { "provider": "claude" } } },""");
        rig.Platform.FailNextRead("machine.json");
        await rig.Edit(Machine, own);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        await rig.Served(Prepare, Builder);
        Assert.Equal(own, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_room_that_declares_its_own_roles_takes_no_copy()
    {
        await using var rig = await Running((Machine, TwoMakers), ("settings/rooms/m.json", """{ "version": 1, "roles": { "mine": { "cast": { "provider": "claude" } } } }"""));
        var given = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=builder room=m")).Body);
        Assert.Null(given.Cast.Provider);
        Assert.Equal(TwoMakers, await OnDisk(rig, Machine));
    }

    [Theory]
    [InlineData("settings/repositories/r.json")]
    [InlineData("settings/workspaces/w.json")]
    public async Task A_scope_that_declares_its_own_roles_takes_no_copy(string declaring)
    {
        await using var rig = await Running((Machine, TwoMakers), (declaring, """{ "version": 1, "roles": { "mine": { "cast": { "provider": "claude" } } } }"""));
        var given = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w repository=r")).Body);
        Assert.Null(given.Cast.Provider);
        Assert.Equal(TwoMakers, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_machine_file_that_declares_its_own_roles_takes_no_copy()
    {
        var machine = TwoMakers.Replace("""{ "version": 1,""", """{ "version": 1, "roles": { "mine": { "cast": { "provider": "claude" } } },""");
        await using var rig = await Running((Machine, machine));
        Assert.Null(Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        Assert.Equal(machine, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_home_with_no_machine_file_says_once_that_the_casts_cannot_be_filled_and_makes_no_file()
    {
        await using var rig = await Running();
        await rig.Served(Prepare, Builder);
        var cause = JsonNode.Parse((await rig.Told()).Body)!["cause"]!;
        Assert.Equal("starter", cause["is"]!.GetValue<string>());
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], cause["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Null(await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task Once_copied_a_role_is_the_persons_a_later_need_changes_none_and_an_undeclared_role_is_refused_as_before()
    {
        await using var rig = await Running((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        await rig.Told();
        var copied = (await OnDisk(rig, Machine))!;
        var mine = JsonNode.Parse(copied)!;
        mine["roles"]!["builder"]!["instructions"] = "Mine.";
        mine["roles"]!.AsObject().Remove("reviewer");
        var edited = mine.ToJsonString();
        await rig.Edit(Machine, edited);
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var given = Given.FromBody((await rig.Served(Prepare, "session=u attempt=1 role=reviewer")).Body);
        Assert.Null(given.Cast.Provider);
        Assert.Equal("Mine.", Given.FromBody((await rig.Served(Prepare, "session=v attempt=1 role=builder")).Body).Instructions);
        Assert.Equal(edited, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task A_grants_file_naming_a_role_is_not_a_declaration_of_one_and_a_home_without_a_machine_file_gets_none()
    {
        await using var bare = await Running();
        Assert.Null(Given.FromBody((await bare.Served(Prepare, Builder)).Body).Cast.Provider);
        Assert.Null(await OnDisk(bare, Machine));
        Assert.Equal("starter", JsonNode.Parse((await bare.Told()).Body)!["cause"]!["is"]!.GetValue<string>());
        const string grants = """{ "version": 1, "roles": { "builder": { "doors": {} } } }""";
        await using var rig = await Running((Machine, TwoMakers), ("settings/machine.grants.json", grants));
        Assert.Equal("claude", Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
    }
}
