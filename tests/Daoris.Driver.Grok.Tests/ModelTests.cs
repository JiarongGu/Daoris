using System.Text.Json;
using Daoris.Runtime.Protocol;
using Daoris.Driver.Acp;
using Daoris.Runtime;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

/// <summary>What each model is said to be and to take, and that a choice made from it is what runs.</summary>
public sealed class ModelTests
{
    // Trimmed from a Grok Build on this machine (2026-12-24). The two models do not have the same efforts.
    const string Greeting = """
        {"id":1,"result":{"protocolVersion":1,"authMethods":[{"id":"cached_token"}],"_meta":{"modelState":@STATE@}}}
        """;
    const string State = """
        {"currentModelId":"grok-4.6","availableModels":[
        {"modelId":"grok-4.6","name":"Grok 4.6","description":"A frontier model","_meta":{"totalContextTokens":256000,"contextWindows":[256000,500000],"supportsReasoningEffort":true,"reasoningEffort":"high","reasoningEfforts":[{"id":"xhigh","value":"xhigh","label":"Extra High Effort","default":false},{"id":"high","value":"high","default":true},{"id":"medium","value":"medium","default":false},{"id":"low","value":"low","default":false}]}},
        {"modelId":"grok-4.5","name":"Grok 4.5","_meta":{"totalContextTokens":500000,"supportsReasoningEffort":true,"reasoningEffort":"high","reasoningEfforts":[{"id":"high","value":"high","default":true},{"id":"medium","value":"medium","default":false},{"id":"low","value":"low","default":false}]}}]}
        """;
    const string SignedIn = """{"id":2,"result":{"_meta":{"email":"agent@example.test"}}}""";

    const string Unknown = """{"id":3,"error":{"code":-32601,"message":"Method not found"}}""";

    static async Task<IReadOnlyList<Model>?> Grok(string state, string after = Unknown) =>
        (await Login.Inspect(new StringReader(Fill(Greeting, ("@STATE@", state.ReplaceLineEndings(""))) + "\n" + SignedIn + "\n" + after), new StringWriter(), default)).Catalog;

    static AcpDialect Plot => new("plot");
    static JsonElement Session(string options, string models = "null") => JsonElement.Parse($$"""{"sessionId":"{{SessionId}}","configOptions":{{options}},"models":{{models}}}""");
    static string Select(string id, string? category, string current, params string[] values) => JsonSerializer.Serialize(new
    {
        id, name = id, category, type = "select", currentValue = current, options = values.Select(v => new { value = v, name = v.ToUpperInvariant() }),
    });
    static string Described(Model model) => $"{model.Name}: {(model.Efforts is { } efforts ? $"[{string.Join(' ', efforts)}]" : "open")} {model.DefaultEffort}".TrimEnd();

    [Fact]
    public async Task Each_model_of_grok_has_its_own_window_words_efforts_and_default()
    {
        var models = await Grok(State);
        Assert.Equal(["grok-4.6: [xhigh high medium low] high", "grok-4.5: [high medium low] high"], models!.Select(Described));
        Assert.Equal(500_000, models![0].MaxWindow);
        Assert.Equal([(256_000, "Grok 4.6", "A frontier model"), (500_000, "Grok 4.5", null)], models!.Select(m => (m.Window!.Value, m.DisplayName, m.Description)));
        // Grok says that it takes pictures. That is no word about one of its models.
        Assert.All(models!, m => Assert.Null(m.Inputs));
    }

    [Theory]
    [InlineData("""{"agentType":"plan"}""", "sky: []")]
    [InlineData("""{"supportsReasoningEffort":true,"reasoningEffort":"high"}""", "sky: open high")]
    [InlineData("""{"supportsReasoningEffort":true,"reasoningEfforts":["low",{"id":"deep","value":"xhigh","default":true}]}""", "sky: [low deep] deep")]
    [InlineData("""{"supportsReasoningEffort":true,"reasoningEffort":"xhigh","reasoningEfforts":[{"value":"low","default":true},{"id":"deep","value":"xhigh"}]}""", "sky: [low deep] deep")]
    [InlineData("""{"supportsReasoningEffort":true,"reasoningEffort":"none","reasoningEfforts":["low"]}""", "sky: [low]")]
    [InlineData("null", "sky: open")]
    public async Task Grok_s_efforts_are_the_ids_it_is_set_by_and_what_it_leaves_out_stays_open(string meta, string expected) =>
        Assert.Equal(expected, Described(Assert.Single((await Grok($$"""{"availableModels":[{"modelId":"sky","_meta":{{meta}}}]}"""))!)));

    /// <summary>A greeting from this machine had two models of 500k, and the list stored there for the login four of 256k.</summary>
    [Fact]
    public async Task The_models_are_the_account_s_and_not_those_grok_greets_with()
    {
        const string account = """{"id":3,"result":{"result":{"availableModels":[{"modelId":"grok-4.7","_meta":{"totalContextTokens":256000}},{"modelId":"grok-4.6"}]}}}""";
        Assert.Equal([("grok-4.7", 256_000), ("grok-4.6", (int?)null)], (await Grok(State, account))!.Select(m => (m.Name, m.Window)));
        Assert.Equal(["grok-4.6", "grok-4.5"], (await Grok(State))!.Select(m => m.Name));
        Assert.Null(await Grok("null"));
    }

