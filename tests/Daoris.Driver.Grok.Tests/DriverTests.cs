using Daoris.Configuration;
using Daoris.Driver.Acp;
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
        Assert.Equal(["xhigh", "high", "medium", "low"], card.Resolve(null)!.Efforts!);
        Assert.Equal("grok-4.8", card.Resolve("grok-4.8")?.Name);
        Assert.True(card.AcceptsNamedModels);
        Assert.False(card.Resumes);
        Assert.False(card.MidTurn);
        Assert.Empty(card.ReadOnly);
        Assert.Empty(card.Own);
        Assert.False(card.DeliversRefusalReason);
        Assert.Equal<string>(["PATH"], card.LaunchVariables);
        Assert.Equal(("GROK_HOME", "~/.grok"), ((IDriver)new GrokDriver(new FakeClock())).Accounts is { } accounts ? (accounts.HomeVariable, accounts.SiteHome) : default);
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
            _ => Wire.Start with { Own = OwnRules.Free.With(Cell.Ask, ActClass.Run) },
        };
        if (asked == "mark") Assert.Throws<MarkRefusedException>(() => Launch.For(start, Required));
        else Assert.Throws<NotSupportedException>(() => Launch.For(start, Required));
    }

    /// <summary>The protocol has no window and no efforts of a model a session is not on, so a description can say them.</summary>
    [Fact]
    public void A_description_can_say_of_a_model_what_the_program_does_not()
    {
        static IReadOnlyList<Model> Read(string models) =>
            new AcpDriver(AcpProgram.Read($$"""{ "name": "plot", "command": ["plot"], "models": [{{models}}] }"""), new FakeClock()).Describe().Models;
        var models = Read("""
            "a", { "name": "b", "window": 200000, "displayName": "Bee", "efforts": ["low", "high"], "defaultEffort": "low", "inputs": ["text", "image"] }
            """);
        Assert.Equal(new("a", null), models[0]);
        Assert.Equal((200_000, "Bee", "low"), (models[1].Window, models[1].DisplayName, models[1].DefaultEffort));
        Assert.Equal(["low", "high", "text", "image"], [.. models[1].Efforts!, .. models[1].Inputs!]);
        foreach (var (wrong, named) in new[]
        {
            ("""{ "window": 1 }""", "name"), ("""{ "name": "b" }, "b" """, "twice"), ("""{ "name": "b", "window": 0 }""", "window"), ("""{ "name": "b", "size": 1 }""", "size"),
            ("""{ "name": "b", "efforts": ["low"], "defaultEffort": "high" }""", "defaultEffort"), ("""{ "name": "b", "inputs": ["smell"] }""", "inputs"),
        })
            Assert.Contains(named, Assert.Throws<FormatException>(() => Read(wrong)).Message);
    }

    /// <summary>A program's usual home at a site is known only from its description, unless it has none that a variable moves.</summary>
    [Theory]
    [InlineData("", "~")]
    [InlineData(""", "home": "PLOT_HOME" """, null)]
    [InlineData(""", "home": "PLOT_HOME", "siteHome": "~/.plot" """, "~/.plot")]
    [InlineData(""", "siteHome": "~/.plot" """, "`siteHome`")]
    [InlineData(""", "home": "PLOT_HOME", "siteHome": "D:/plot" """, "`siteHome`")]
    public void A_described_program_can_run_at_a_site_where_its_home_there_is_known(string more, string? home)
    {
        AcpDriver Read() => new(AcpProgram.Read($$"""{ "name": "plot", "command": ["plot", "acp"]{{more}} }"""), new FakeClock());
        if (home?.StartsWith('`') == true) Assert.Contains(home, Assert.Throws<FormatException>(Read).Message);
        else Assert.Equal(home, Read().Accounts.SiteHome);
    }
}
