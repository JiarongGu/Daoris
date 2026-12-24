using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Codex.Tests;

/// <summary>What a check of a sign-in learns of its models (note 189). The rows are as Codex 0.179.0 listed and kept them on 24 December 2026.</summary>
public sealed class CatalogueTests
{
    const string Astra = """{"id":"gpt-6.3-astra","model":"gpt-6.3-astra","displayName":"GPT-6.3-Astra","description":"Our most capable and intuitive model.","hidden":false,"supportedReasoningEfforts":[{"reasoningEffort":"low","description":"Fast"},{"reasoningEffort":"medium","description":"Balanced"},{"reasoningEffort":"persistent","description":"Long"}],"defaultReasoningEffort":"medium","inputModalities":["text","image","audio"],"supportsPersonality":false,"multiAgentVersion":"v2","additionalSpeedTiers":["fast"],"serviceTiers":[{"id":"priority","name":"Fast","description":"2x speed"}],"isDefault":true}""";
    const string Sol = """{"id":"gpt-6.2-sol","model":"gpt-6.2-sol","displayName":"GPT-6.2-Sol","description":"Fast, go-to model.","hidden":false,"supportedReasoningEfforts":[{"reasoningEffort":"low","description":"Fast"},{"reasoningEffort":"ultra","description":"Most"}],"defaultReasoningEffort":"low","inputModalities":["text","image"],"additionalSpeedTiers":["fast","ultrafast"],"isDefault":false}""";
    const string Retired = """{"id":"gpt-5.6-sol","model":"gpt-5.6-sol","displayName":"GPT-5.6-Sol","hidden":true}""";
    const string KeptAstra = """{"slug":"gpt-6.3-astra","default_reasoning_level":"medium","supported_reasoning_levels":[{"effort":"low"},{"effort":"medium"},{"effort":"persistent"}],"context_window":272000,"max_context_window":872000,"effective_context_window_percent":95}""";
    const string KeptSol = """{"slug":"gpt-6.2-sol","default_reasoning_level":"low","supported_reasoning_levels":[{"effort":"low"},{"effort":"ultra"}],"context_window":500000,"max_context_window":872000,"effective_context_window_percent":95}""";

    sealed record Home(string Folder = "/agent-home/codex", string Os = "linux", string Config = "{}", string? Kept = $$"""{"models":[{{KeptSol}},{{KeptAstra}}]}""");

