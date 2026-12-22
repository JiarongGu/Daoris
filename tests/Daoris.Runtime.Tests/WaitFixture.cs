using Daoris.Kernel;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

sealed class Both : TheoryData<bool>
{
    public Both() => AddRange(true, false);
}

static class WaitFixture
{
    public const string Role = "work.ask.reviewer@1", Direct = WorkAsk;
    public const string Settings = """
        {
          "version": 1,
          "doors": { "ask": { "kind": "act.ask@1", "is": "tool" }, "review": { "kind": "work.ask.reviewer@1", "is": "own" } },
          "queues": { "reviews": "work.ask.reviewer@1" },
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": { "reviewer": { "queues": { "reviews": true }, "cast": { "provider": "second" } } }
        }
        """;

    public static Scripted Held(string provider = Rig.Provider) => new(provider, new TaskCompletionSource().Task, handsBack: false);

    public static long Consumer(Rig rig, string id) => Rig.Body(rig.Record().Last(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();

    public static readonly string Accounts = Settings.Replace("\"version\": 1", $"\"version\":1,\"accounts\":{Rig.Accounts}");

    public static string Next(string next) => Accounts.Replace("\"provider\": \"scripted\"", $$""" "provider":"scripted","next":[{{next}}] """);

    public static void Limit(Scripted driver, DateTimeOffset? until)
    {
        driver.Current.Report(new Report.LimitHit(Resets: until));
        driver.Current.End("limited");
    }

    public static async Task<Stored> Decision(Rig rig, string id, string expected, long after = 0)
    {
        var decision = (await rig.Until(m => m.Message.Subject == id && m.Seq > after && m.Message.Kind is Moved or Waiting or Closed))[^1];
        Assert.True(expected == decision.Message.Kind, decision.Message.Body);
        return decision;
    }

    public static async Task Park(Rig rig, string id, DateTimeOffset? expected = null)
    {
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var before = await rig.Call(Interrupt, id);
        if (expected is { } due) await rig.Clock.UntilWaiting(due, Patience.Token);
        rig.Clock.Now += rig.Park;
        await rig.Until(m => m.Seq > before.Seq && Rig.Written(RunClosed, id)(m));
    }
}
