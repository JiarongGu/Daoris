using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Claude.Tests;

/// <summary>What a check of a sign-in learns of its models (note 189). The rows are as Claude Code sent them on 24 December 2026.</summary>
public sealed class CatalogueTests
{
    [Fact]
    public async Task The_browser_gets_the_return_link_and_the_next_command_gets_no_relay()
    {
        const string actual = "https://example.test/return?redirect_uri=http%3A%2F%2Flocalhost%3A44321";
        Assert.Null(SignIn.Enter([], Environment.ProcessPath!));
        using var time = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var shown = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        AccountStage stage = null!;
        stage = new AccountStage(async program =>
        {
            if (program.Command[^1] == "login")
            {
                await program.Write("https://example.test/paste-code");
                var env = stage.LocalVariables!;
                Assert.Equal(Environment.ProcessPath, env["BROWSER"]);
                using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", env["DAORIS_SIGNIN_PIPE"], System.IO.Pipes.PipeDirection.Out);
                await pipe.ConnectAsync(time.Token);
                using var writer = new StreamWriter(pipe) { AutoFlush = true };
                await writer.WriteLineAsync(actual);
                Assert.Equal(actual, await shown.Task.WaitAsync(time.Token));
                Assert.Equal("sample#return", await program.Input.ReadLineAsync(time.Token));
                return;
            }
            Assert.Empty(stage.LocalVariables!);
            await program.Write("""{"loggedIn":true}""");
        }) { StatusOnly = true };
        var report = await new ClaudeDriver("", [], new FakeClock()).Accounts.Read(stage, true, p =>
        {
            shown.SetResult(p.Pastes ? p.Link : "no place to paste");
            stage.Submit("sample#return");
        }, time.Token);
        Assert.Equal(AccountPhase.SignedIn, report.Phase);
    }

    const string Levels = "\"supportsEffort\":true,\"supportedEffortLevels\":[\"low\",\"medium\",\"high\",\"xhigh\",\"max\"]";
    const string Recommended = $$"""{"value":"default","resolvedModel":"claude-opus-5-6","displayName":"Default (recommended)","description":"Opus 5.6 · For complex work",{{Levels}},"supportsAdaptiveThinking":true,"supportsAutoMode":true,"supportsThinkingOff":false}""";
    const string Opus = $$"""{"value":"opus","resolvedModel":"claude-opus-5-6","displayName":"Opus 5.6","description":"For complex work",{{Levels}},"supportsAdaptiveThinking":true,"supportsAutoMode":true,"supportsThinkingOff":false}""";
    const string Fable = $$"""{"value":"fable","resolvedModel":"claude-fable-5-2","displayName":"Fable 5.2","description":"For your toughest challenges",{{Levels}},"supportsAdaptiveThinking":true,"supportsFastMode":true,"supportsAutoMode":true,"supportsThinkingOff":false}""";
    const string Older = $$"""{"value":"claude-opus-4-6","resolvedModel":"claude-opus-4-6","displayName":"Opus 4.6","overflow":true,"supportsEffort":true,"supportedEffortLevels":["low","medium","high","max"],"supportsAdaptiveThinking":true,"supportsThinkingOff":true}""";
    const string Haiku = """{"value":"claude-haiku-4-5-20251001","resolvedModel":"claude-haiku-4-5-20251001","displayName":"Haiku 4.5","description":"Fastest for quick answers","overflow":true,"supportsThinkingOff":true}""";
    const string InForce = """{"applied":{"model":"claude-opus-5-6","effort":"medium"}}""";

