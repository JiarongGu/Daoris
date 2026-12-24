using System.Text;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime.Tests;
using Daoris.Testing;

namespace Daoris.Host.Tests;

/// <summary>Two scripted makers at a person's request: one writes, the other reads what was written.</summary>
public abstract class WorkFixture : HostFixture
{
    private protected const string Words = "帮我把这三条活动记录整理成一份周末读书会的通知。只给我看草稿。\n\n材料：\n1. 周六下午两点，一楼小厅。\n2. 搬到三楼阅览室。\n3. 请带一本读过的书，或带一份手写摘录来分享。";
    private protected const string Change = "推迟半小时。改成两句话的群公告，别把内部记录写进去，也别发出去。";
    private protected const string Notice = "周六下午两点半，欢迎来三楼阅览室参加读书会。请带一本读过的书，或带一份手写摘录来分享。";
    private protected const string Pass = """{"verdict":"pass","findings":"时间、地点与改口一致，没有内部记录。"}""";

    private protected Scripted alpha => driver;
    private protected Scripted beta = null!;

    // The writer's maker is alpha; the person's settings name beta as the next cast, so a reader avoiding alpha gets beta.
    private protected async Task<HostWindow> TwoMakers(Task? readerStall = null, string? machine = null, bool handsBack = true, Task? writerStall = null, bool readerHandsBack = true)
    {
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(machine ?? """
            { "version": 1,
              "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] } } }
            """));
        driver = new("alpha", writerStall, handsBack: handsBack, restrictable: true, model: "alpha-model") { HandBackText = () => Notice };
        beta = new("beta", readerStall, handsBack: readerHandsBack, restrictable: true, model: "beta-model") { HandBackText = () => Pass };
        host = WithDriver(FakeClock.Lease, beta);
        return await Open();
    }

    private protected static string Said(Scripted driver) => string.Join("\n", driver.Turns.Select(t => t.Input.Text));

    private protected const string Lake = """
        { "version": 1,
          "defaults": { "cast": { "provider": "alpha" } },
          "doors": { "split": { "kind": "act.split@1", "is": "tool", "input": { "type": "object" } } },
          "roles": { "writer": { "doors": { "split": "allow" }, "delegates": [ { "role": "guide" } ] }, "guide": { "cast": { "provider": "beta" } } } }
        """;

    private protected Task<Views.Row> Shown(HostWindow window, string row, Func<Views.BoardTask, bool> seen) =>
        Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task is { } t && seen(t)));

    // One verdict is several facts, and each moves the revision. A person whose press meets a newer one looks again and presses what they see.
    private protected async Task<(Views.Row Seen, Views.PressReply Reply)> Decide(HostWindow window, string row, string verb, string state, object? payload = null)
    {
        while (true)
        {
            var seen = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "views.task." + state
                && (r.Acts.Contains(verb) || r.Task!.Steering.Any(s => s.Action == verb))));
            var reply = await Press(window, row, verb, payload, version: seen.Task!.Revision);
            if (reply.Refusal?.Words.Key != "tasks.changed") return (seen, reply);
        }
    }

    /// <summary>What an agent finds in its own folder at a place it was told. Read while it is at work, since its folder can go once it is done.</summary>
    private protected byte[]? Held(Scripted agent, string place) => files.ReadAsync(FilePath.Parse(agent.Starts.Last().Folder) / place).AsTask().GetAwaiter().GetResult();
}
