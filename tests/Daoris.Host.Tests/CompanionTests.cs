using System.Text;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Someone the person named in the settings, at work in one role and project and then in others. What a driver is handed at its start is what counts.</summary>
public sealed class CompanionTests : WorkFixture
{
    const string Slow = "先听完再说，说话慢一点。", Brisk = "先给结论，说话爽快。";
    const string Rule = "这份周刊每期用松果图章。", Practice = "排版前先核对开场日期。";
    const string Habit = "我搞错过日期，所以先读一遍末尾的更正。", Better = "先读末尾的更正，再从头读。";

    static string Settings(string name = "海棠") => $$"""
        { "version": 1,
          "doors": { "learn": { "kind": "act.learn@1", "is": "tool", "input": { "type": "object" } },
            "split": { "kind": "act.split@1", "is": "tool", "input": { "type": "object" } },
            "open": { "kind": "act.open@1", "is": "tool", "input": { "type": "object" } } },
          "companions": { "c-1": { "name": "{{name}}", "instructions": "{{Slow}}" }, "c-2": { "name": "石榴", "instructions": "{{Brisk}}" } },
          "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "learn": "allow", "open": "allow", "split": "allow" } },
          "roles": { "writer": { "delegates": [ { "role": "guest" } ], "instructions": "写周刊。" }, "guest": { "instructions": "接待来访的人。", "cast": { "provider": "beta" } } } }
        """;

    // Everything an agent is handed before it does anything.
    static string Given(Scripted driver) => driver.Starts.Last().Plain + "\n" + string.Join("\n", driver.Starts.Last().Window.Select(e => e.Text));

    static void Holds(string given, string[] has, string[] lacks)
    {
        Assert.All(has, text => Assert.Contains(text, given));
        Assert.All(lacks, text => Assert.DoesNotContain(text, given));
    }

    async Task<Views.Row> Write(HostWindow window, string? companion)
    {
        Dictionary<string, string> work = new() { ["workspace"] = "lake", ["role"] = "writer", ["brief"] = Words };
        if (companion is not null) work["companion"] = companion;
        var opened = await Press(window, "home", "open", work);
        Assert.True(opened.Refusal is null, opened.Refusal?.Text);
        return await Shown(window, "task/" + opened.TaskId, t => t.Outcome?.Key == "views.record.done");
    }

    async Task<string> Talk(HostWindow window, string companion)
    {
        var talk = await Press(window, "home", "start", new { workspace = "reed", role = "guest", companion, text = "今天来的人你先陪着聊聊。" });
        Assert.True(talk.Refusal is null, talk.Refusal?.Text);
        await Until(window, () => beta.Starts.LastOrDefault()?.Session == talk.Session && beta.Turns.LastOrDefault().Input?.Text.Contains("今天来的人") == true);
        return "session/" + talk.Session;
    }

