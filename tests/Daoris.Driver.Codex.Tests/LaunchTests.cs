using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class LaunchTests : Rows
{
    [Fact]
    public void A_reader_never_approves_an_escalation_and_checks_the_echo()
    {
        var launch = Launch.For(Start with { ReadOnly = true }, Required);
        var start = Checked(launch: launch);
        Assert.Equal("never", Request(start, "ThreadStartParams").GetProperty("approvalPolicy").GetString());
        Assert.Equal(threadId, Request(Thread(start, policy: "never"), "ListMcpServerStatusParams").GetProperty("threadId").GetString());
        Assert.Empty(Thread(start).Lines);
    }

    [Fact]
    public void A_dedicated_home_and_strict_overrides_keep_turns_with_the_runtime()
    {
        Assert.Equal(("codex", Start.Folder), (Launching.Program, Launching.Folder));
        Assert.Equal(("required", "given", "/cast", 3), (Launching.Environment["systemroot"], Launching.Environment["Path"],
            Launching.Environment["CODEX_HOME"], Launching.Environment.Count));
        Assert.ThrowsAny<ArgumentException>(() => Launch.For(Start with { Env = Start.Env.Clear() }, new(Launching.Environment, Required.Names)));
        Assert.Equal(["app-server", "--strict-config"], Launching.Arguments.Take(2));
        var settings = Launching.Arguments.Skip(2).Chunk(2).Select(pair => { Assert.Equal("-c", pair[0]); return pair[1]; }).ToArray();
        Assert.Contains("project_doc_max_bytes=0", settings);
        Assert.Contains("history.persistence=\"none\"", settings);
        foreach (var flag in new[] { "hooks", "guardian_approval", "memories", "plugins", "apps", "goals", "multi_agent",
            "multi_agent_v2", "default_mode_request_user_input" }) Assert.Contains($"features.{flag}=false", settings);
        Assert.Contains("tools.experimental_request_user_input.enabled=false", settings);
        Assert.Contains("hooks.PermissionRequest=[]", settings);
        Assert.Contains("hooks.PreToolUse=[]", settings);
        var card = new CodexDriver([new("m", 2048)], TimeProvider.System).Describe();
        Assert.Equal(("codex", Seeding.Plain, false, true), (card.Provider, card.Seeding, card.DeliversRefusalReason, card.MidTurn));
        Assert.Equal((Hold.Waits, Hold.Absent, Hold.Omits), (card.Own[ActClass.Write], card.Own[ActClass.Helper], card.Own[ActClass.Run]));
        Assert.DoesNotContain("web_search=\"disabled\"", settings);
        Assert.Contains("web_search=\"disabled\"", Launch.For(Start with { Own = OwnRules.Free.With(Cell.Refused, ActClass.Fetch) }, Required).Arguments);
    }

    [Theory]
    [InlineData("elevated")]
    [InlineData("unelevated")]
    [InlineData("mxc")]
    [InlineData(null)]
    public void Only_a_checked_thread_is_ready(string? level)
    {
        var init = Request(Codec.Open(Launching, "tree"), "InitializeParams");
        Assert.True(init.GetProperty("capabilities").GetProperty("experimentalApi").GetBoolean());
        var config = Initialized();
        Assert.Equal("initialized", JsonElement.Parse(config.Lines.First()).GetProperty("method").GetString());
        var check = Request(config, "ConfigReadParams");
        Assert.True(check.GetProperty("includeLayers").GetBoolean());
        Assert.Equal(Start.Folder, check.GetProperty("cwd").GetString());
        var start = Checked(level);
        var p = Request(start, "ThreadStartParams");
        Assert.Equal(Start.Cast.Effort, p.GetProperty("config").GetProperty("model_reasoning_effort").GetString());
        Assert.Equal(("read-only", "user", Start.Cast.Model, Start.Folder), (p.GetProperty("sandbox").GetString(),
            p.GetProperty("approvalsReviewer").GetString(), p.GetProperty("model").GetString(), p.GetProperty("cwd").GetString()));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(Policy), p.GetProperty("approvalPolicy")));
        var thread = Thread(start);
        Assert.Equal(threadId, Request(thread, "ListMcpServerStatusParams").GetProperty("threadId").GetString());
        Assert.Empty(config.Reports.Concat(start.Reports).Concat(thread.Reports));
        var ready = Open(level);
        var report = Assert.IsType<Ready>(Assert.Single(ready.Reports));
        Assert.Equal(("tree", false, level ?? "disabled"), (report.Tree, report.Seeded, Launch.SandboxOf(report)));
        Assert.Equal("account/rateLimits/read", JsonElement.Parse(Assert.Single(ready.Lines)).GetProperty("method").GetString());
    }

    [Fact]
    public void On_a_case_sensitive_system_the_launch_keeps_each_spelling_and_reads_the_home_by_its_exact_name()
    {
        var system = Required with { Names = StringComparison.Ordinal };
        var exact = Start with { Env = Start.Env.Remove("codex_home").Add(Launch.AccountHome, "/cast") };
        var launch = Launch.For(exact, system);
        Assert.Equal(("base", "given", "/cast"), (launch.Environment["Path"], launch.Environment["PATH"], launch.Environment[Launch.AccountHome]));
        Assert.ThrowsAny<ArgumentException>(() => Launch.For(Start, system));   // `codex_home` is another variable there
    }

    [Fact]
    public void On_a_case_sensitive_server_distinct_layers_keep_their_names()
    {
        object[] layers = [Layer(new { type = "project", dotCodexFolder = "/CAST" }),
            Layer(new { type = "project", dotCodexFolder = @"/work/draft\notes" })];
        var scan = Reply(Initialized(os: "linux"), new { config = new { }, origins = new { }, layers });
        Assert.Contains("/CAST/rules", scan.RuleFolders);
        Assert.Contains("/cast/rules", scan.RuleFolders);
        Assert.Contains(@"/work/draft\notes/rules", scan.RuleFolders);
    }

    [Fact]
    public void Every_enabled_file_layer_needs_a_rules_read_even_with_no_config_file()
    {
        object[] layers = [Layer(new { type = "system", file = "/system/config.toml" }),
            Layer(new { type = "packagedDefaults", file = "/package/defaults.toml" }),
            Layer(new { type = "project", dotCodexFolder = "/outer/.codex" }),
            Layer(new { type = "project", dotCodexFolder = "/off/.codex" }, new { instructions = "ignored" }, "disabled"),
            Layer(new { type = "sessionFlags" })];
        Reading Scan(RunStart start) => Reply(Initialized(Launch.For(start, Required)), new { config = new { }, origins = new { }, layers });
        var scan = Scan(Start);
        Assert.Empty(scan.Lines);
        Assert.Equal(["/cast/rules", "/outer/.codex/rules", "/package/rules", "/system/rules", "/work/.codex/rules"], scan.RuleFolders.Order());
        var files = scan.RuleFolders.ToDictionary(f => f, _ => new[] { "# allow\nprefix_rule(pattern=['a'], decision='prompt')" });
        Request(Codec.Rules(scan.State, files), "SkillsListParams");
        var (asked, reader) = (Scan(Start with { Own = OwnRules.Free.With(Cell.Ask, ActClass.Write) }), Scan(Start with { ReadOnly = true }));
        foreach (var folder in scan.RuleFolders)
        {
            var changed = new Dictionary<string, string[]>(files);
            changed.Remove(folder);
            Check(changed);
            changed[folder] = [.. files[folder], "prefix_rule(\npattern=['b'],\ndecision = \"allow\",\n)"];
            Check(changed);
        }

        // What the person already lets Codex run unasked is no wider than what a role that allows everything lets it.
        void Check(Dictionary<string, string[]> changed)
        {
            Request(Codec.Rules(scan.State, changed), "SkillsListParams");
            Broken(Codec.Rules(asked.State, changed));
            Broken(Codec.Rules(reader.State, changed));
        }
    }

    static void Broken(Reading r)
    {
        Assert.IsType<RunEnded>(r.Reports.Last());
        Assert.DoesNotContain(r.Reports, x => x is Ready);
        Assert.Empty(r.Lines);
    }

    [Fact]
    public void The_thread_must_use_the_folder_whose_rules_were_checked()
    {
        var start = Checked();
        Broken(Thread(start, cwd: "/other"));
        Broken(Thread(start, threadCwd: "/other"));
        Request(Thread(start, cwd: "/WORK/"), "ListMcpServerStatusParams");
        Broken(Thread(Checked(os: "linux"), cwd: "/WORK/"));
    }

    [Fact]
    public void Omitted_instruction_sources_default_to_an_empty_list()
    {
        var result = JsonSerializer.SerializeToNode(ThreadResult("user", null, "readOnly", "/work", "/work", null, []))!.AsObject();
        result.Remove("instructionSources");
        result.Remove("activePermissionProfile");
        Request(Reply(Checked(), result), "ListMcpServerStatusParams");
        result["instructionSources"] = null;
        Broken(RawReply(Checked(), result));
    }

    [Fact]
    public void Only_the_builtin_read_only_profile_can_accompany_the_legacy_sandbox()
    {
        var start = Checked();
        Request(Thread(start, profile: new { id = ":read-only" }), "ListMcpServerStatusParams");
        Broken(Thread(start, profile: new { id = ":workspace" }));
        Broken(Thread(start, profile: new { id = "custom", extends = ":read-only" }));
        Broken(Thread(start, profile: new { id = ":read-only", extends = ":workspace" }));
    }

    [Fact]
    public void A_settings_update_cannot_replace_the_active_read_only_profile()
    {
        Broken(Codec.Read(Open().State, Tier("actual", null, new { id = ":workspace" })));
    }

    [Fact]
    public void Behaviour_in_config_or_sources_or_a_weaker_thread_policy_refuses_opening()
    {
        Broken(Config(new { developer_instructions = "change" }));
        Broken(Config(new { features = new { hooks = true } }));
        Broken(Config(new { notify = new[] { "program" } }));
        Broken(Config(new { windows = new { sandbox = "unrecognised" } }));
        var start = Checked();
        Broken(Thread(start, sources: ["/work/instructions"]));
        Broken(Thread(start, sandbox: "workspaceWrite"));
        Broken(Thread(start, policy: "never"));
        Broken(Thread(start, reviewer: "auto_review"));
    }

    static string? Mark(RunStart start) => Assert.IsType<Ready>(Assert.Single(Open(launch: Launch.For(start, Required)).Reports)).Mark;

    [Fact]
    public void The_mark_binds_the_thread_to_the_settings_and_the_authored_door_mapping()
    {
        var mark = Mark(Start);
        Assert.Contains(threadId, mark);
        Assert.Equal(mark, Mark(Start with { Run = 5, Plain = "other seed" }));
        Assert.NotEqual(mark, Mark(Start with { Cast = Start.Cast with { Model = "another" } }));
        Assert.NotEqual(mark, Mark(Start with { Doors = Start.Doors.Remove("hand.back").Add("hand-back", Start.Doors["hand.back"]) }));
    }

    static RunStart Split(string description = "Split a task.", string input = """
        {"type":"object","required":["brief"],"properties":{"brief":{"type":"string","minLength":1},"parts":{"type":"integer"}}}
        """) => Start with
        {
            Doors = Start.Doors.Add("split", new("act.split", description, JsonElement.Parse(input), _ => { })),
            Setup = new([SetupPart.Instructions, SetupPart.Skills], [SetupPart.Skills]),
        };

    /// <summary>What a next process puts together in another order is the same offer. Whatever differs in it still opens a new thread (note 207).</summary>
    [Fact]
    public void A_thread_goes_on_with_the_same_offer_in_any_order_and_with_no_other()
    {
        var before = Split();
        var mark = Mark(before);
        var backwards = Comparer<string>.Create((a, b) => string.CompareOrdinal(b, a));
        RunStart[] same =
        [
            before with { Doors = before.Doors.WithComparers(backwards) },
            before with { Env = before.Env.WithComparers(backwards) },
            before with { Setup = new([SetupPart.Skills, SetupPart.Instructions], [SetupPart.Skills]) },
            Split(input: """{"properties":{"parts":{"type":"integer"},"brief":{"minLength":1,"type":"string"}},"required":["brief"],"type":"object"}"""),
        ];
        Assert.All(same, start => Assert.Null(Record.Exception(() => Launch.For(start with { Mark = mark }, Required))));

        RunStart[] others =
        [
            Split(description: "Split it."),
            Split(input: """{"type":"object","required":["brief"],"properties":{"brief":{"type":"string","minLength":2},"parts":{"type":"integer"}}}"""),
            Split(input: """{"type":"object","required":["brief"],"properties":{"brief":{"type":"string","minLength":1}}}"""),
            before with { Doors = before.Doors.Remove("split") },
            before with { Doors = before.Doors.SetItem("split", new("act.other", "Split a task.", before.Doors["split"].InputSchema, _ => { })) },
            before with { Env = before.Env.SetItem("PATH", "other") },
            before with { Setup = new([SetupPart.Instructions], [SetupPart.Skills]) },
            before with { Setup = new([SetupPart.Skills], [SetupPart.Instructions, SetupPart.Skills]) },
            before with { Folder = "/other" },
            before with { ReadOnly = true },
        ];
        Assert.All(others, start => Assert.Throws<MarkRefusedException>(() => Launch.For(start with { Mark = mark }, Required)));
    }

    [Fact]
    public void Routine_startup_notifications_leave_the_handshake_unchanged()
    {
        var config = Initialized();
        foreach (var raw in new[]
        {
            Event("ConfigWarningNotification", new { summary = "warning" }),
            Event("WindowsSandboxSetupCompletedNotification", new { mode = "elevated", success = true }),
            Event("RemoteControlStatusChangedNotification", new { installationId = "id", serverName = "server", status = "disabled" }),
            Event("AccountLoginCompletedNotification", new { success = true })
        })
        {
            var read = Codec.Read(config.State, raw);
            Assert.Empty(read.Reports);
            Assert.Empty(read.Lines);
            Assert.Equal(config.State, read.State);
        }
    }

    [Fact]
    public void The_handshake_cannot_advance_without_layer_evidence_or_on_an_unrelated_error()
    {
        var config = Initialized();
        var wrong = """{"id":"thread/start","error":{"code":-1,"message":"wrong request"}}""";
        Assert.Equal(new Malformed(wrong), Assert.Single(Codec.Read(config.State, wrong).Reports));
        Broken(Reply(config, new { config = new { }, origins = new { } }));
        Broken(Config(new { }, Layer(new { type = "user", file = "/cast/config.toml" }, new { features = new { codex_hooks = true } })));
    }

    [Fact]
    public void A_missing_or_ill_typed_home_check_ends_the_open_instead_of_waiting_for_another_reply()
    {
        Broken(Config(new { windows = "unexpected" }));
        Broken(RawReply(Initialized(), new { config = new { }, origins = new { }, layers = new[] { Layer(new { type = "project" }) } }));
        Broken(RawReply(Thread(Checked()), new { }));
    }

    [Fact]
    public void An_unexpected_MCP_start_or_registration_breaks_the_launch()
    {
        var mcp = Thread(Checked());
        Broken(Codec.Read(mcp.State, Event("McpServerStatusUpdatedNotification", new { threadId, name = "extra", status = "starting" })));
        Broken(Reply(mcp, new { data = new[] { new { name = "extra", authStatus = "unknown", resources = Array.Empty<object>(),
            resourceTemplates = Array.Empty<object>(), tools = new { } } } }));
    }
}
