using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Host.Tests;

public class RootRowsTests
{
    [Fact]
    public async Task A_composer_press_runs_the_verb_as_the_actor_who_pressed_never_as_root_and_the_anonymous_rows_show_no_composer()
    {
        using var scratch = new Scratch();
        var repo = Home.RepoAt(scratch.Sub("repo"));
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var rows = new RootRows(home, units, verbs, TimeProvider.System);
        var payload = JsonSerializer.SerializeToElement(new { name = "r", path = repo.Folder });
        var anonymous = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, Actor.Anonymous), Patience.Token);
        Assert.NotNull(anonymous.Refusal);
        Assert.Empty(home.Repositories());
        var root = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, units.Actors.Root), Patience.Token);
        Assert.Null(root.Refusal);
        Assert.Contains("r", home.Repositories().Keys);
        await foreach (var change in rows.Watch(Patience.Token)) if (change is Upserted { Row.Id: var id } && id.StartsWith("composer/", StringComparison.Ordinal)) break;   // root's own rows hold a composer
        Assert.DoesNotContain("composer/", await verbs.RunAsync("rows", [], Actor.Anonymous, Patience.Token));   // the anonymous rows are the units' alone
    }

    [Fact]
    public async Task A_verb_needs_operate_whoever_types_it_a_rule_gives_it_to_a_role_and_rows_need_no_act()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var helper = units.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => verbs.RunAsync("stop", ["l", "why"], helper, Patience.Token));
        Assert.Contains(Acts.Operate, refused.Message);
        Assert.NotNull(await verbs.RunAsync("rows", [], helper, Patience.Token));
        await units.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", Acts.Operate, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), units.Actors.Root, Patience.Token);
        Assert.Equal("no line l (Parameter 'line')", (await Assert.ThrowsAnyAsync<Exception>(() => verbs.RunAsync("stop", ["l", "why"], helper, Patience.Token))).Message);
    }

    [Theory]
    [InlineData("composer/repository", "add", "{\"name\":\"r\"}", "host.refused.folder")]
    [InlineData("composer/ask", "ask", "{\"words\":\"hello\"}", "host.refused.pick.repo")]
    [InlineData("composer/ask", "ask", "{\"repo\":\"repository/none\"}", "host.refused.pick.repo")]
    public async Task A_form_pressed_with_something_missing_is_refused_in_words_that_name_what_is_missing(string row, string verb, string payload, string key)
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        await foreach (var change in rows.Watch(Patience.Token)) if (change is Upserted { Row.Id: "composer/ask" }) break;   // the rows are built
        var refused = await rows.PressAsync(new Daoris.Kernel.Rows.Press(row, verb, JsonDocument.Parse(payload).RootElement, null, units.Actors.Root), Patience.Token);
        Assert.Equal(key, refused.Refusal!.Key);
    }

    [Fact]
    public async Task Words_at_a_repository_with_no_account_ready_are_refused_up_front_naming_the_place_that_mends_it_and_open_no_session()
    {
        using var scratch = new Scratch();
        var repo = Home.RepoAt(scratch.Sub("repo"));
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var rows = new RootRows(home, units, verbs, TimeProvider.System);
        var root = units.Actors.Root;
        Assert.Null((await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", JsonSerializer.SerializeToElement(new { name = "r", path = repo.Folder }), null, root), Patience.Token)).Refusal);
        await foreach (var change in rows.Watch(Patience.Token)) if (change is Upserted { Row.Id: "repository/r" }) break;

        var refused = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/ask", "ask", JsonSerializer.SerializeToElement(new { repo = "repository/r", words = "hello" }), null, root), Patience.Token);

        Assert.Equal(("host.refused.no-account", "settings/accounts"), (refused.Refusal!.Key, refused.Refusal.Args!["opens"]));   // a refusal that names a place offers it
        Assert.DoesNotContain("session/", await verbs.RunAsync("rows", [], root, Patience.Token));
    }

    [Fact]
    public void The_refusal_for_want_of_an_account_names_every_cause_and_not_only_the_one_where_none_is_signed_in()
    {
        var assembly = typeof(Daoris.Host.Home).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var said = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!["host.refused.no-account"];
        Assert.DoesNotContain("signed in yet", said["en"]);   // accounts at their limit are signed in
        Assert.Contains("limit", said["en"]);
        Assert.Contains("上限", said["zh"]);
    }

    [Fact]
    public void A_stalled_subject_is_a_step_Daoris_retries_its_unit_and_its_exception_are_not_sentences_and_the_why_stands_in_the_detail_alone()
    {
        var row = StalledRows.Describe(new StalledSubject("reader", "line/a", 1, DateTimeOffset.UnixEpoch, "a broken handler"));
        Assert.Equal(("host.stalled", null, "host.waits.stalled", "line/a: a broken handler"), (row.Title.Words!.Key, row.Title.Authored, row.WaitsOn!.Words!.Key, row.Detail!.Authored));   // the detail names what stalled, so two stalled rows are told apart
        Assert.Null(row.WaitsOn.Words.Args);   // the subscriber is a unit's name
    }

    [Fact]
    public async Task A_form_says_whether_the_send_cannot_do_without_its_field_and_the_provider_list_is_one_row_per_kind_the_window_can_add_with_no_form()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        var seen = new Dictionary<string, Row>();
        await foreach (var change in rows.Watch(Patience.Token))
        {
            if (change is Upserted { Row: var row }) seen[row.Id] = row;
            if (seen.ContainsKey("composer/account") && seen.ContainsKey("provider/claude-code") && seen.ContainsKey("provider/codex-acp") && seen.ContainsKey("provider/gemini-cli")) break;
        }
        Assert.Equal((true, false), (seen["composer/ask"].Form!.Required, seen["composer/repository"].Form!.Required));   // a repository's name may be left to the folder's
        Assert.Equal((Shape.Providers, null), (seen["composer/account"].Shape, seen["composer/account"].Form));   // no name is asked: the add is the provider and its sign-in
        Assert.Equal(["provider/claude-code", "provider/codex-acp", "provider/gemini-cli"], seen["composer/account"].Children.Order());   // one whose key the owner pastes is one the window adds
        Assert.All(new[] { "provider/claude-code", "provider/codex-acp", "provider/gemini-cli" }, id => Assert.Equal(["install"], seen[id].Acts.Select(a => a.Verb)));   // not installed: install first, then sign in (its sign-in is not offered until the adapter is here)
        var refused = await rows.PressAsync(new Daoris.Kernel.Rows.Press("provider/openai-compatible", "sign-in", null, null, units.Actors.Root), Patience.Token);
        Assert.Equal("host.refused.row", refused.Refusal!.Key);   // a kind no build serves has no row to press
        var early = await rows.PressAsync(new Daoris.Kernel.Rows.Press("provider/claude-code", "sign-in", null, null, units.Actors.Root), Patience.Token);
        Assert.Equal(("host.refused.verb", 0), (early.Refusal!.Key, units.Accounts.List().Count));   // no sign-in before the install, and no account was added for it
    }

    [Fact]
    public async Task An_installed_provider_signed_in_by_a_pasted_key_offers_a_masked_key_and_its_models_and_a_send_with_no_key_adds_nothing()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        new FileStore(home.Folder).Write("toolchain", new Dictionary<string, Daoris.Drivers.ToolEntry> { ["gemini-cli"] = new("@google/gemini-cli", "0.72.1", Path.Combine(scratch.Sub("p"), "gemini")) });
        rows.Refresh();
        var seen = new Dictionary<string, Row>();
        await foreach (var change in rows.Watch(Patience.Token))
        {
            if (change is Upserted { Row: var row }) seen[row.Id] = row;
            if (seen.TryGetValue("provider/gemini-cli", out var g) && g.Form is not null && g.Children.All(seen.ContainsKey)) break;
        }

        var gemini = seen["provider/gemini-cli"];
        Assert.Equal(("sign-in", "key", true, "model"), (gemini.Form!.Send.Verb, gemini.Form.Field, gemini.Form.Confidential, gemini.Form.Pick));   // the key is drawn masked and never shown back
        Assert.Equal(["update"], gemini.Acts.Select(a => a.Verb));   // one Sign in: the form's send, never an act of the row beside it
        Assert.Equal(["gemini-4-neon", "gemini-4-carbon", "gemini-4-hydrogen"], gemini.Children.Select(id => id[(id.LastIndexOf('/') + 1)..]));
        var model = JsonSerializer.SerializeToElement(new { model = gemini.Children[0] });
        var refused = await rows.PressAsync(new Daoris.Kernel.Rows.Press("provider/gemini-cli", "sign-in", model, null, units.Actors.Root), Patience.Token);
        Assert.Equal(("host.refused.field.key", 0), (refused.Refusal!.Key, units.Accounts.List().Count));
    }

    [Fact]
    public async Task The_ask_composer_offers_the_assistant_first_then_the_repositories_as_the_doors_of_an_ask()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        var repo = Home.RepoAt(scratch.Sub("orchard")).Folder;
        home.AddRepository("orchard", repo);
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        var seen = new Dictionary<string, Row>();
        await foreach (var change in rows.Watch(Patience.Token))
        {
            if (change is Upserted { Row: var row }) seen[row.Id] = row;
            if (seen.ContainsKey("composer/ask") && seen.ContainsKey("repository/orchard")) break;
        }
        Assert.Equal(["choice/assistant", "repository/orchard"], seen["composer/ask"].Children);
        Assert.Equal(("choice", "host.choice.assistant"), (seen["choice/assistant"].Kind, seen["choice/assistant"].Title.Words!.Key));
    }

    [Fact]
    public async Task An_act_that_makes_a_row_answers_with_its_id_the_account_a_provider_press_added_and_the_repository_an_add_made()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        new FileStore(home.Folder).Write("toolchain", new Dictionary<string, Daoris.Drivers.ToolEntry> { ["codex-acp"] = new("@example/adapter", "2.12.1", Path.Combine(scratch.Sub("p"), "agent-that-is-not-there")) });
        rows.Refresh();
        await foreach (var change in rows.Watch(Patience.Token))
            if (change is Upserted { Row: { Id: "provider/codex-acp" } row } && row.Acts.Any(a => a.Verb == "sign-in")) break;

        var added = await rows.PressAsync(new Daoris.Kernel.Rows.Press("provider/codex-acp", "sign-in", null, null, units.Actors.Root), Patience.Token);
        Assert.Null(added.Refusal);
        Assert.Equal(units.Accounts.List().Single().Id.Value, added.Made);   // the window brings that account into view

        var repo = Home.RepoAt(scratch.Sub("orchard")).Folder;
        var made = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", JsonSerializer.SerializeToElement(new { name = "orchard", path = repo }), null, units.Actors.Root), Patience.Token);
        Assert.Equal("repository/orchard", made.Made);
    }

    [Fact]
    public async Task An_installed_provider_shows_its_adapter_version_and_offers_update_and_sign_in_and_use_the_machines_own_where_it_keeps_one()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new RootRows(home, units, new Verbs(home, units, () => { }), TimeProvider.System);
        new FileStore(home.Folder).Write("toolchain", new Dictionary<string, Daoris.Drivers.ToolEntry> { ["codex-acp"] = new("@example/adapter", "2.12.1", Path.Combine(scratch.Sub("p"), "agent")) });
        rows.Refresh();
        var seen = new Dictionary<string, Row>();
        await foreach (var change in rows.Watch(Patience.Token))
        {
            if (change is Upserted { Row: var row }) seen[row.Id] = row;
            if (seen.ContainsKey("provider/codex-acp") && seen.ContainsKey("provider/claude-code") && seen["provider/codex-acp"].Acts.Any(a => a.Verb == "update")) break;
        }

        var codex = seen["provider/codex-acp"];
        Assert.Equal(["sign-in", "use-machine", "update"], codex.Acts.Select(a => a.Verb));
        Assert.Equal(("agents.provider.version", "2.12.1"), (codex.WaitsOn!.Words!.Key, codex.WaitsOn.Words.Args!["version"]));
        Assert.Equal(["install"], seen["provider/claude-code"].Acts.Select(a => a.Verb));   // the other kind is still not here
    }
}
