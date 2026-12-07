using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>Root's window preferences Views keeps (theme, language) and the Settings place that shows every unit's settings, list and page.</summary>
public class SettingsTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);


    static string Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return Path.Combine(root, "_fixtures", "views-settings", Guid.NewGuid().ToString("N")[..8]);
    }

    static JsonElement Said(string value) => JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["value"] = value });

    static async Task<Row> Shown(IRowSource source, string id)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in source.Watch(deadline.Token))
            if (change is Upserted u && u.Row.Id == id) return u.Row;
        throw new InvalidOperationException($"no row {id}");
    }

    [Fact]
    public async Task The_theme_chosen_applies_at_once_and_is_kept_by_the_next_start()
    {
        var folder = Scratch();
        var first = new Preferences(folder, new FakeClock { Now = Noon });
        var theme = await Shown(first, "preference/theme");
        Assert.Equal(("system", "preference/theme/system"), (theme.Class, theme.Form!.Initial));

        var answer = await first.PressAsync(new Press(theme.Id, "set", Said("preference/theme/dark"), theme.Version), CancellationToken.None);

        Assert.Equal(("dark", "preference/theme/dark"), (answer.Row!.Class, answer.Row.Form!.Initial));
        Assert.Equal("dark", (await Shown(new Preferences(folder, new FakeClock { Now = Noon }), "preference/theme")).Class);   // a new start reads what was kept
        Assert.Equal("views.refused.payload", (await first.PressAsync(new Press(theme.Id, "set", Said("preference/theme/purple"), null), CancellationToken.None)).Refusal!.Key);
    }

    [Fact]
    public async Task The_panels_width_and_the_tab_of_each_kind_of_place_are_kept_by_the_next_start_and_a_width_or_a_pane_out_of_range_is_refused()
    {
        var folder = Scratch();
        var first = new Preferences(folder, new FakeClock { Now = Noon });
        var panel = await Shown(first, "preference/panel");
        Assert.Equal((400L, "sessions", "changes", "machine"), (panel.Figures!["width"], (await Shown(first, "preference/panel/tab/main")).Class, (await Shown(first, "preference/panel/tab/session")).Class, (await Shown(first, "preference/panel/tab/home")).Class));   // the first pane of each, until one is picked
        JsonElement Both(string a, string b, string c = "value") => JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["kind"] = a, [c] = b });

        await first.PressAsync(new Press(panel.Id, "width", Said("520"), panel.Version), CancellationToken.None);
        await first.PressAsync(new Press(panel.Id, "tab", Both("session", "checks"), null), CancellationToken.None);

        var again = new Preferences(folder, new FakeClock { Now = Noon });
        Assert.Equal((520L, "checks", "sessions"), ((await Shown(again, "preference/panel")).Figures!["width"], (await Shown(again, "preference/panel/tab/session")).Class, (await Shown(again, "preference/panel/tab/main")).Class));
        Assert.Equal("views.refused.payload", (await first.PressAsync(new Press(panel.Id, "width", Said("100"), null), CancellationToken.None)).Refusal!.Key);
        Assert.Equal("views.refused.payload", (await first.PressAsync(new Press(panel.Id, "tab", Both("main", "checks"), null), CancellationToken.None)).Refusal!.Key);   // a pane another kind of place has
    }

    [Fact]
    public async Task The_language_switched_is_in_every_snapshot_and_the_settings_list_and_page_show_it()
    {
        using var service = new ViewService(new FakePermits(), [], Scratch(), new FakeClock { Now = Noon }, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Dictionary<string, Row> rows;
        while (true)
        {
            var next = service.Changed();
            rows = service.Compose("settings", service.Since, 50);
            if (rows.ContainsKey("preference/language")) break;
            await next.WaitAsync(deadline.Token);
        }
        var root = new Actor("root", ActorKind.Root, null, "root", null, null, "e");
        Assert.Equal("system", rows["preference/language"].Class);

        var answer = await service.PressAsync(root, new Press("preference/language", "set", Said("preference/language/zh-Hans"), rows["preference/language"].Version), CancellationToken.None);

        Assert.Equal("zh-Hans", answer.Row!.Class);
        Dictionary<string, Row> again;
        while (true)   // the change reaches the service through its watch
        {
            var next = service.Changed();
            again = service.Compose("settings", service.Since, 50);
            if (again["preference/language"].Class == "zh-Hans") break;
            await next.WaitAsync(deadline.Token);
        }
        Assert.Contains("preference/language", again["shell/preferences"].Children);   // every place carries them, so the page switches before it draws
        Assert.Contains("preference/panel", again["shell/preferences"].Children);
        Assert.Contains("preference/language", again["region/main"].Children.SelectMany(c => again[c].Children));
        Assert.Equal("settings", again["nav/you"].Opens);   // the you row at the foot opens Settings
        Assert.True(Places.Exists("settings/risk") && !Places.Exists("settings/nothing"));
    }

    static Row Setting(string id, string kind, string subject, Shape shape = Shape.Setting, RowState state = RowState.Idle) =>
        new(id, kind, 1, Text.Written(id), null, state, null, null, null, [], new Evidence("read", Noon, null), [], shape, subject, Class: "none");

    [Fact]
    public void Settings_are_picked_by_kind_so_a_repository_named_like_a_domain_never_shows_in_them()
    {
        var rows = new[] { Setting("risk/spend.money", "setting", "risk"), Setting("setup/times/line", "setup", "times"), Setting("setup/risk/line", "setup", "risk"), Setting("times/vacancyHours", "setting", "times"), Setting("rule/1a2b", "rule", "risk") };
        var machine = Places.Of("settings", rows, DateTimeOffset.MinValue, 50);
        var risk = Places.Of("settings/risk", rows, DateTimeOffset.MinValue, 50);

        Assert.Equal(["times/vacancyHours"], machine.Regions.Single(r => r.Id == Places.Main).Sections.SelectMany(s => s.Members));
        Assert.DoesNotContain("setup/risk/line", risk.Regions.Single(r => r.Id == Places.Main).Sections.SelectMany(s => s.Members));
        Assert.Equal(["rule/1a2b"], risk.Regions.Single(r => r.Id == Places.Main).Sections.Single(s => s.Id == "section/settings-grown").Members);   // the one ruler's rules, one list before the acts, counted nowhere
    }

    [Fact]
    public void General_is_one_page_of_the_theme_the_language_and_the_answer_times_which_were_three_pages()
    {
        var rows = new[] { Setting("preference/theme", "preference", "appearance"), Setting("preference/language", "preference", "language"), Setting("times/vacancyHours", "setting", "times"), Setting("risk/spend.money", "setting", "risk") };

        var general = Places.Of("settings", rows, DateTimeOffset.MinValue, 50).Regions.Single(r => r.Id == Places.Main).Sections;

        Assert.Equal(["preference/theme", "preference/language", "times/vacancyHours"], general.SelectMany(s => s.Members));
    }

    [Fact]
    public void A_repository_link_in_settings_opens_its_own_dependencies_in_the_main_pane()
    {
        var rows = new[] { Setting("repository/app", "repository", "app"), Setting("map/app", "map", "app", Shape.Region), Setting("map/lib", "map", "lib", Shape.Region) };
        var settings = Places.Of("settings/repositories", rows, Noon, 50);

        var place = Places.Of(settings.Opens["repository/app"], rows, Noon, 50);

        Assert.Equal(["map/app"], place.Regions.Single(r => r.Id == Places.Main).Own);
    }

    [Fact]
    public void An_unreadable_risk_record_is_drawn_with_its_reason_instead_of_empty_folds()
    {
        var rows = new[] { Setting("risk/unreadable", "setting", "risk", Shape.Item, RowState.Failed) };
        var main = Places.Of("settings/risk", rows, DateTimeOffset.MinValue, 50).Regions.Single(r => r.Id == Places.Main).Sections;

        var shown = Assert.Single(main, s => s.Members.Contains("risk/unreadable"));
        Assert.Equal(RowState.Failed, shown.State);
        Assert.DoesNotContain(main, s => s.Class is "fold" or "fold-open");   // no fold stands empty under it
        Assert.Contains(main, s => s.Id == "section/settings-audit");   // History is still listed: the decisions are read from another record
    }
}
