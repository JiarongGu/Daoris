using System.Collections.Immutable;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.LimitStep;

namespace Daoris.Runtime.Tests;

public sealed class MoveTests
{
    // Day is spent for an hour. Spare and night may reset sooner, or already be ready.
    [Theory]
    [InlineData(LimitStep.Account, Agent, false, 0, 0, "spare")]
    [InlineData(Agent, LimitStep.Account, false, 0, 0, "night")]
    [InlineData(LimitStep.Account, Wait, true, 0, 0, null)]
    [InlineData(Wait, Agent, false, 0, 0, null)]
    [InlineData(Stop, LimitStep.Account, false, 0, 0, null)]
    [InlineData(LimitStep.Account, Wait, false, 90, 0, null)]
    [InlineData(LimitStep.Account, Wait, false, 30, 0, "spare", 30)]
    [InlineData(LimitStep.Account, Agent, false, 30, 15, "night", 15)]
    [InlineData(LimitStep.Account, Agent, false, 30, 0, "night")]
    [InlineData(Agent, Wait, true, 0, 0, "night")]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "missing", "asked")]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "bare", "unknown")]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "bare", "small")]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "bare", "model-asked", 12_000)]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "bare", "model-asked", 11_904)]
    [InlineData(Agent, Wait, true, 0, 0, "night", 0, "refused", "asked")]
    public void Choice_takes_the_first_ready_cast_or_earliest_permitted_reset(LimitStep first, LimitStep second,
        bool pinned, int spare, int night, string? expected, int delay = 0, string provider = "second", string model = "asked", int tokens = 1)
    {
        var now = DateTimeOffset.UnixEpoch;
        AccountUsage.Reset Reset(string p, string name, int minutes) =>
            new Limit(p, name, false, now.AddMinutes(minutes).AddSeconds(-5), 1, 0).Wait(now);
        var spent = new Dictionary<(string, string?), AccountUsage>
        {
            [("scripted", "day")] = new() { Limit = Reset("scripted", "day", 60) },
            [("scripted", "spare")] = new() { Limit = spare == 0 ? null : Reset("scripted", "spare", spare) },
            [("second", "night")] = new() { Limit = night == 0 ? null : Reset("second", "night", night) },
        };
        var current = new Cast("scripted", "asked", Account: "day");
        var empty = ImmutableSortedDictionary<string, string>.Empty;
        var given = new Given(1, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, empty, current, empty, "", "")
        {
            Pinned = pinned,
            Next = pinned ? [new("scripted", Account: "spare"), new("scripted"), new("second", Account: "off"), new(provider, model), new("second", "asked")]
                : [new("second", "asked")],
        };
        var s = new Session("s") { Entries = [new(1, Entry.Brief, "build", Tokens: tokens)], Delivered = [1] };
        var plan = MovePlan.Choose(s, current, Reset("scripted", "day", 60).Next, [first, second], given, now, 4096,
            cast => cast.Provider == "missing" ? null : new Scripted(cast.Provider!).Describe(), [], []);
        while (plan is MovePlan.Candidate candidate)
        {
            plan = candidate.Check(spent);
            while (plan is MovePlan.Explain check)
            {
                if (pinned && check.Cast.Provider == "scripted") Assert.Equal("day", check.Cast.Account);
                var account = check.Cast.Account ?? check.Cast.Provider switch { "scripted" => "spare", "second" => "night", _ => null };
                var refused = account == "off" || account is not null && check.Except.Contains(account);
                plan = check.Answer(check.Cast.Provider == "refused" ? null : given with
                {
                    Cast = check.Cast with { Account = account }, Pinned = check.Cast.Account is not null,
                    Refusal = refused ? "no account ready" : null,
                }, null);
            }
        }
        var choice = Assert.IsType<MovePlan.Decision>(plan);
        Assert.Equal(delay == 0 ? (DateTimeOffset?)null : now.AddMinutes(delay), choice.Earlier?.Next);
        var move = choice.Move ?? choice.Earlier?.OnReset;
        if (expected is null) Assert.Null(move);
        else Assert.Equal((expected, expected == "night" ? Agent : LimitStep.Account), (move!.To.Account, move.Why));
    }
}