    [Fact]
    public void The_efforts_of_a_session_are_only_those_of_the_model_it_is_on()
    {
        var session = Session($"[{Select("model", "model", "b/two", "a/one", "b/two")},{Select("effort", "thought_level", "default", "low", "max", "default")}]");
        Assert.Equal(["a/one: open", "b/two: [low max default] default"], AcpOptions.Catalog(session, Plot)!.Select(Described));
        // This one has options and none for the effort, so a run could not set any. One without options says nothing.
        Assert.Equal(["one: []", "two: open"], AcpOptions.Catalog(Session($"[{Select("model", null, "one", "one", "two")}]"), Plot)!.Select(Described));
        Assert.Equal(["one: open"], AcpOptions.Catalog(Session("null", """{"currentModelId":"one","availableModels":[{"modelId":"one","name":"One"}]}"""), Plot)!.Select(Described));
        Assert.Null(AcpOptions.Catalog(Session("[]"), Plot));
        Assert.Equal(["only: [low high] low"], AcpOptions.Catalog(Session($"[{Select("effort", null, "low", "low", "high")}]"), Plot, new("only", 9))!.Select(Described));
    }

    [Fact]
    public void A_switch_for_thinking_is_not_taken_for_the_efforts_and_equal_names_say_their_group()
    {
        const string grouped = """{"id":"model","category":"model","type":"select","currentValue":"a/x","options":[{"group":"a","name":"Ash","options":[{"value":"a/x","name":"X","description":"Quick"}]},{"group":"b","name":"Birch","options":[{"value":"b/x","name":"X"},{"value":"b/y","name":"Y"}]}]}""";
        var models = AcpOptions.Catalog(Session($"[{Select("thinking", "thought_level", "on", "on", "off")},{Select("level", "thought_level", "low", "low", "mid", "high")},{grouped}]",
            """{"currentModelId":"a/x","availableModels":[{"modelId":"b/y","name":"Why","description":"Slow"}]}"""), Plot)!;
        Assert.Equal(["a/x: [low mid high] low", "b/x: open", "b/y: open"], models.Select(Described));
        Assert.Equal([("X (Ash)", "Quick"), ("X (Birch)", null), ("Y", "Slow")], models.Select(m => (m.DisplayName, m.Description)));
    }

    static AcpSession Opened(Cast cast, string created, out Step next)
    {
        var acp = new AcpSession(Start with { Cast = cast }, Plot, "tree", []);
        acp.Open();
        acp.Read(Initialized);
        next = acp.Read($$"""{"id":2,"result":{{created}}}""");
        return acp;
    }

    static string Set(Step step, string method) => Sent(step, method).GetProperty("params") is var p && p.TryGetProperty("value", out var value) ? value.GetString()! : p.GetProperty("modelId").GetString()!;

    /// <summary>Such a program can name a model in a new session that is not the one it would run (OpenCode 2 does).</summary>
    [Fact]
    public void The_model_asked_for_is_set_even_where_a_described_program_names_it_already()
    {
        string Now(string effort) => $"[{Select("model", "model", "one", "one", "two")},{Select("effort", "thought_level", effort, "low", "high")}]";
        var acp = Opened(new("plot", "one", "low"), Session(Now("low")).GetRawText(), out var next);
        Assert.Equal("one", Set(next, "session/set_config_option"));
        // Setting it can bring the model's own effort back, and then the one asked for is set again.
        next = acp.Read(Took(3, Now("high")));
        Assert.Equal("low", Set(next, "session/set_config_option"));
        next = acp.Read(Took(4, Now("low")));
        Assert.Equal(new Tier("one", "low"), Assert.IsType<Ready>(Assert.Single(next.Publish)).Expects);
    }

    const string Beside = """{"currentModelId":"one","availableModels":[{"modelId":"one","name":"One"},{"modelId":"two","name":"Two"}]}""";

    [Theory]
    [InlineData("high", "high")]
    [InlineData("high", "low")]
    [InlineData(null, null)]
    public void A_model_from_the_list_beside_the_options_is_set_and_the_efforts_from_before_it_prove_nothing(string? asked, string? kept)
    {
        var acp = Opened(new("plot", "two", asked), Session($"[{Select("effort", "thought_level", "high", "low", "high")}]", Beside).GetRawText(), out var next);
        Assert.Equal("two", Set(next, "session/set_model"));
        next = acp.Read("""{"id":3,"result":{}}""");
        if (asked is not null)
        {
            // It was at this effort with the model before. That says nothing of this one, so it is set and the reply decides.
            Assert.Equal(asked, Set(next, "session/set_config_option"));
            next = acp.Read(Took(4, $"[{Select("effort", "thought_level", kept!, "low", "high")}]"));
        }
        if (asked == kept) Assert.Equal(new Tier("two", kept), Assert.IsType<Ready>(Assert.Single(next.Publish)).Expects);
        else Assert.True(next.Unsuited);
    }

    [Fact]
    public void A_model_that_neither_list_has_is_refused_before_anything_is_sent()
    {
        Opened(new("plot", "three", null), Session("[]", Beside).GetRawText(), out var next);
        Assert.Contains("does not offer the model three", next.Lost);
        Assert.Empty(next.Send);
    }
}
