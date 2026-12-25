using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

/// <summary>Starter roles (note 56 G, D39 point 3): templates copied into the person's machine settings the first time a task needs a role and no settings
/// at any scope declare one, never read as settings themselves.</summary>
public sealed class StarterTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Builder = "session=s attempt=1 role=builder", Lead = "session=t attempt=1 role=lead";
    // The makers are named by no driver Daoris has: a template knows none of them.
    const string TwoMakers = """{ "version": 1, "accounts": { "alpha": [{"name":"c1","env":{"HOME":"/c1"}}], "beta": [{"name":"x1","env":{"HOME":"/x1"}}] } }""";
    const string ThreeMakers = """{ "version": 1, "accounts": { "gamma": [{"name":"g1","env":{}}], "alpha": [{"name":"a1","env":{}}], "beta": [{"name":"b1","env":{}}] } }""";
    static readonly string[] Working = ["lead", "builder", "writer"], Checking = ["reviewer", "reader"];

    static string Maker(JsonNode roles, string role) => roles[role]!["cast"]!["provider"]!.GetValue<string>();

    static string[] Following(JsonNode roles, string role) =>
        [.. (roles[role]!["cast"]!["next"]?.AsArray() ?? new JsonArray()).Select(c => string.Join('/', c!.AsObject().Select(p => p.Value!.GetValue<string>())))];

    static async Task<JsonNode> CopiedRoles(string machine, IAccountCatalog? accounts = null)
    {
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine))), accounts: accounts);
        await rig.Served(Prepare, Builder);
        return JsonNode.Parse((await rig.OnDisk(Machine))!)!["roles"]!;
    }

    static string Choosing(string? provider, string next, string accounts = ThreeMakers)
    {
        var settings = JsonNode.Parse(accounts)!;
        var cast = new JsonObject { ["next"] = new JsonArray([.. next.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => new JsonObject { ["provider"] = p })]) };
        if (provider is not null) cast["provider"] = provider;
        settings["defaults"] = new JsonObject { ["cast"] = cast };
        return settings.ToJsonString();
    }

    [Theory]
    [InlineData("beta", "gamma,alpha", "beta", "gamma")]
    [InlineData("beta", "alpha,gamma", "beta", "alpha")]
    [InlineData("gamma", "", "gamma", "alpha")]
    [InlineData(null, "", "alpha", "beta")]
    public async Task The_persons_maker_does_the_work_and_the_checking_roles_take_the_next_other_maker_they_listed(string? chosen, string next, string worker, string checker)
    {
        var roles = await CopiedRoles(Choosing(chosen, next));
        Assert.All(Working, role => Assert.Equal(worker, Maker(roles, role)));
        Assert.All(Checking, role => Assert.Equal(checker, Maker(roles, role)));
    }

    [Fact]
    public async Task With_one_maker_ready_every_role_is_cast_on_it_and_the_persons_maker_with_no_ready_account_is_passed_over()
    {
        const string oneReady = """{ "version": 1, "accounts": { "alpha": [{"name":"a1","env":{},"enabled":false}], "beta": [{"name":"b1","env":{}}] } }""";
        var roles = await CopiedRoles(Choosing("alpha", "alpha", oneReady));
        Assert.All([.. Working, .. Checking], role => Assert.Equal("beta", Maker(roles, role)));
    }

    [Fact]
    public async Task The_first_need_of_a_role_copies_the_five_templates_into_the_machine_file_with_a_cast_from_the_signed_in_accounts_and_says_so()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        var given = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal(("alpha", "c1"), (given.Cast.Provider, given.Cast.Account));
        var told = await rig.Told();
        Assert.Equal(Changed, told.Kind);
        var cause = JsonNode.Parse(told.Body)!["cause"]!;
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], cause["templates"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(Machine, cause["file"]!.GetValue<string>());
        Assert.Equal("s", cause["session"]!.GetValue<string>());   // the session that needed the role, whose task's notes say so
        var file = JsonNode.Parse((await rig.OnDisk(Machine))!)!;
        var roles = file["roles"]!.AsObject();
        Assert.Equal(["builder", "lead", "reader", "reviewer", "writer"], roles.Select(r => r.Key).Order());
        Assert.Equal("beta", roles["reviewer"]!["cast"]!["provider"]!.GetValue<string>());
        // The person fixed no account, so none is fixed for them: each maker's other accounts can take the work.
        Assert.All(roles, r => Assert.False(r.Value!["cast"]!["account"]!.GetValue<bool>()));
        Assert.All(roles, r => Assert.False(string.IsNullOrWhiteSpace(r.Value!["description"]!.GetValue<string>())));
        Assert.All(roles, r => Assert.False(string.IsNullOrWhiteSpace(r.Value!["instructions"]!.GetValue<string>())));
        Assert.NotNull(file["accounts"]);
        // What an action is stays with whoever serves it. The file says only who has it.
        Assert.Equal("allow", roles["lead"]!["doors"]!["split"]!.GetValue<string>());
        Assert.False(file.AsObject().ContainsKey("doors"));
    }

    [Fact]
    public async Task An_action_the_person_declared_themselves_goes_to_no_starter_that_does_not_hold_it()
    {
        var settings = JsonNode.Parse(TwoMakers)!;
        settings["doors"] = JsonNode.Parse("""{ "split": { "kind": "act.split@1", "is": "mcp" } }""");
        await using var rig = await Rig.WithSettings((Machine, settings.ToJsonString()));
        await rig.Served(Prepare, Builder);
        async Task<Door> Of(string role) => Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body).Doors["split"];
        Assert.Equal((DoorIs.Mcp, Cell.Allow), ((await Of("lead")).Is, (await Of("lead")).Cell));
        Assert.Equal(Cell.Refused, (await Of("reader")).Cell);
    }

    [Theory]
    [InlineData("false", Verdict.Denied)]
    [InlineData("\"ask\"", Verdict.Held)]
    public async Task Changing_and_stopping_go_with_giving_work_for_a_starter_too_while_they_talk(string split, Verdict expected)
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        await rig.Told();
        await using var agent = rig.Kernel.Attach(Given.FromBody((await rig.Served(Prepare, Lead)).Body).Consumer!.Value);
        async Task Each(Verdict verdict)
        {
            foreach (var door in (string[])["split", "redirect", "stop"]) Assert.Equal((door, verdict), (door, (await agent.SendAsync(new(RuntimeProtocol.Act(door), "t"))).Verdict));
        }
        await Each(Verdict.Admitted);
        var file = JsonNode.Parse((await rig.OnDisk(Machine))!)!;
        file["roles"]!["lead"]!["doors"]!["split"] = JsonNode.Parse(split);
        await rig.Edit(Machine, file.ToJsonString());
        Assert.Equal(Changed, (await rig.Told()).Kind);
        await Each(expected);
    }

    [Theory]
    [InlineData(""" "defaults": { "doors": { "redirect": "ask" } } """, DoorIs.Tool, Cell.Ask)]
    [InlineData(""" "doors": { "redirect": { "kind": "act.redirect@1", "is": "mcp" } }, "defaults": { "doors": { "redirect": "ask" } } """, DoorIs.Mcp, Cell.Ask)]
    [InlineData(""" "doors": { "redirect": { "kind": "act.redirect@1", "is": "mcp" } } """, DoorIs.Mcp, Cell.Allow)]
    public async Task What_the_persons_file_says_of_changing_given_work_stands_as_the_starters_are_copied(string said, DoorIs type, Cell cell)
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers.Replace("\"version\": 1,", "\"version\": 1," + said + ",")));
        await rig.Served(Prepare, Builder);
        foreach (var (role, stop) in new[] { ("lead", Cell.Allow), ("reader", Cell.Refused) })
        {
            var doors = Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body).Doors;
            Assert.Equal((role, type, cell, stop), (role, doors["redirect"].Is, doors["redirect"].Cell, doors["stop"].Cell));
        }
    }

    [Theory]
    [InlineData("""{"next":[{"provider":"gamma","model":"backup"}]}""")]
    [InlineData("""{"provider":"gamma","account":"offline","model":"first","next":[{"provider":"gamma","account":"g1","model":"backup"}]}""")]
    public async Task The_first_ready_alternative_keeps_its_own_model(string choices)
    {
        var settings = JsonNode.Parse(ThreeMakers)!;
        settings["defaults"] = new JsonObject { ["cast"] = JsonNode.Parse(choices) };
        await using var rig = await Rig.WithSettings((Machine, settings.ToJsonString()));
        var writer = Given.FromBody((await rig.Served(Prepare, "session=w attempt=1 role=writer")).Body);
        Assert.Equal(("gamma", "g1", "backup"), (writer.Cast.Provider, writer.Cast.Account, writer.Cast.Model));
    }

    [Theory]
    [InlineData("""[{ "provider": "gamma", "model": "reader-model" }]""", "gamma", "reader-model")]
    [InlineData("""[{ "provider": "beta" }, { "provider": "gamma", "model": "reader-model" }]""", "beta", null)]
    [InlineData(null, "beta", null)]
    public async Task Changing_maker_for_a_starter_never_sends_the_writers_model_to_the_reader(string? next, string maker, string? expected)
    {
        var settings = JsonNode.Parse(ThreeMakers)!;
        settings["defaults"] = JsonNode.Parse("""{ "cast": { "provider": "alpha", "model": "writer-model", "effort": "medium" } }""");
        if (next is not null) settings["defaults"]!["cast"]!["next"] = JsonNode.Parse(next);
        await using var rig = await Rig.WithSettings((Machine, settings.ToJsonString()));
        var writer = Given.FromBody((await rig.Served(Prepare, "session=w attempt=1 role=writer")).Body);
        var reader = Given.FromBody((await rig.Served(Prepare, "session=r attempt=1 role=reader")).Body);
        Assert.Equal(("alpha", "writer-model", "medium"), (writer.Cast.Provider, writer.Cast.Model, writer.Cast.Effort));
        Assert.Equal((maker, expected), (reader.Cast.Provider, reader.Cast.Model));
        Assert.Null(reader.Cast.Effort);
    }

    // Who takes over is the person's own order where they gave one, and otherwise each other maker they signed in. The maker whose work is checked is a
    // checking role's last resort.
    [Theory]
    [InlineData(ThreeMakers, "beta,gamma", "gamma,alpha")]
    [InlineData("""{ "version": 1, "accounts": { "alpha": [{"name":"a1","env":{}}] } }""", "", "")]
    [InlineData("""{ "version": 1, "accounts": { "alpha": [{"name":"a1","env":{}}], "beta": [{"name":"b1","env":{},"enabled":false}] } }""", "", "")]
    [InlineData("""{ "version": 1, "defaults": { "cast": { "provider": "alpha", "next": [] } }, "accounts": { "alpha": [{"name":"a1","env":{}}], "beta": [{"name":"b1","env":{}}] } }""", "", "")]
    [InlineData("""{ "version": 1, "defaults": { "cast": { "provider": "alpha", "next": [{"provider":"gamma","model":"m","account":"g1"}] } }, "accounts": { "gamma": [{"name":"g1","env":{}}], "alpha": [{"name":"a1","env":{}}], "beta": [{"name":"b1","env":{}}] } }""", "gamma/m/g1", "alpha")]
    public async Task A_starter_is_followed_by_the_persons_order_or_by_each_other_maker_ready(string machine, string writer, string reader)
    {
        static string[] Names(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var roles = await CopiedRoles(machine);
        Assert.Equal(Names(writer), Following(roles, "writer"));
        Assert.Equal(Names(reader), Following(roles, "reader"));
    }

    [Fact]
    public async Task An_account_the_person_fixed_is_neither_replaced_nor_followed_by_one_they_did_not_list()
    {
        const string accounts = """ "accounts": { "alpha": [{"name":"a1","env":{}},{"name":"a2","env":{}}], "beta": [{"name":"b1","env":{}}] } }""";
        const string pin = """{ "version": 1, "defaults": { "cast": { "provider": "alpha", "account": "a1" } }""";
        var roles = await CopiedRoles(pin + "," + accounts);
        Assert.All([.. Working, .. Checking], role =>
        {
            Assert.Equal(("alpha", "a1"), (Maker(roles, role), roles[role]!["cast"]!["account"]!.GetValue<string>()));
            Assert.Empty(Following(roles, role));
        });
        Assert.Null(await CopiedRoles(pin + "," + accounts, new SignedOut("a1")));
        // Fixed in one workspace, it would take the machine's order there, so the templates give none.
        await using var rig = await Rig.WithSettings((Machine, """{ "version": 1,""" + accounts), ("settings/workspaces/w.json", pin + " }"));
        await rig.Served(Prepare, Builder);
        Assert.Empty(Following(JsonNode.Parse((await rig.OnDisk(Machine))!)!["roles"]!, "writer"));
    }

    // The makers cannot read without writing, all but the ones named.
    sealed class Readers(params string[] able) : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) => new(null, null, null);
        public bool Carries(Cast cast, OwnRules own, bool readOnly) => !readOnly || able.Contains(cast.Provider!);
    }

    [Theory]
    [InlineData("gamma", "gamma", "")]
    [InlineData("gamma,alpha", "gamma", "alpha")]
    [InlineData("alpha", "alpha", "")]
    public async Task A_checking_role_is_given_only_makers_that_can_read_without_writing(string able, string maker, string next)
    {
        var roles = await CopiedRoles(ThreeMakers, new Readers(able.Split(',')));
        Assert.All(Checking, role => Assert.Equal((maker, next), (Maker(roles, role), string.Join(',', Following(roles, role)))));
        Assert.Equal(["beta", "gamma"], Following(roles, "writer"));
    }

    [Fact]
    public async Task No_read_only_maker_leaves_the_readings_unfilled_without_losing_the_workers()
    {
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(TwoMakers))), accounts: new Readers([]));
        await rig.Served(Prepare, Builder);
        var roles = JsonNode.Parse((await rig.OnDisk(Machine))!)!["roles"]!.AsObject();
        Assert.Equal(Working, roles.Select(r => r.Key));
        Assert.All(roles, role => Assert.All(role.Value!["delegates"]!.AsArray(),
            link => Assert.True(roles.ContainsKey(link!["role"]!.GetValue<string>()))));
        var cause = JsonNode.Parse((await rig.Told()).Body)!["cause"]!;
        Assert.Equal(Checking, cause["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    // They are signed in, so the person is not sent to sign in again.
    [Fact]
    public async Task Makers_that_are_ready_and_can_take_no_role_are_named_with_what_to_try()
    {
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(TwoMakers))), accounts: new Unable());
        await rig.Served(Prepare, Builder);
        var reason = JsonNode.Parse((await rig.Told()).Body)!["cause"]!["reason"]!.GetValue<string>();
        Assert.Equal("alpha and beta are ready but cannot take one as the settings stand, which most often means a model has to be named for them", reason);
    }

    sealed class Unable : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) => new(null, null, null);
        public bool Carries(Cast cast, OwnRules own, bool readOnly) => false;
    }

    [Fact]
    public async Task The_starters_hand_parts_to_one_another_where_they_work_and_to_any_project()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        var given = Given.FromBody((await rig.Served(Prepare, "session=w attempt=1 role=writer workspace=garden")).Body);
        Assert.Equal(["garden/writer", "garden/reader", Delegate.ProjectsTarget(null, "builder")!, Delegate.ProjectsTarget(null, "writer")!],
            ((Daoris.Kernel.Value.Texts)rig.Opened().Single(c => c.Ended is null).Attrs["delegates"]!).V.ToArray());
        Assert.Contains("- reader in garden: Reads a result against the request", given.Instructions);
        Assert.True(given.ReviseOnce);
        Assert.DoesNotContain("(no description)", given.Instructions);
    }

    [Fact]
    public async Task A_starter_does_not_override_the_persons_revision_policy()
    {
        var settings = JsonNode.Parse(TwoMakers)!;
        settings["defaults"] = new JsonObject { ["reviseOnce"] = false };
        var roles = await CopiedRoles(settings.ToJsonString());
        Assert.Null(roles["writer"]!["reviseOnce"]);
    }

    // Each gets record: whoever plans, makes or checks looks up what was decided before (note 209). A role that checks hands nothing on.
    [Theory]
    [InlineData("lead", Cell.Allow, Cell.Allow)]
    [InlineData("builder", Cell.Allow, Cell.Allow)]
    [InlineData("reviewer", Cell.Refused, Cell.Allow)]
    [InlineData("writer", Cell.Allow, Cell.Allow)]
    [InlineData("reader", Cell.Refused, Cell.Allow)]
    public async Task A_starter_gets_its_own_doors_and_keeps_the_built_ins(string role, Cell delegation, Cell record)
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        var given = Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body);
        Assert.All(["split", "redirect", "stop", "hand_over", "learn"], door => Assert.Equal(delegation, given.Doors[door].Cell));
        Assert.Equal(role == "lead" ? Cell.Allow : Cell.Refused, given.Doors["wait"].Cell);
        Assert.Equal(Cell.Allow, given.Doors["hand_back"].Cell);
        Assert.Equal(Cell.Allow, given.Doors["status"].Cell);
        Assert.Equal(record, given.Doors["record"].Cell);
        if (record == Cell.Allow) Assert.Contains("record", given.Instructions);
    }

    [Fact]
    public async Task The_preview_shows_a_copied_role_with_the_machine_file_as_its_origin()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        var given = Given.FromBody((await rig.Served(Explain, "role=lead")).Body);
        Assert.Equal(Machine, given.Origins!["instructions"].File);
        Assert.Equal(Machine, given.Origins["doors.split"].File);
        Assert.Equal(Machine, given.Origins["cast.provider"].File);
    }

    [Theory]
    [InlineData(false, "alpha", "c2")]
    [InlineData(true, "beta", "x1")]
    public async Task A_template_falls_back_to_the_first_ready_account_after_disabled_or_signed_out_homes(bool signedOut, string provider, string account)
    {
        const string onlyAlpha = """{ "version": 1, "accounts": { "alpha": [{"name":"off","env":{},"enabled":false},{"name":"c2","env":{}}], "beta": [{"name":"x1","env":{},"enabled":false}] } }""";
        var files = await Rig.Holding((Machine, Encoding.UTF8.GetBytes(signedOut ? TwoMakers : onlyAlpha)));
        await using var rig = await Rig.Open(files, accounts: signedOut ? new SignedOut("c1") : null);
        foreach (var role in new[] { "lead", "builder", "reviewer" })
        {
            var cast = Given.FromBody((await rig.Served(Prepare, $"session={role} attempt=1 role={role}")).Body).Cast;
            Assert.Equal((provider, account), (cast.Provider, cast.Account));
        }
    }

    /// <summary>The driver's evidence about each home: the named ones are signed out.</summary>
    [Fact]
    public async Task The_chosen_account_must_offer_the_model_it_will_run()
    {
        const string machine = """
            {"version":1,"defaults":{"cast":{"provider":"alpha","model":"full"}},
             "accounts":{"alpha":[{"name":"day","env":{}},{"name":"night","env":{}}]}}
            """;
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine))), accounts: new Models());
        var reply = await rig.Served(Prepare, Builder);
        Assert.False(string.IsNullOrEmpty(reply.Body), reply.Text);
        var cast = Given.FromBody(reply.Body).Cast;
        Assert.Equal(("night", "full"), (cast.Account, cast.Model));
    }

    sealed class Models : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) =>
            new(null, account.Name == "day" && model == "full" ? "not offered" : null, null);
    }

    sealed class SignedOut(params string[] accounts) : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) =>
            new(null, accounts.Contains(account.Name) ? "signed out" : null, null);
    }

    /// <summary>The driver of the provider named has no sign-in: it runs with no account at all.</summary>
    sealed class NoSignIn(string provider) : IAccountCatalog
    {
        public void Configure(AccountSettings settings) { }
        public AccountCheck Check(string provider, Account account, string? model) => new(null, null, null);
        public bool ReadyWithoutAccount(string name, string? model) => name == provider;
    }

    [Theory]
    [InlineData("local", true)]
    [InlineData("alpha", false)]
    public async Task A_chosen_maker_with_no_sign_in_fills_the_templates_with_no_account_and_one_that_signs_in_is_never_assumed_ready(
        string chosen, bool filled)
    {
        var machine = $$"""{ "version": 1, "defaults": { "cast": { "provider": "{{chosen}}" } } }""";
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine))), accounts: new NoSignIn("local"));
        await rig.Served(Prepare, Builder);
        var roles = JsonNode.Parse((await rig.OnDisk(Machine))!)!["roles"];
        Assert.Equal(filled, roles is not null);
        if (!filled) return;
        var lead = Given.FromBody((await rig.Served(Prepare, Lead)).Body);
        Assert.Equal(("local", null), (lead.Cast.Provider, lead.Cast.Account));
        Assert.All([.. Working, .. Checking], role => Assert.Equal("local", Maker(roles!, role)));
    }

    [Fact]
    public async Task Accounts_the_driver_finds_all_signed_out_leave_the_casts_unfilled_and_nothing_is_copied()
    {
        await using var rig = await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(TwoMakers))]), accounts: new SignedOut("c1", "x1"));
        await rig.Served(Prepare, Builder);
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], JsonNode.Parse((await rig.Told()).Body)!["cause"]!["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(TwoMakers, await rig.OnDisk(Machine));
    }

    [Fact]
    public async Task A_read_of_the_machine_file_that_fails_before_the_copy_leaves_the_prepare_refused_and_the_next_prepare_takes_the_copy()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        rig.Platform.FailNextRead("machine.json");
        Assert.Null(Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        Assert.Equal(TwoMakers, await rig.OnDisk(Machine));
        Assert.Equal("alpha", Given.FromBody((await rig.Served(Prepare, Lead)).Body).Cast.Provider);
        Assert.Equal("starter", JsonNode.Parse((await rig.Told()).Body)!["cause"]!["is"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_cause_kept_from_a_write_whose_read_failed_is_told_with_the_copy_and_the_copy_is_told_by_its_own_record_too()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers), ("settings/workspaces/w.json", """{ "version": 1 }"""));
        rig.Platform.FailReads("w.json", 2);   // the write's reload, then the watch's read of the same save
        var written = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(TwoMakers)}", TwoMakers.Replace("/x1", "/x2"));
        Assert.Equal(Written, written.Kind);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        Assert.Equal("alpha", Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        var kept = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal("write", kept["cause"]!["is"]!.GetValue<string>());
        var starter = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal("starter", starter["cause"]!["is"]!.GetValue<string>());
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], starter["cause"]!["templates"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Empty(starter["changed"]!.AsObject());
    }

    [Fact]
    public async Task With_no_ready_account_nothing_is_copied_the_role_is_refused_and_why_is_said_once_naming_the_templates()
    {
        const string signedOut = """{ "version": 1, "accounts": { "alpha": [{"name":"off","env":{},"enabled":false}] } }""";
        await using var rig = await Rig.WithSettings((Machine, signedOut));
        Assert.Null(Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        Assert.Equal(signedOut, await rig.OnDisk(Machine));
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
    public async Task A_revision_policy_on_disk_wins_even_before_it_is_in_force()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        var settings = JsonNode.Parse(TwoMakers)!;
        settings["defaults"] = new JsonObject { ["reviseOnce"] = false };
        rig.Platform.FailNextRead("machine.json");
        await rig.Edit(Machine, settings.ToJsonString());
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        await rig.Served(Prepare, Builder);
        var file = JsonNode.Parse((await rig.OnDisk(Machine))!)!;
        Assert.False(file["defaults"]!["reviseOnce"]!.GetValue<bool>());
        Assert.Null(file["roles"]!["writer"]!["reviseOnce"]);
    }

    [Fact]
    public async Task Roles_on_disk_not_yet_in_force_are_never_replaced_by_a_copy()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        var own = TwoMakers.Replace("""{ "version": 1,""", """{ "version": 1, "roles": { "mine": { "cast": { "provider": "alpha" } } },""");
        rig.Platform.FailNextRead("machine.json");
        await rig.Edit(Machine, own);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        await rig.Served(Prepare, Builder);
        Assert.Equal(own, await rig.OnDisk(Machine));
    }

    [Theory]
    [InlineData("settings/rooms/m.json", " room=m")]
    [InlineData("settings/repositories/r.json", " workspace=w repository=r")]
    [InlineData("settings/workspaces/w.json", " workspace=w repository=r")]
    [InlineData(Machine, "")]
    public async Task A_scope_that_declares_its_own_roles_takes_no_copy(string declaring, string place)
    {
        const string roles = """{ "version": 1, "roles": { "mine": { "cast": { "provider": "alpha" } } },""";
        var machine = declaring == Machine ? TwoMakers.Replace("""{ "version": 1,""", roles) : TwoMakers;
        await using var rig = declaring == Machine ? await Rig.WithSettings((Machine, machine))
            : await Rig.WithSettings((Machine, TwoMakers), (declaring, roles.TrimEnd(',') + " }"));
        var given = Given.FromBody((await rig.Served(Prepare, Builder + place)).Body);
        Assert.Null(given.Cast.Provider);
        Assert.Equal(machine, await rig.OnDisk(Machine));
    }

    [Fact]
    public async Task A_home_with_no_machine_file_says_once_that_the_casts_cannot_be_filled_and_makes_no_file()
    {
        await using var rig = await Rig.WithSettings();
        Assert.Null(Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
        var cause = JsonNode.Parse((await rig.Told()).Body)!["cause"]!;
        Assert.Equal("starter", cause["is"]!.GetValue<string>());
        Assert.Equal(["lead", "builder", "reviewer", "writer", "reader"], cause["unfilled"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Null(await rig.OnDisk(Machine));
    }

    [Fact]
    public async Task Once_copied_a_role_is_the_persons_a_later_need_changes_none_and_an_undeclared_role_is_refused_as_before()
    {
        await using var rig = await Rig.WithSettings((Machine, TwoMakers));
        await rig.Served(Prepare, Builder);
        await rig.Told();
        var copied = (await rig.OnDisk(Machine))!;
        var mine = JsonNode.Parse(copied)!;
        mine["roles"]!["builder"]!["instructions"] = "Mine.";
        mine["roles"]!.AsObject().Remove("reviewer");
        var edited = mine.ToJsonString();
        await rig.Edit(Machine, edited);
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var given = Given.FromBody((await rig.Served(Prepare, "session=u attempt=1 role=reviewer")).Body);
        Assert.Null(given.Cast.Provider);
        // The person's words stand whole, and the colleagues the role still names follow them.
        Assert.StartsWith("Mine.\n\nYou may hand parts", Given.FromBody((await rig.Served(Prepare, "session=v attempt=1 role=builder")).Body).Instructions);
        Assert.Equal(edited, await rig.OnDisk(Machine));
    }

    [Fact]
    public async Task A_grants_file_naming_a_role_is_not_a_declaration_of_one()
    {
        const string grants = """{ "version": 1, "roles": { "builder": { "doors": {} } } }""";
        await using var rig = await Rig.WithSettings((Machine, TwoMakers), ("settings/machine.grants.json", grants));
        Assert.Equal("alpha", Given.FromBody((await rig.Served(Prepare, Builder)).Body).Cast.Provider);
    }
}