    static async Task<(AccountReport Report, List<JsonElement> Sent)> Check(Home home, params string[] pages)
    {
        var page = 0;
        var stage = new AccountStage(async server =>
        {
            while (await server.Read() is { } asked)
            {
                var method = asked.GetProperty("method").GetString()!;
                var result = method switch
                {
                    "initialize" => JsonSerializer.Serialize(new { codexHome = home.Folder, platformFamily = "", platformOs = home.Os, userAgent = "codex" }),
                    "account/read" => """{"account":{"type":"chatgpt","email":"day@example.test"}}""",
                    "model/list" => $$"""{"nextCursor":{{(page + 1 < pages.Length ? $"\"{page + 1}\"" : "null")}},"data":[{{pages[page++]}}]}""",
                    "config/read" => $$$"""{"config":{{{home.Config}}},"origins":{}}""",
                    "fs/readFile" when home.Kept is { } kept => JsonSerializer.Serialize(new { dataBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(kept)) }),
                    "account/rateLimits/read" => "{}",
                    _ => null,
                };
                if (method == "initialized") continue;
                await server.Write(result is null ? JsonSerializer.Serialize(new { id = method, error = new { code = -32600, message = "no such file" } })
                    : $$"""{"id":"{{method}}","result":{{result}}}""");
            }
        });
        return (await new CodexDriver([], new FakeClock()).Accounts.Read(stage, false, _ => { }, Patience.Token), stage.Sent);
    }

    static async Task<Model[]> Models(Home home, params string[] pages) => [.. (await Check(home, pages)).Report.Catalog!];

    [Fact]
    public async Task Each_model_keeps_the_words_levels_and_inputs_it_was_listed_with()
    {
        var models = await Models(new(), $"{Retired},{Astra}", $$"""{"displayName":"nameless"},{{Astra}},{{Sol}}""");
        Assert.Equal([("gpt-6.3-astra", "GPT-6.3-Astra", "Our most capable and intuitive model.", "medium"), ("gpt-6.2-sol", "GPT-6.2-Sol", "Fast, go-to model.", "low")],
            models.Select(m => (m.Name, m.DisplayName, m.Description, m.DefaultEffort)));
        Assert.Equal(["low", "medium", "persistent"], models[0].Efforts!);
        Assert.Equal(["text", "image", "audio"], models[0].Inputs!);
        Assert.Equal(["fast"], models[0].Features!);
        Assert.Equal(["fast", "ultrafast"], models[1].Features!);
    }

    [Fact]
    public async Task What_a_server_leaves_out_stays_open_and_no_levels_means_none()
    {
        var models = await Models(new(), """{"id":"bare"},{"id":"plain","supportedReasoningEfforts":[],"defaultReasoningEffort":"none","serviceTiers":[],"inputModalities":["text","scent"]}""");
        Assert.Equal((null, null, null, null, null), (models[0].Efforts, models[0].DefaultEffort, models[0].Inputs, models[0].Features, models[0].Window));
        Assert.Equal((0, null, 0, "text"), (models[1].Efforts!.Count, models[1].DefaultEffort, models[1].Features!.Count, Assert.Single(models[1].Inputs!)));
    }

    // The recorded run of this model was told 258400 for its window.
    [Theory]
    [InlineData("{}", 258_400, 475_000)]
    [InlineData("""{"model_context_window":200000}""", 190_000, 190_000)]
    [InlineData("""{"model_context_window":2000000}""", 828_400, 828_400)]
    public async Task The_window_is_the_one_a_run_of_this_home_reports(string config, int astra, int sol)
    {
        var models = await Models(new(Config: config), $"{Astra},{Sol}");
        Assert.Equal([astra, sol], models.Select(m => m.Window));
        Assert.All(models, model => Assert.Equal(872_000, model.MaxWindow));
    }

    public static TheoryData<string, string, string?> Unproven() => new()
    {
        { "no file", "{}", null },
        { "not a list", "{}", "{" },
        { "another model", "{}", $$"""{"models":[{{KeptSol}}]}""" },
        { "a copy that is not of this listing", "{}", $$"""{"models":[{{KeptAstra.Replace("persistent", "high")}}]}""" },
        { "no share to use", "{}", $$"""{"models":[{{KeptAstra.Replace("95", "null")}}]}""" },
        { "a list of the person's own", """{"model_catalog_json":"/own.json"}""", $$"""{"models":[{{KeptAstra}}]}""" },
        { "settings nobody can read", "null", $$"""{"models":[{{KeptAstra}}]}""" },
    };

    [Theory, MemberData(nameof(Unproven))]
    public async Task A_window_nothing_proves_is_left_unsaid_and_the_model_stays(string why, string config, string? kept)
    {
        var model = Assert.Single(await Models(new(Config: config, Kept: kept), Astra));
        Assert.True(model is { Window: null, DisplayName: "GPT-6.3-Astra", DefaultEffort: "medium" }, why);
    }

    [Fact]
    public async Task An_effort_set_in_the_home_is_the_default_of_each_model_that_has_it()
    {
        var models = await Models(new(Config: """{"model_reasoning_effort":"ultra"}"""), $"{Astra},{Sol}");
        // What Codex does with a level the model lacks is not in the listing.
        Assert.Equal([null, "ultra"], models.Select(m => m.DefaultEffort));
    }

    [Theory]
    [InlineData(@"\\?\C:\agent-home\codex", "windows", @"\\?\C:\agent-home\codex\models_cache.json")]
    [InlineData("/agent-home/codex", "linux", "/agent-home/codex/models_cache.json")]
    public async Task More_models_need_no_more_questions_and_the_copy_is_read_in_the_home_the_server_names(string folder, string os, string file)
    {
        static string[] Asked(List<JsonElement> sent) => [.. sent.Select(s => s.GetProperty("method").GetString()!)];
        var (_, one) = await Check(new(folder, os), Astra);
        var (_, two) = await Check(new(folder, os), $"{Astra},{Sol}");
        Assert.Equal(Asked(one), Asked(two));
        Assert.Equal(file, Assert.Single(two, s => s.GetProperty("method").GetString() == "fs/readFile").GetProperty("params").GetProperty("path").GetString());
    }
}
