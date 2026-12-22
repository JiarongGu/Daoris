using Daoris.Runtime.Protocol;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Grok.Tests;

public sealed class DriverTests
{
    static readonly ProgramEnvironment Required =
        new(new Dictionary<string, string> { ["SystemRoot"] = "required", ["Path"] = "base" }, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void The_card_claims_only_what_grok_s_protocol_shows()
    {
        var card = new GrokDriver(new FakeClock()).Describe();
        Assert.Equal(("grok", "Grok", Seeding.Plain), (card.Provider, card.Family, card.Seeding));
        Assert.Equal("grok-4.7", card.Resolve(null)?.Name);
        Assert.Equal(256_000, card.Resolve(null)?.Window);
        Assert.Equal("grok-4.8", card.Resolve("grok-4.8")?.Name);
        Assert.True(card.AcceptsNamedModels);
        Assert.True(card.ReportsFullTier);
        Assert.False(card.Resumes);
        Assert.False(card.MidTurn);
        Assert.False(card.ReadOnly);
        Assert.False(card.Restrictable);
        Assert.False(card.DeliversRefusalReason);
        Assert.Equal<string>(["PATH"], card.LaunchVariables);
        Assert.Equal("GROK_HOME", ((IDriver)new GrokDriver(new FakeClock())).Accounts?.HomeVariable);
        foreach (var of in new[] { ActClass.Read, ActClass.Write, ActClass.Run, ActClass.Fetch, ActClass.Other })
            Assert.Equal(Catch.Seen, card.Caught(of));
        Assert.Equal(Catch.Decided, card.Caught(ActClass.Door));
        Assert.Equal(Catch.Unseen, card.Caught(ActClass.Helper));
    }

    [Fact]
    public void Grok_runs_as_its_own_stdio_agent_over_the_casts_environment()
    {
        var launch = Launch.For(Wire.Start, Required);
        Assert.Equal(("grok", "/work"), (launch.Program, launch.Folder));
        Assert.Equal<string>(["agent", "--no-leader", "stdio"], launch.Arguments);
        Assert.Equal("given", launch.Environment["PATH"]);
        Assert.Equal("required", launch.Environment["SystemRoot"]);
        Assert.DoesNotContain("GROK_HOME", launch.Environment.Keys);

        var homed = Launch.For(Wire.Start with { Env = Wire.Start.Env.Add("GROK_HOME", "/grok") }, Required);
        Assert.Equal("/grok", homed.Environment["grok_home"]);
    }

    [Theory]
    [InlineData("mark")]
    [InlineData("reader")]
    [InlineData("restricted")]
    public void An_opening_the_card_does_not_offer_is_refused_before_grok_starts(string asked)
    {
        var start = asked switch
        {
            "mark" => Wire.Start with { Mark = "01a28af5" },
            "reader" => Wire.Start with { ReadOnly = true },
            _ => Wire.Start with { Harness = Harness.Restricted },
        };
        if (asked == "mark") Assert.Throws<MarkRefusedException>(() => Launch.For(start, Required));
        else Assert.Throws<NotSupportedException>(() => Launch.For(start, Required));
    }
}
