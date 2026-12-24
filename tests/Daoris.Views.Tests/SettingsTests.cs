using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Tests;
using Xunit;
using Daoris.Runtime.Protocol;

namespace Daoris.Views.Tests;

public sealed class SettingsTests
{
    static async Task<Message> Press(Rig rig, string scope, string? text = null, string replaces = "", Attrs? options = null)
    {
        var answer = await rig.Window.CallAsync(new(text is null ? ConfigurationService.ReadScope : ConfigurationService.Write, "window")
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1), Body = text ?? "",
            Attrs = (options ?? Attrs.None).With("scope", scope).With("workspace", "w").With("replaces", replaces),
        }, cancel: Patience.Token);
        return answer.Reply!.Message;
    }

    static async Task<SettingsView> Read(Rig rig, string scope, Attrs? options = null) =>
        SettingsView.Read((await Press(rig, scope, options: options)).Body);

    static string Replace(object payload) =>
        SettingsEdit.Replacement(new("settings", 1, "write", JsonSerializer.SerializeToElement(payload), "save"));

    [Fact]
    public void A_cast_edit_writes_automatic_over_an_inherited_pin_and_preserves_adjacent_settings()
    {
        var edit = new RoleCast("build.web", new("new", "exact"), [new("other", "backup", Account: "day")]);
        var text = Replace(new
        {
            kind = "cast", text = JsonSerializer.Serialize(edit, Messages.Json),
            path = new[] { "roles", edit.Role, "cast" },
            source = """{"version":1,"roles":{"build.web":{"instructions":"keep"}}}""",
        });
        var file = SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine);
        var block = file.Roles[edit.Role!];
        Assert.True(block.Automatic);
        Assert.Equal(edit.Cast, block.Cast);
        Assert.Equal(edit.Next, block.Next!.Value);
        Assert.Equal("keep", block.Instructions);
    }

    [Fact]
    public void A_whole_role_is_saved_at_once_with_its_cast_as_the_cast_editor_writes_it_and_the_others_untouched()
    {
        var cast = new RoleCast(null, new("new", "exact"), [new("other")]);
        string Save(object role) => Replace(new
        {
            kind = "role", text = JsonSerializer.Serialize(role, Messages.Json), path = new[] { "roles", "release.notes" },
            source = """{"version":1,"doors":{"split":{"kind":"act.split@1","is":"tool"}},"roles":{"builder":{"instructions":"keep"}}}""",
        });
        var file = SettingsFile.Read(Host.Wiring.Core, Save(new
        {
            description = "Writes release notes.", instructions = "Read the changes.\nSay what a user notices.", delegates = new[] { new { role = "builder" } },
            doors = new { split = "allow" }, cast = new { cast.Cast, cast.Next },
        }), Scope.Machine);
        var role = file.Roles["release.notes"];
        Assert.Equal(("Writes release notes.", "Read the changes.\nSay what a user notices.", true), (role.Description, role.Instructions, role.Automatic));
        Assert.Equal(cast.Cast, role.Cast);
        Assert.Equal(cast.Next, role.Next!.Value);
        Assert.Equal("keep", file.Roles["builder"].Instructions);
        Assert.Throws<JsonException>(() => Save("words"));
    }

    [Fact]
    public void Whom_a_role_hands_work_to_and_whether_it_may_are_saved_at_once_and_the_rest_of_it_stays()
    {
        static Block Save(object value, bool reset = false, string doors = """{"learn":"ask"}""") => SettingsFile.Read(Host.Wiring.Core, Replace(new
        {
            kind = "handing", reset, text = JsonSerializer.Serialize(value), path = new[] { "roles", "lead", "delegates" },
            source = """{"version":1,"roles":{"lead":{"instructions":"keep","delegates":[{"role":"old"}],"doors":DOORS}}}""".Replace("DOORS", doors),
        }), Scope.Machine).Roles["lead"];
        var guide = new[] { new { role = "guide", workspace = "mountain" } };
        var lead = Save(new { delegates = guide, split = "allow" });
        Assert.Equal(new Daoris.Configuration.Delegate("guide", "mountain"), Assert.Single(lead.Delegates!.Value));
        Assert.Equal((Cell.Allow, Cell.Ask, "keep"), (lead.Doors["split"].Cell, lead.Doors["learn"].Cell, lead.Instructions));
        // Where the person did not touch the action the file goes on saying nothing of it, so a wider choice still holds.
        Assert.DoesNotContain("split", Save(new { delegates = guide }).Doors.Keys);
        // The permission that came with the colleagues goes with the last of them, and what stood before it holds again.
        const string given = """{"learn":"ask","split":"allow"}""";
        var alone = Save(new { delegates = Array.Empty<object>(), split = (string?)null }, doors: given);
        Assert.Equal((0, "learn"), (alone.Delegates!.Value.Length, Assert.Single(alone.Doors.Keys)));
        var reset = Save(new { delegates = Array.Empty<object>(), split = (string?)null }, reset: true, given);
        Assert.Equal((null, "learn"), (reset.Delegates, Assert.Single(reset.Doors.Keys)));
        Assert.Throws<JsonException>(() => Save("words"));
    }

    // The page suggests a permission only where nobody said anything, so the reading has to tell a refusal somebody wrote from the built-in one.
    [Theory]
    [InlineData("""{"version":1,"roles":{"lead":{}}}""", "", "false")]
    [InlineData("""{"version":1,"defaults":{"doors":{"split":false}},"roles":{"lead":{}}}""", "settings/machine.json defaults.doors.split", "false")]
    [InlineData("""{"version":1,"defaults":{"doors":{"split":"ask"}},"roles":{"lead":{}}}""", "settings/machine.json defaults.doors.split", "ask")]
    [InlineData("""{"version":1,"roles":{"lead":{"doors":{"split":false}}}}""", "settings/machine.json roles.lead.doors.split", "false")]
    public async Task A_project_reads_who_refused_an_action_and_an_unsaid_one_names_no_file(string machine, string said, string value)
    {
        await using var rig = await Rig.Open(machine);
        var row = (await Read(rig, "workspaces/w")).Settings.Single(r => r.Key == "roles.lead.doors.split");
        Assert.Equal((said, value), (row.Effective.File.Length == 0 ? "" : $"{row.Effective.File} {row.Effective.Path}", row.Effective.Value));
    }

    [Fact]
    public async Task Clearing_a_roles_model_survives_a_scope_write_and_reread_without_changing_the_wider_choice()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"roles":{"builder":{"cast":{"provider":"first","model":"large"}}}}
            """);
        const string scope = "workspaces/w";
        var before = await Read(rig, scope);
        var role = before.Casts.Single(c => c.Role == "builder");
        Assert.Equal("large", role.Cast.Model);
        var edit = role with { Cast = role.Cast with { Model = null } };
        var text = Replace(new
        {
            kind = "cast", text = JsonSerializer.Serialize(edit, Messages.Json),
            path = new[] { "roles", role.Role, "cast" }, source = """{"version":1}""",
        });
        Assert.Equal(ConfigurationService.Written, (await Press(rig, scope, text, before.Hash)).Kind);
        var saved = await Read(rig, scope);
        Assert.Equal(edit.Cast, saved.Casts.Single(c => c.Role == role.Role).Cast);
        var model = saved.Settings.Single(s => s.Key == "roles.builder.cast.model");
        Assert.Equal("false", model.Json);
        Assert.Equal(Contribution.Removes, model.Declarations.Last().Effect);
        Assert.Equal(role.Cast, (await Read(rig, "machine")).Casts.Single(c => c.Role == role.Role).Cast);
    }

    [Fact]
    public async Task Roles_show_the_pin_and_ordered_whole_casts_but_never_turn_an_automatic_choice_into_a_pin()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"accounts":{"first":[{"name":"day","env":{}},{"name":"night","env":{}}]},
             "defaults":{"cast":{"provider":"first","model":"large","account":"night","effort":"high"}},
             "roles":{"builder":{"cast":{"account":false,"effort":false,"model":"small","next":[
               {"provider":"second","account":"day","model":"special"},{"provider":"first","model":"large"}]}}}}
            """);
        var view = await Read(rig, "machine");
        Assert.Empty(view.Problems);
        Assert.Equal("night", view.Casts.Single(c => c.Role is null).Cast.Account);
        var builder = view.Casts.Single(c => c.Role == "builder");
        Assert.Equal(new Cast("first", "small"), builder.Cast);
        Assert.Equal([new Cast("second", "special", Account: "day"), new Cast("first", "large")], builder.Next);
        Assert.Equal("day", view.Settings.Single(r => r.Key == "roles.builder.cast.account").Effective.Value);
    }

    [Fact]
    public async Task Permissions_explains_the_publication_and_a_literal_request_with_the_deciding_rules_and_their_sources()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"doors":{"post":{"kind":"act.*","is":"tool"},"batch":{"kind":"act.p*","is":"own"}},
             "roles":{"a.b":{"doors":{"batch":"ask"}}}}
            """);
        var path = Hal.FilePath.Parse("/work/limits.json");
        await rig.Files.CreateFolderAsync(path.Parent!.Value);
        await rig.Files.WriteWholeAsync(path, """{"rules":{"act.post@1":false}}"""u8.ToArray());
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w",
            """{"version":1,"outsideRules":["/work/limits.json"]}""")).Kind);
        var view = await Read(rig, "rooms/r", Attrs.None.With("permissionRole", "a.b").With("requestKind", "act.p*"));
        var sheet = view.Permissions!;
        var door = sheet.Doors.Single(d => d.Name == "post");
        Assert.Equal(("act.post@1", Cell.Refused), (door.Decision!.Kind, door.Decision.Verdict));
        var rule = Assert.Single(door.Decision.By);
        Assert.Equal(path.Text, rule.Source!.File);
        Assert.True(sheet.Doors.Single(d => d.Name == rule.Name).Constraint);
        Assert.Equal(Cell.Ask, sheet.Request!.Verdict);
        Assert.Equal("roles.a.b.doors.batch", Assert.Single(sheet.Request.By).Source!.Path);
        Assert.Equal(new[] { "roles", "a.b", "doors", "post" }, view.Settings.Single(r => r.Key == "roles.a.b.doors.post").Path);
        var defaults = await Read(rig, "machine", Attrs.None.With("permissionRole", "").With("requestKind", ConfigurationService.Grant));
        var reserved = defaults.Permissions!.Request!;
        Assert.Equal(Cell.Refused, reserved.Verdict);
        Assert.NotEmpty(reserved.By);
        Assert.All(reserved.By, r => Assert.True(r.Charter < 0 && r.Kind == ConfigurationService.Grant));
    }

    [Fact]
    public async Task An_approval_cannot_replace_a_different_declaration_even_when_the_grants_file_has_not_changed()
    {
        await using var rig = await Rig.Open("""{"version":1,"doors":{"post":{"kind":"act.post@1","is":"tool"}}}""");
        var before = await Read(rig, "workspaces/w.grants");
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w",
            """{"version":1,"doors":{"post":{"kind":"act.*","is":"own"}}}""")).Kind);
        var refused = await Press(rig, before.Selected.Id,
            """{"version":1,"roles":{"reader":{"doors":{"post":{"kind":"act.post@1","is":"tool"}}}}}""",
            before.Hash, Attrs.None.With("revision", before.Revision));
        Assert.Equal(ConfigurationService.Refused, refused.Kind);
        var after = await Read(rig, before.Selected.Id);
        Assert.Contains(after.Revision, refused.Text);
        Assert.Equal(before.Hash, after.Hash);
    }

    static async Task<Handle> Writer(Rig rig, string session)
    {
        var prepared = await rig.Window.CallAsync(new(ConfigurationService.Prepare, session)
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1),
            Attrs = Attrs.None.With("session", session).With("attempt", 1).With("role", "writer"),
        }, cancel: Patience.Token);
        return rig.Attach(Given.FromBody(prepared.Reply!.Message.Body).Consumer!.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revocation_waits_for_the_other_session_still_using_the_grant_even_across_unrelated_changes(bool release)
    {
        var clock = new Testing.FakeClock();
        var blocked = clock.Now.AddSeconds(1);
        var store = new Rig.Recorded { Deny = Kinds.ConsumerAttrs, DenyWhen = [
            new("msg.subject", Op.Eq, Value.Of("second")), new("now", Op.Eq, Value.Of(blocked.ToUnixTimeMilliseconds()))] };
        using var views = new ViewService(store.Broadcasts);
        await using var rig = await Rig.Open(store, """
            {"version":1,"roles":{"builder":{}},"doors":{"post":{"kind":"act.post@1","is":"tool"}},"defaults":{"doors":{"post":"ask"}}}
            """, null, [], clock: clock, history: RestartTests.Follow(views.Watch)).WaitAsync(Patience.Token);
        await using var owner = await Writer(rig, "first");
        await using var other = await Writer(rig, "second");
        Assert.Equal(Verdict.Held, (await owner.SendAsync(new("act.post@1", "first")).WaitAsync(Patience.Token)).Verdict);
        var card = await rig.Asked();
        await rig.Answer(card, "always", "machine");
        await rig.Until(m => m.Message.Kind == ConfigurationService.Grant);
        const string scope = "machine.grants", empty = """{"version":1}""";
        var grants = await Read(rig, scope);
        clock.Now = blocked;
        Assert.Equal(ConfigurationService.Written, (await Press(rig, scope, empty, grants.Hash)).Kind);
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "rooms/elsewhere", empty)).Kind);
        var changes = await rig.Until(m => m.Message.Kind == ConfigurationService.Changed && m.Message.Body.Contains("elsewhere"));
        var rejected = changes.Last(Rig.Written(ConfigurationService.Rejected, "second")).Message.Text!;
        Assert.Equal(Verdict.Admitted, (await other.SendAsync(new("act.post@1", "second")).WaitAsync(Patience.Token)).Verdict);
        var rows = views.Open(new("settings")).Rows;
        var receipt = rows.Single(r => r.Receipt != null).Receipt!;
        Assert.Empty(receipt.Revocations);
        var warning = rows.Single(r => r.Id == "settings").Text;
        Assert.Equal(rejected, warning);
        Assert.Equal(new RetainedGrant("post", "second", rejected), Assert.Single(receipt.Retained));

        if (release)
        {
            var end = await rig.Window.CallAsync(new(ConfigurationService.Release, "second")
            {
                Request = true, Deadline = clock.Now.AddMinutes(1), Attrs = Attrs.None.With("session", "second").With("attempt", 1),
            }, cancel: Patience.Token);
            Assert.Equal(ConfigurationService.Released, end.Reply!.Message.Kind);
        }
        else
        {
            clock.Now = blocked.AddSeconds(1);
            // Retry the very same revision. There need not be another edit to a grants file.
            var again = await Read(rig, scope);
            Assert.Equal(ConfigurationService.Written, (await Press(rig, scope, empty, again.Hash)).Kind);
            Assert.Equal(Verdict.Held, (await other.SendAsync(new("act.post@1", "second")).WaitAsync(Patience.Token)).Verdict);
        }
        var recovered = (await rig.Until(m => m.Seq > changes[^1].Seq && m.Message.Kind == ConfigurationService.Changed))[^1];
        rows = views.Open(new("settings")).Rows;
        Assert.Null(rows.Single(r => r.Id == "settings").Text);
        var updated = rows.Single(r => r.Receipt != null).Receipt!;
        Assert.Equal(recovered.Seq, Assert.Single(updated.Revocations).Seq);
        Assert.Empty(updated.Retained);
        using var replay = new ViewService(store.Broadcasts);
        await using var restarted = await rig.Restart(history: RestartTests.Follow(replay.Watch));
        var same = replay.Open(new("settings")).Rows.Single(r => r.Receipt?.Card.Seq == card.Message.Seq).Receipt!;
        Assert.Equal(updated.Revocations, same.Revocations);
    }

    [Fact]
    public async Task Revoking_one_of_two_matching_rules_rejudges_a_held_request_and_survives_replay()
    {
        var store = new Rig.Recorded();
        using var live = new ViewService(store.Broadcasts);
        await using var rig = await Rig.Open(store, """
            {"version":1,"doors":{"post":{"kind":"act.post@1","is":"tool"},"all":{"kind":"act.*","is":"own"},
             "send":{"kind":"act.send@1","is":"tool"}},"defaults":{"doors":{"post":"ask","all":"ask","send":"ask"}}}
            """, null, [], history: RestartTests.Follow(live.Watch)).WaitAsync(Patience.Token);
        await using var agent = await Writer(rig, "s");
        Task<Sent> Send() => agent.SendAsync(new("act.post@1", "s")).WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Held, (await Send()).Verdict);
        var card = await rig.Asked();
        rig.Clock.Now += TimeSpan.FromSeconds(2);
        await rig.Answer(card, "always", "machine");
        await rig.Until(m => m.Message.Kind == ConfigurationService.Grant);
        Assert.Empty(live.Open(new("settings")).Rows.Single(r => r.Receipt != null).Receipt!.Revocations);
        Assert.Equal(Verdict.Admitted, (await Send()).Verdict);
        var held = await agent.SendAsync(new("act.send@1", "s")).WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Held, held.Verdict);
        var waiting = await rig.Asked(card.Message.Seq);
        Assert.Equal(["send"], Permission.Live(waiting).Doors);
        const string scope = "machine.grants";
        var file = await Read(rig, scope);
        var edit = Replace(new
        {
            source = file.Text, path = file.Settings.Single(r => r.Key == "roles.writer.doors.all").Path, reset = true,
        });
        rig.Clock.Now += TimeSpan.FromSeconds(2);
        Assert.Equal(ConfigurationService.Written, (await Press(rig, scope, edit, file.Hash)).Kind);
        await rig.Answer(waiting, "once");
        var fresh = await rig.Asked(waiting.Message.Seq);
        Assert.Equal(held.Seq, Permission.Live(fresh).Held);
        Assert.Equal(["all", "send"], Permission.Live(fresh).Doors.Order());
        await rig.Answer(fresh, "refuse");
        await rig.Until(m => m.Message.Kind == Kinds.RequestClosed && m.Message.Re == fresh.Message.Message.Re);
        void Rejudged(ViewService service)
        {
            var history = service.Open(new("settings")).Rows;
            var once = history.Single(r => r.Receipt?.Card.Seq == waiting.Message.Seq).Receipt!;
            Assert.Equal(("once", "views.askedAgain"), (once.Choice!.Key, once.Outcome.Key));
            var follow = history.Single(r => r.Receipt?.Card.Seq == fresh.Message.Seq).Receipt!;
            Assert.Equal((once.Card.Held, "views.declined"), (follow.Card.Held, follow.Outcome.Key));
            Assert.NotEqual(once.Card.Gate, follow.Card.Gate);
        }
        Rejudged(live);
        Assert.Equal(Verdict.Held, (await Send()).Verdict);
        var next = await rig.Asked(fresh.Message.Seq);
        Assert.Equal(["all"], Permission.Live(next).Doors);
        await rig.Answer(next, "refuse");
        using var views = new ViewService(rig.Store.Broadcasts);
        await using var restarted = await rig.Restart(history: RestartTests.Follow(views.Watch));
        Rejudged(views);
        var receipt = views.Open(new("settings")).Rows.Single(r => r.Receipt?.Card.Seq == card.Message.Seq).Receipt!;
        Assert.Equal("views.entry.message", receipt.Author!.Key);
        Assert.Equal(card.Message.At, receipt.Card.AskedAt);
        Assert.True(receipt.AnsweredAt > receipt.Card.AskedAt && receipt.DecidedAt >= receipt.AnsweredAt);
        Assert.Equal("views.allowedOnce", receipt.Outcome.Key);
        Assert.Equal("views.allowedAlways", receipt.Grant!.Key);
        var revoked = Assert.Single(receipt.Revocations);
        Assert.Equal("all", revoked.Door);
        Assert.True(revoked.At > receipt.GrantedAt);
    }

    [Fact]
    public async Task Each_role_sees_the_winning_key_and_what_it_replaced_even_when_a_default_overrides_a_role()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"roles":{"reader":{"instructions":"first","env":{"A.B":"old"}}}}
            """);
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w", """
            {"version":1,"defaults":{"instructions":"second","env":{"A.B":false}}}
            """)).Kind);
        var inherited = await Read(rig, "repositories/r");
        var row = inherited.Settings.Single(r => r.Key == "roles.reader.instructions");
        Assert.False(row.Modified);
        Assert.Equal(new SettingValue("settings/workspaces/w.json", "defaults.instructions", "second"), row.Effective);
        Assert.Contains(row.Declarations, p => p.Source.Value == "first" && p.Effect == Contribution.Overridden);
        var removed = inherited.Settings.Single(r => r.Key == "roles.reader.env.A.B");
        Assert.Equal("false", removed.Effective.Value);
        Assert.Equal("false", removed.Json);
        Assert.Equal("", inherited.Hash);
        const string edit = """{"version":1,"roles":{"reader":{"instructions":"第三"}}}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "repositories/r", edit)).Kind);
        var updated = await Read(rig, "repositories/r");
        var changed = updated.Settings.Single(r => r.Key == row.Key);
        Assert.True(changed.Modified);
        Assert.Equal("第三", changed.Effective.Value);
        Assert.Contains(new SettingDeclaration(row.Effective, Contribution.Overridden), changed.Declarations);
        Assert.Equal(edit, updated.Text);
    }

    [Fact]
    public async Task A_matching_grant_can_win_over_a_modified_cell_without_becoming_the_value_edited_there()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"doors":{"post":{"kind":"act.post@1","is":"tool"}},"roles":{"reader":{"doors":{"post":"ask"}}}}
            """);
        const string grant = """
            {"version":1,"roles":{"reader":{"doors":{"post":{"kind":"act.post@1","is":"tool"}}}}}
            """;
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "machine.grants", grant)).Kind);
        var view = await Read(rig, "machine");
        var cell = view.Settings.Single(r => r.Key == "roles.reader.doors.post");
        Assert.True(cell.Modified);
        Assert.Equal("\"ask\"", cell.Json);
        Assert.Equal("allow", cell.Effective.Value);
        Assert.EndsWith(".grants.json", cell.Effective.File);
        var workspace = await Read(rig, "workspaces/w");
        Assert.Equal("\"allow\"", workspace.Settings.Single(r => r.Key == cell.Key).Json);
        var grants = await Read(rig, "workspaces/w.grants");
        var approval = JsonElement.Parse(grants.Settings.Single(r => r.Key == cell.Key).Json!);
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(grant).GetProperty("roles").GetProperty("reader")
            .GetProperty("doors").GetProperty("post"), approval));
    }

    [Theory]
    [InlineData("defaults.harness", "full restricted")]
    [InlineData("roles.reader.reviseOnce", "true false")]
    [InlineData("roles.reader.doors.post", "allow ask false")]
    public async Task A_key_with_a_few_values_offers_each_of_them_and_its_file_takes_every_one(string key, string values)
    {
        await using var rig = await Rig.Open("""
            {"version":1,"doors":{"post":{"kind":"act.post@1","is":"tool"}},"roles":{"reader":{"instructions":"first"}}}
            """);
        async Task<(SettingsView View, ResolvedSetting Row)> Now(string scope)
        {
            var view = await Read(rig, scope);
            return (view, view.Settings.Single(r => r.Key == key));
        }
        Assert.Equal(values.Split(' '), (await Now("machine")).Row.Choices);
        foreach (var value in values.Split(' '))
        {
            var (view, row) = await Now("machine");
            var text = Replace(new { source = view.Text, path = row.Path, text = bool.TryParse(value, out _) ? value : $"\"{value}\"" });
            Assert.Equal(ConfigurationService.Written, (await Press(rig, "machine", text, view.Hash)).Kind);
            Assert.Equal(value, (await Now("machine")).Row.Effective.Value);
        }
        // A grants file holds the declaration a person approved, never a choice.
        Assert.Null((await Now("machine.grants")).Row.Choices);
    }

    [Fact]
    public async Task Outside_constraints_stay_read_only_and_an_override_shows_the_builtin_it_will_reset_to()
    {
        await using var rig = await Rig.Open("""{"version":1,"defaults":{"askSeconds":45}}""");
        var outside = Hal.FilePath.Parse("/work/policy.json");
        await rig.Files.CreateFolderAsync(outside.Parent!.Value);
        await rig.Files.WriteWholeAsync(outside, """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        const string text = """{"version":1,"outsideRules":["/work/policy.json"]}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w", text)).Kind);
        await rig.Files.WriteWholeAsync(Hal.FilePath.Parse("/work/room.json"), """{"rules":{"act.send@1":"ask"}}"""u8.ToArray());
        const string room = """{"version":1,"outsideRules":["/work/room.json"]}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "rooms/w/m", room)).Kind);
        var view = await Read(rig, "rooms/m");
        var constraints = view.Settings.Single(r => r.Key == "outsideRules");
        Assert.Null(constraints.Path);
        Assert.Contains(outside.Text, constraints.Effective.Value);
        Assert.Contains("/work/room.json", constraints.Effective.Value);
        Assert.Equal([Contribution.Constrains, Contribution.Constrains], constraints.Declarations.Select(d => d.Effect));
        Assert.Equal("""["/work/room.json"]""", constraints.Json);
        var rule = Assert.Single(view.Settings, row => row.Effective.File == outside.Text && row.Effective.Value == "false");
        Assert.Contains("act.publish", rule.Effective.Path);
        Assert.Null(rule.Path);
        var wait = view.Settings.Single(r => r.Key == "defaults.askSeconds");
        Assert.Equal(Profile.DefaultAskSeconds.ToString(), Assert.Single(wait.Declarations).Source.Value);
    }

    [Fact]
    public async Task A_conflict_reads_back_the_new_disk_value_without_changing_the_value_in_force_on_refusal()
    {
        const string original = """{"version":1,"general":{"theme":"dark"}}""";
        await using var rig = await Rig.Open(original);
        var first = await Read(rig, "machine");
        Assert.Contains(first.General.Theme, first.Settings.Single(r => r.Key == "general.theme").Choices!);
        var disk = original.Replace("dark", "missing");
        var rejection = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = row =>
        {
            if (row.Message.Kind == ConfigurationService.Rejected) rejection.TrySetResult(row.Message);
        };
        await rig.Files.WriteWholeAsync(Hal.FilePath.Parse("/agent-home/settings/machine.json"), System.Text.Encoding.UTF8.GetBytes(disk));
        var rejected = await rejection.Task.WaitAsync(Patience.Token);
        var refused = await Press(rig, "machine", original.Replace("dark", "light"), first.Hash);
        Assert.Equal(ConfigurationService.Refused, refused.Kind);
        var current = await Read(rig, "machine");
        Assert.Contains(current.Hash, refused.Text);
        Assert.NotEqual(first.Hash, current.Hash);
        Assert.Equal(disk, current.Text);
        Assert.Equal(rejected.Text, current.Problems["settings/machine.json"]);
        Assert.Equal(first.Hash, current.ActiveHash);
        Assert.Equal(first.General, current.General);
        Assert.Equal("dark", current.Settings.Single(r => r.Key == "general.theme").Effective.Value);
    }

    [Fact]
    public void A_second_rejection_cannot_displace_a_switch_warning_before_the_change_listing_arrives()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new(ConfigurationService.Rejected, "alpha") { Attrs = Attrs.None.With("switch", "failed"), Text = "alpha still active" });
        fold(new(ConfigurationService.Rejected, "beta") { Attrs = Attrs.None.With("switch", "failed"), Text = "beta still active" });
        var warning = views.Open(new("settings")).Rows.Single(r => r.Id == "settings").Text;
        Assert.Contains("alpha still active", warning);
        Assert.Contains("beta still active", warning);
    }

    [Fact]
    public void Settings_is_restorable_and_a_refusal_refreshes_it_without_losing_the_active_place()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new(ConfigurationService.Loaded, "settings") { Body = """{"repositories":[]}""" });
        var before = views.Open(new("home")).Rows.Single(r => r.Id == "settings");
        fold(views.Navigation(new("settings", before.Version, "select", null, "visit"))!);
        Assert.Equal("settings", views.Open(new("workspace")).Place);
        fold(new(ConfigurationService.Rejected, "settings/machine.json") { Text = "bad value" });
        var update = views.Paint()!.Upsert.Single(r => r.Id == before.Id);
        Assert.True(update.Version > before.Version);
        Assert.Contains("bad value", update.Text);
        Assert.Equal("settings", views.Open(new("workspace")).Place);
    }
}