    /// <param name="rows">The listing's rows.</param>
    /// <param name="settings">What the program says is in force. None where it does not know the question, and "ends" where it is gone by then.</param>
    static Task<AccountReport> Check(string rows, string? settings = InForce, string? context = null) =>
        new ClaudeDriver("", [], new FakeClock()).Accounts.Read(new AccountStage(async program =>
        {
            if (program.Command[1] == "auth")
            {
                await program.Write("""{"loggedIn":true,"email":"day@example.test"}""");
                return;
            }
            while (await program.Read() is { } asked)
            {
                var id = asked.GetProperty("request_id").GetString();
                var request = asked.GetProperty("request");
                var list = request.GetProperty("subtype").GetString() == "initialize";
                if (request.GetProperty("subtype").GetString() == "get_context_usage")
                {
                    Assert.Equal("summary", request.GetProperty("detail").GetString());
                    settings = context;
                }
                if (!list && settings == "ends") return;
                await program.Write(list || settings is not null
                    ? $$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{id}}}","response":{{{(list ? $$"""{"models":{{rows}}}""" : settings)}}}}}"""
                    : $$$"""{"type":"control_response","response":{"subtype":"error","request_id":"{{{id}}}","error":"unknown request"}}""");
            }
        }), false, _ => { }, Patience.Token);

    static string Rows(params string[] rows) => $"[{string.Join(',', rows)}]";

    [Fact]
    public async Task The_opening_window_belongs_to_the_model_measured_and_its_aliases_alone()
    {
        var report = await Check(Rows(Recommended, Opus, Fable, Older), context: """{"model":"claude-opus-5-6","maxTokens":540000,"rawMaxTokens":860000}""");
        foreach (var name in new[] { "opus", "default", "claude-opus-5-6" }) Assert.Equal(860000, Named(report, name).Window);
        Assert.Null(Named(report, "fable").Window);
        Assert.Null(Named(report, "claude-opus-4-6").Window);
    }
    static Model Named(AccountReport report, string name) => Assert.Single(report.Catalog!, m => m.Name == name);

    [Fact]
    public async Task An_alias_and_the_model_it_runs_are_both_offered_and_say_the_same()
    {
        var report = await Check(Rows(Recommended, Opus, Fable, Older));
        Assert.Equal(["default", "opus", "fable", "claude-opus-4-6", "claude-opus-5-6", "claude-fable-5-2"], report.Models);
        // A run says the full name, whichever of them it was asked for. A role can also hold on to it.
        Assert.Null(report.ModelProblem("claude-opus-5-6"));
        var (alias, runs) = (Named(report, "opus"), Named(report, "claude-opus-5-6"));
        Assert.Equal(("Opus 5.6", "For complex work"), (runs.DisplayName, runs.Description));
        Assert.Equal((alias.DefaultEffort, 5), (runs.DefaultEffort, runs.Efforts!.Count));
        Assert.Equal(alias.Efforts!, runs.Efforts!);
        Assert.Equal(alias.Features!, runs.Features!);
        Assert.Equal("Default (recommended)", Named(report, "default").DisplayName);

        // Nobody named the model apart from the choice that stands for it.
        var alone = Named(await Check(Rows(Recommended, Fable)), "claude-opus-5-6");
        Assert.Equal((null, null), (alone.DisplayName, alone.Description));
    }

    [Fact]
    public async Task Each_model_keeps_its_own_levels_and_what_it_can_do_as_listed()
    {
        var report = await Check(Rows(Opus, Fable, Older, Haiku));
        Assert.Equal(["low", "medium", "high", "xhigh", "max"], Named(report, "opus").Efforts!);
        Assert.Equal(["low", "medium", "high", "max"], Named(report, "claude-opus-4-6").Efforts!);
        Assert.Equal(["adaptiveThinking"], Named(report, "opus").Features!);
        Assert.Equal(["fast", "adaptiveThinking"], Named(report, "fable").Features!);
        Assert.Equal(["thinkingOff"], Named(report, "claude-haiku-4-5-20251001").Features!);
        // The listing says neither of these for any model.
        Assert.All(report.Catalog!, m => Assert.Equal((null, null), (m.Window, m.Inputs)));
    }

    public static TheoryData<string, string, string[]?> Silences() => new()
    {
        { "left out where others have it", Rows(Opus, """{"value":"small"}"""), [] },
        { "left out everywhere, as an older program does", Rows("""{"value":"other"}""", """{"value":"small"}"""), null },
        { "a plain no", Rows("""{"value":"small","supportsEffort":false}"""), [] },
        { "a yes without the levels", Rows("""{"value":"small","supportsEffort":true}"""), null },
        { "a level nobody can read", Rows("""{"value":"small","supportsEffort":true,"supportedEffortLevels":["low",3]}"""), null },
    };

    [Theory, MemberData(nameof(Silences))]
    public async Task No_effort_is_told_apart_from_an_effort_nobody_told(string said, string rows, string[]? efforts) =>
        Assert.True((Named(await Check(rows), "small").Efforts, efforts) is (null, null) or ({ Count: 0 }, { Length: 0 }), said);

    [Fact]
    public async Task The_effort_in_force_is_the_default_of_the_model_it_was_read_with_alone()
    {
        var report = await Check(Rows(Recommended, Opus, Fable));
        Assert.Equal(["medium", "medium", null, "medium", null], report.Catalog!.Select(m => m.DefaultEffort));
        // It can only be a level the model has.
        Assert.All((await Check(Rows(Opus), InForce.Replace("medium", "future"))).Catalog!, m => Assert.Null(m.DefaultEffort));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ends")]
    [InlineData("{}")]
    public async Task A_program_that_does_not_say_what_is_in_force_still_has_its_models(string? settings)
    {
        var report = await Check(Rows(Opus, Haiku), settings);
        Assert.Equal((AccountPhase.SignedIn, "Opus 5.6"), (report.Phase, Named(report, "opus").DisplayName));
        Assert.All(report.Catalog!, m => Assert.Null(m.DefaultEffort));
    }

    [Fact]
    public async Task A_name_that_asks_for_the_larger_window_says_its_size_and_the_plain_one_does_not()
    {
        var report = await Check(Rows("""{"value":"opus[1m]","resolvedModel":"claude-opus-4-6[1m]","displayName":"Opus 4.6 (1M context)"}""",
            """{"value":"claude-sonnet-4-6[1m]","resolvedModel":"claude-sonnet-4-6","displayName":"Sonnet 4.6 (1M context)"}"""));
        Assert.Equal([("opus[1m]", 1_000_000, "Opus 4.6 (1M context)"), ("claude-sonnet-4-6[1m]", 1_000_000, "Sonnet 4.6 (1M context)"),
            ("claude-opus-4-6[1m]", 1_000_000, "Opus 4.6 (1M context)"), ("claude-sonnet-4-6", null, null)],
            report.Catalog!.Select(m => (m.Name, m.Window, m.DisplayName)));
    }

    [Fact]
    public async Task A_row_nobody_can_start_is_left_out_and_a_listing_of_nothing_else_is_no_listing()
    {
        const string update = """{"value":"cc-update-required-1","displayName":"Update to use","disabled":true}""";
        Assert.Equal(["opus", "claude-opus-5-6"], (await Check(Rows(update, """{"displayName":"nameless"}""", Opus, Opus))).Models);
        Assert.Empty((await Check(Rows(update))).Models!);
        await Assert.ThrowsAsync<IOException>(() => Check(Rows("""{"displayName":"nameless"}""")));
        await Assert.ThrowsAsync<IOException>(() => Check("null"));
    }
}
