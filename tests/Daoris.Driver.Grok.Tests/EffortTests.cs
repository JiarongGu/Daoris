using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

/// <summary>Another effort in a session that has the conversation (note 200). A session is not opened again here, so it is the only way that reads nothing twice.</summary>
public sealed class EffortTests
{
    static string Effort(string current, params string[] offered) => JsonSerializer.Serialize(new
    {
        id = "effort", category = "thought_level", type = "select", currentValue = current, options = offered.Select(value => new { value }),
    });
    static string Model(string current) => JsonSerializer.Serialize(new
    {
        id = "model", category = "model", type = "select", currentValue = current, options = new[] { new { value = "one" }, new { value = "two" } },
    });
    static readonly string[] Levels = ["low", "mid", "high"];

    /// <summary>A session on the cast, each reply of its opening in turn.</summary>
    static AcpSession Opened(AcpDialect dialect, Cast cast, string? mode, params string[] options)
    {
        var acp = new AcpSession(Start with { Cast = cast }, dialect, "tree", []) { Mode = mode };
        acp.Open();
        acp.Read(Initialized);
        acp.Read($$$"""{"id":2,"result":{"sessionId":"{{{SessionId}}}","configOptions":[{{{options[0]}}}]}}""");
        for (var i = 1; i < options.Length; i++) acp.Read(Took(i + 2, $"[{options[i]}]"));
        return acp;
    }

    static AcpSession Plot(string? effort, params string[] options) => Opened(new("plot"), new("plot", null, effort), null, options);

    static string Sets(Step step, string option = "effort")
    {
        var set = Sent(step, "session/set_config_option").GetProperty("params");
        Assert.Equal((SessionId, option), (set.GetProperty("sessionId").GetString(), set.GetProperty("configId").GetString()));
        return set.GetProperty("value").GetString()!;
    }

    [Fact]
    public void Grok_answers_the_next_prompt_of_its_session_at_the_level_its_reply_shows()
    {
        var acp = new AcpSession(Start, new GrokDialect(), "tree", []);
        acp.Open();
        acp.Read(Initialized);
        acp.Read(Created());
        acp.Read(Configured(3));
        Assert.Equal(("xhigh", null), acp.EffortFor("xhigh"));
        Assert.Equal("xhigh", Sets(acp.PutEffort("xhigh"), "reasoning_effort"));
        var taken = acp.Read(Configured(4, effort: "xhigh"));
        Assert.Equal(new EffortAnswer("xhigh"), taken.Effort);
        Assert.Empty(taken.Publish);
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.Equal(new Ran(1, "grok", null, "grok-4.7", "xhigh"), acp.Read(Said("Yes.")).Publish[0]);
        acp.Read(Stopped(5));
        // The session was at `high` before the cast set `low`, and that is where the person's Grok starts.
        Assert.Equal(("high", null), acp.EffortFor(null));
    }

    /// <summary>What a session came to by itself on its model, before any level was set, is its default.</summary>
    [Fact]
    public void The_default_is_the_level_from_before_one_was_set()
    {
        Assert.Equal(("mid", null), Plot("low", Effort("mid", Levels), Effort("low", Levels)).EffortFor(null));
        Assert.Equal(("mid", null), Plot(null, Effort("mid", Levels)).EffortFor(null));
        // The model comes first and can bring a level of its own.
        var moved = Opened(new("plot"), new("plot", "two", "low"), null, $"{Model("one")},{Effort("mid", Levels)}", $"{Model("two")},{Effort("high", Levels)}", $"{Model("two")},{Effort("low", Levels)}");
        Assert.Equal(("high", null), moved.EffortFor(null));
        // On another model since, nobody has seen where it would start.
        moved.Read(Update(JsonElement.Parse($$"""{"sessionUpdate":"config_option_update","configOptions":[{{Model("one")}},{{Effort("low", Levels)}}]}""")));
        Assert.Equal((null, null), moved.EffortFor(null));
    }

    /// <summary>A model set beside the options leaves those from before it. A level can still be asked for, and the reply has the new ones.</summary>
    [Fact]
    public void After_a_change_of_model_that_shows_no_options_the_reply_to_a_level_does()
    {
        var acp = new AcpSession(Start with { Cast = new("plot", "two") }, new("plot"), "tree", []);
        acp.Open();
        acp.Read(Initialized);
        var set = acp.Read($$$"""{"id":2,"result":{"sessionId":"{{{SessionId}}}","models":{"currentModelId":"one","availableModels":[{"modelId":"one"},{"modelId":"two"}]},"configOptions":[{{{Effort("low", "low")}}}]}}""");
        Assert.Equal("two", Sent(set, "session/set_model").GetProperty("params").GetProperty("modelId").GetString());
        acp.Read("""{"id":3,"result":{}}""");
        Assert.Equal((null, null), acp.EffortFor(null));
        Assert.Equal(("high", null), acp.EffortFor("high"));
        Assert.Equal("high", Sets(acp.PutEffort("high")));
        Assert.Equal(new EffortAnswer("high"), acp.Read(Took(4, $"[{Effort("high", Levels)}]")).Effort);
        Assert.Contains("does not offer the effort max", acp.EffortFor("max").Refused);
    }

    [Fact]
    public void A_level_that_is_not_offered_is_refused_before_anything_is_sent()
    {
        Assert.Contains("does not offer the effort max", Plot("low", Effort("low", Levels)).EffortFor("max").Refused);
        var fixedOne = Plot(null, Model("one"));
        Assert.Contains("no choice of effort", fixedOne.EffortFor("max").Refused);
        Assert.Equal((null, null), fixedOne.EffortFor(null));
    }

    [Theory]
    [InlineData("""{"id":3,"error":{"code":-32602,"message":"not now"}}""", null, "plot refused the effort high: not now")]
    [InlineData("""{"id":3,"error":{"code":-32601,"message":"no such method"}}""", null, null)]
    [InlineData("""{"id":3,"result":{"configOptions":[@LOW@]}}""", "low", null)]
    public void The_reply_is_the_program_s_word_whatever_it_is(string reply, string? level, string? refused)
    {
        var acp = Plot("low", Effort("low", Levels));
        acp.PutEffort("high");
        var answer = acp.Read(Fill(reply, ("@LOW@", Effort("low", Levels))));
        Assert.Equal(new EffortAnswer(level) { Refused = refused, Unknown = level is null && refused is null }, answer.Effort);
        Assert.Null(answer.Lost);
    }

    [Theory]
    [InlineData("""{"id":3,"result":{}}""")]
    [InlineData("""{"id":3,"result":{"configOptions":[{"id":"mode","category":"mode","type":"select","currentValue":"free","options":[]},@HIGH@]}}""")]
    public void A_reply_that_shows_no_level_or_leaves_the_mode_ends_the_run(string reply)
    {
        var acp = Opened(new("plot"), new("plot", null, "low"), "careful",
            $$"""{"id":"mode","category":"mode","type":"select","currentValue":"careful","options":[{"value":"careful"}]},{{Effort("low", Levels)}}""");
        acp.PutEffort("high");
        Assert.NotNull(acp.Read(Fill(reply, ("@HIGH@", Effort("high", Levels)))).Lost);
    }
}