    [Fact]
    public async Task What_she_learned_goes_with_her_and_what_the_post_learned_stays_with_the_post()
    {
        var window = await TwoMakers(machine: Settings());
        alpha.Tools = [("learn", new { audience = "companion", text = Habit, why = "上一期漏了更正。" })];
        var first = await Write(window, "c-1");
        alpha.Tools = [];
        Assert.Null((await Press(window, first.Id, "learn", new { audience = "project", text = Rule, why = "周刊的决定。" })).Refusal);
        Assert.Null((await Press(window, first.Id, "learn", new { audience = "role", text = Practice, why = "这个岗位漏过。" })).Refusal);

        // Another role, project and model, in a conversation, after Daoris was closed for months.
        await Quit();
        clock.Now = clock.Now.AddMonths(3);
        window = await Open();
        var talk = await Talk(window, "c-1");
        Holds(Given(beta), ["接待来访的人。", "海棠", Slow, Habit], [Rule, Practice, Brisk]);

        // Someone else takes the post, then nobody in particular does. Both get its experience and nothing of hers.
        var second = await Write(window, "c-2");
        Holds(Given(alpha), ["写周刊。", "石榴", Brisk, Rule, Practice], ["海棠", Slow, Habit]);
        Holds(Given(beta), [Rule], ["石榴", Brisk, Habit, Practice]);
        var plain = await Write(window, null);
        Holds(Given(alpha), ["写周刊。", Rule, Practice], ["海棠", "石榴", Slow, Brisk, Habit]);
        string? Rules(Views.Row task) => window.Open(new(task.Id)).Snapshot!.Rows.Single(r => r.Id == "session/" + task.Task!.Result!.Writer).Evidence.ProfileHash;
        Assert.NotNull(Rules(plain));
        Assert.Equal(Rules(plain), Rules(second));

        // She corrects herself where she is now, under a new name, and goes back to the post.
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes(Settings("白露")));
        var old = (await Shown(window, first.Id, t => t.Lessons.Any(l => l.Text == Habit))).Task!.Lessons.Single(l => l.Text == Habit);
        Assert.Null((await Press(window, talk, "learn", new { audience = "companion", text = Better, why = "这样更稳。", replaces = old.Id })).Refusal);
        await Quit();
        window = await Open();
        await Write(window, "c-1");
        Holds(Given(alpha), ["写周刊。", "白露", Slow, Better, Rule, Practice], ["海棠", Habit]);
        Holds(Given(beta), [Rule], ["白露", Slow, Better]);
    }

    [Fact]
    public async Task Her_picture_stays_with_her_in_the_window_and_no_agent_is_handed_it()
    {
        const string data = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==", Picture = "data:image/png;base64," + data;
        var window = await TwoMakers(machine: Settings(), handsBack: false);
        const string scope = "machine";
        async Task<Views.SettingsView> Read() => (await Press(window, "settings", "read", new { scope })).Settings!;
        async Task<Views.PressReply> Save(string avatar)
        {
            var now = await Read();
            return await Press(window, "settings", "write", new { scope, replaces = now.Hash, revision = now.Revision, source = now.Text, path = new[] { "companions", "c-1" },
                text = System.Text.Json.JsonSerializer.Serialize(new { name = "海棠", instructions = Slow, avatar }) });
        }
        var saved = await Save(Picture);
        Assert.True(saved.InForce, saved.Refusal?.Text);
        // What is no picture is refused in words, without its bytes, and the one before stays.
        var refused = await Save("data:text/html;base64," + data);
        Assert.Contains("companions.c-1.avatar", refused.Refusal?.Text);
        Assert.DoesNotContain(data, refused.Refusal!.Text);

        await Quit();
        window = await Open();
        var view = await Read();
        Assert.Equal([(Slow, Picture), (Brisk, null)], view.Companions.Select(c => (c.Instructions, c.Avatar)));
        // The entry is edited whole. Where its value is only read, the picture is named by its kind and size.
        var row = view.Settings.Single(r => r.Key == "companions.c-1");
        Assert.Contains(data, row.Json);
        Assert.Contains("image/png", row.Effective.Value);
        Assert.DoesNotContain(data, row.Effective.Value);

        // At work herself, and as a colleague another may hand a part to.
        await Talk(window, "c-1");
        Holds(Given(beta), ["海棠", Slow], [data]);
        await Press(window, "home", "start", new { role = "writer", companion = "c-2", text = "写好之后交给海棠。" });
        await Until(window, () => !alpha.Starts.IsEmpty);
        Holds(Given(alpha), ["石榴", Brisk], [data]);
    }

    [Fact]
    public async Task Two_colleagues_in_one_role_can_each_answer_a_question_once()
    {
        var window = await TwoMakers(new TaskCompletionSource().Task, Settings(), handsBack: false);
        var talk = await Press(window, "home", "start", new { role = "writer", text = "请她们各说说会先顾哪件事。" });
        var row = "session/" + talk.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("split") && r.Detail?.Key == "views.state.Replied"));
        static object Ask(string who) => new { title = who, role = "guest", companion = who, brief = "等人到齐再开场，还是先开始？" };
        var sent = await Press(window, row, "split", new { children = new[] { Ask("c-1"), Ask("c-2") } });
        Assert.True(sent.Refusal is null, sent.Refusal?.Text);
        await Until(window, () => beta.Turns.Count == 2);
        var given = beta.Starts.Select(s => s.Plain + string.Join("\n", s.Window.Select(e => e.Text))).ToArray();
        Assert.Single(given, words => words.Contains(Slow) && !words.Contains(Brisk));
        Assert.Single(given, words => words.Contains(Brisk) && !words.Contains(Slow));
        var repeat = await Press(window, row, "split", new { children = new[] { Ask("c-1") } });
        Assert.Contains("already has this request", repeat.Refusal?.Text);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("split")]
    public async Task An_agent_can_address_a_colleague_in_the_role_it_gives_the_work_to(string door)
    {
        var window = await TwoMakers(machine: Settings(), handsBack: false);
        var part = new { role = "guest", companion = "c-2", title = "周刊", brief = "请把周刊带给来宾。" };
        alpha.Tools = [(door, door == "open" ? part : new { children = new[] { part } })];
        var from = await Press(window, "home", "start", new { role = "writer", companion = "c-1", text = "写好之后交给石榴。" });
        Assert.Null(from.Refusal);
        await Until(window, () => alpha.Refusal is not null || !beta.Starts.IsEmpty);
        Assert.Null(alpha.Refusal);
        Holds(Given(beta), ["接待来访的人。", "石榴", Brisk], ["海棠", Slow]);
    }

    [Fact]
    public async Task Only_someone_the_settings_name_can_be_chosen_and_only_she_can_learn_for_herself()
    {
        var window = await TwoMakers(machine: Settings(), handsBack: false);
        // As with any setting that does not hold, the conversation says so and nobody is started in their place.
        var unknown = await Press(window, "home", "start", new { workspace = "lake", role = "writer", companion = "c-9", text = "在吗？" });
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "session/" + unknown.Session && r.Evidence.Why?.Contains("c-9") == true));
        Assert.Empty(alpha.Starts);

        var nobody = await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "在吗？" });
        await Until(window, () => !alpha.Turns.IsEmpty);
        var refused = await Press(window, "session/" + nobody.Session, "learn", new { audience = "companion", text = Habit, why = "试试。" });
        Assert.Contains("companion", refused.Refusal?.Text);

        var row = await Talk(window, "c-1");
        Assert.Null((await Press(window, row, "learn", new { audience = "companion", text = Habit, why = "人这样说。" })).Refusal);
        var later = await Talk(window, "c-1");
        var habit = Assert.Single(window.Open(new(later)).Snapshot!.Rows.Single(r => r.Id == later).Evidence.Request!.Lessons);
        var other = await Talk(window, "c-2");
        Assert.NotNull((await Press(window, other, "learn", new { withdraw = true, why = "不是她的。", replaces = habit.Id })).Refusal);
    }
}
