using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

/// <summary>A described program at work, by the description the repository ships for it. The lines are trimmed from claude-agent-acp 0.109.1 on this machine
/// (2026-12-24), over a stand-in for the program it starts itself, so no model wrote any of the words.</summary>
public sealed class DescribedTests
{
    static readonly AcpProgram Shipped = AcpProgram.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "claude-acp.json")));
    const string Offered = """{"value":"default","name":"Default (recommended)","description":"Opus 5.6"},{"value":"sonnet","name":"Sonnet 5.6"},{"value":"claude-opus-5-5","name":"Opus 5.5"}""";

    static string Options(string model = "default", string effort = "high") => Fill("""
        [{"id":"model","name":"Model","category":"model","type":"select","currentValue":"@MODEL@","options":[@OFFERED@]},
         {"id":"effort","name":"Effort","category":"thought_level","type":"select","currentValue":"@EFFORT@","options":[{"value":"default","name":"Default"},{"value":"low","name":"Low"},{"value":"high","name":"High"}]}]
        """, ("@MODEL@", model), ("@EFFORT@", effort), ("@OFFERED@", Offered));

    static AcpSession Working(params string[] doors)
    {
        var start = Start with { Cast = new("claude-acp", "default", "high"), Doors = Start.Doors.AddRange(doors.Select(d => KeyValuePair.Create(d, new RunDoor(d, "Return", "result")))) };
        var acp = new AcpSession(start, Shipped.Dialect(), "tree", []);
        acp.Open();
        acp.Read(Initialized);
        acp.Read(Took(2, Options(effort: "default")).Replace("\"result\":{", $"\"result\":{{\"sessionId\":\"{SessionId}\","));
        acp.Read(Took(3, Options(effort: "default")));
        Assert.Equal(new Tier("default", "high"), Assert.IsType<Ready>(Assert.Single(acp.Read(Took(4, Options())).Publish)).Expects);
        acp.Turn(1, new(1, Entry.Brief, "go"));
        return acp;
    }

    static Report[] Told(AcpSession acp, params string[] updates) =>
        [.. updates.SelectMany(update => acp.Read(Update(JsonElement.Parse(update))).Publish)];

    static string Words(string message, string text) => $$"""{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"{{text}}"},"messageId":"{{message}}"}""";
    static string Answering(string model, int used = 6040) => $$$"""{"sessionUpdate":"usage_update","used":{{{used}}},"size":200000,"_meta":{"_claude/model":"{{{model}}}"}}""";

    /// <summary>Its model writes the input while the call already stands, so the first word of a call has none.</summary>
    [Fact]
    public void A_call_is_known_by_all_that_was_told_of_it()
    {
        var acp = Working();
        var read = Told(acp,
            """{"_meta":{"claudeCode":{"toolName":"Read"}},"toolCallId":"r","sessionUpdate":"tool_call","name":"Read","rawInput":{},"status":"pending","title":"Read File","kind":"read","content":[],"locations":[]}""",
            """{"toolCallId":"r","sessionUpdate":"tool_call_update","rawInput":{"file_path":"/work/notes.md"},"title":"Read notes.md","locations":[{"path":"/work/notes.md","line":1}]}""",
            """{"toolCallId":"r","sessionUpdate":"tool_call_update","status":"completed","rawOutput":"1\tone\n2\ttwo","content":[{"type":"content","content":{"type":"text","text":"```\n1\tone\n2\ttwo\n```"}}]}""");
        var seen = Assert.Single(read.OfType<ActProposed>());
        Assert.Equal((ActClass.Read, """{"file_path":"/work/notes.md"}""", new ActAbout(Deed.Read) { Tool = "Read" }), (seen.Class, seen.Input, seen.About));
        Assert.Equal([new FileLocation("/work/notes.md", 1)], seen.Files!);
        Assert.Equal("1\tone\n2\ttwo", Assert.IsType<ActDone>(read[^1]).Result);

        var ran = Told(acp,
            """{"toolCallId":"b","sessionUpdate":"tool_call","name":"Bash","rawInput":{},"status":"pending","title":"Terminal","kind":"execute","content":[]}""",
            """{"toolCallId":"b","sessionUpdate":"tool_call_update","rawInput":{"command":"npm test"},"title":"npm test"}""",
            """{"toolCallId":"b","sessionUpdate":"tool_call_update","rawInput":{"command":"npm test","description":"Run the tests"},"content":[{"type":"content","content":{"type":"text","text":"Run the tests"}}]}""",
            """{"toolCallId":"b","sessionUpdate":"tool_call_update","status":"completed","rawOutput":"12 passed","content":[{"type":"content","content":{"type":"text","text":"```console\n12 passed\n```"}}]}""");
        seen = Assert.Single(ran.OfType<ActProposed>());
        Assert.Equal((ActClass.Run, "npm test", new ActAbout(Deed.Run, "npm test") { Tool = "Bash", Note = "Run the tests" }), (seen.Class, seen.Input, seen.About));
        Assert.Equal("12 passed", Assert.IsType<ActDone>(ran[^1]).Result);
    }

    /// <summary>What a call ends with, or what went wrong, takes the place of the change it showed. The change is still what it did.</summary>
    [Fact]
    public void An_edit_keeps_the_change_it_showed_and_its_words_are_no_json()
    {
        var acp = Working();
        var told = Told(acp,
            """{"toolCallId":"e","sessionUpdate":"tool_call","name":"Edit","rawInput":{"file_path":"/work/notes.md"},"status":"pending","title":"Edit notes.md","kind":"edit","content":[{"type":"diff","path":"/work/notes.md","oldText":"one\ntwo","newText":"one\n2"}],"locations":[{"path":"/work/notes.md"}]}""",
            """{"toolCallId":"e","sessionUpdate":"tool_call_update","content":[{"type":"content","content":{"type":"text","text":"Checked."}}]}""",
            """{"toolCallId":"e","sessionUpdate":"tool_call_update","status":"completed","rawOutput":"The file has been updated."}""");
        Assert.Equal([new FileLocation("/work/notes.md") { Patch = " one\n-two\n+2" }], Assert.Single(told.OfType<ActProposed>()).Files!);
        Assert.Equal("The file has been updated.", Assert.IsType<ActDone>(told[^1]).Result);
    }

    [Theory]
    [InlineData("```js\na\n```", "a")]
    [InlineData("````md\n```js\na\n```\n````", "```js\na\n```")]
    [InlineData("```\n```", "")]
    [InlineData("```\na\n```\nand\n```\nb\n```", "```\na\n```\nand\n```\nb\n```")]
    [InlineData("so: ```a```", "so: ```a```")]
    public void Only_a_block_around_the_whole_of_a_result_is_taken_off(string given, string kept)
    {
        var told = Told(Working(), JsonSerializer.Serialize(new
        {
            toolCallId = "r", sessionUpdate = "tool_call_update", kind = "read", status = "completed", content = new[] { new { type = "content", content = new { type = "text", text = given } } },
        }));
        Assert.Equal(kept, Assert.IsType<ActDone>(told[^1]).Result);
    }

    /// <summary>The call between them is Daoris's own and is heard of elsewhere, so nothing here would part them.</summary>
    [Fact]
    public void Two_messages_stay_two_around_a_call_of_daoris_s_own()
    {
        var acp = Working("hand_back");
        const string call = """{"toolCallId":"h","sessionUpdate":"tool_call","name":"mcp__daoris__hand_back","rawInput":{},"status":"pending","title":"daoris: hand_back","kind":"other","content":[]}""";
        Assert.Equal([new Text(1, "It is changed.")], Told(acp, Words("m1", "It is "), Words("m1", "changed."), call).OfType<Text>());
        var granted = acp.Read($$$"""{"id":1,"method":"session/request_permission","params":{"sessionId":"{{{SessionId}}}","toolCall":{"toolCallId":"h","rawInput":{"result":"done"}},"options":[{"optionId":"allow-once","kind":"allow_once"},{"optionId":"reject","kind":"reject_once"}]}}""");
        Assert.Empty(granted.Publish);
        Assert.Equal("allow-once", Frame(Assert.Single(granted.Send)).GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());
        Told(acp, """{"toolCallId":"h","sessionUpdate":"tool_call_update","status":"completed","rawOutput":[{"type":"text","text":"kept"}]}""", Words("m2", "Handed back."));
        Assert.Equal([new Text(1, "Handed back."), new Partial(1, "More.")], Told(acp, Words("m3", "More.")));
    }

    /// <summary>An agent writes the title of some of its calls. Once a call has a name, no title makes it one of Daoris's.</summary>
    [Fact]
    public void A_later_title_does_not_make_a_named_call_one_of_daoris_s()
    {
        var acp = Working("hand_back");
        Told(acp, """{"toolCallId":"s","sessionUpdate":"tool_call","name":"Skill","rawInput":{},"title":"Skill","kind":"other"}""");
        var asked = acp.Read($$$"""{"id":1,"method":"session/request_permission","params":{"sessionId":"{{{SessionId}}}","toolCall":{"toolCallId":"s","title":"daoris_hand_back"},"options":[{"optionId":"allow-once","kind":"allow_once"}]}}""");
        Assert.Empty(asked.Send);
        Assert.True(Assert.Single(asked.Publish.OfType<ActProposed>()).NeedsDecision);
    }

    /// <summary>A choice such as `default` is no model. The program says which one answered, at the effort that was set.</summary>
    [Fact]
    public void The_model_that_answers_goes_by_its_own_name_and_keeps_the_effort()
    {
        var acp = Working();
        Assert.Empty(Told(acp, Answering("claude-opus-5-6")));
        Assert.Equal<Report>([new Ran(1, "claude-acp", null, "claude-opus-5-6", "high"), new Fill(1, 6040, 200_000, "claude-opus-5-6"), new Partial(1, "Hi.")], Told(acp, Words("m1", "Hi.")));
        var end = acp.Read("""{"id":5,"result":{"stopReason":"end_turn","usage":{"inputTokens":900,"outputTokens":40}}}""").Publish;
        Assert.Equal<Report>([new Text(1, "Hi."), new Usage(1, 900, 40), new TurnEnded(1, "yielded")], end);

        // Known from the turn before, it is right from the first word.
        acp.Turn(2, new(2, Entry.Brief, "again"));
        Assert.Equal(new Ran(2, "claude-acp", null, "claude-opus-5-6", "high"), Told(acp, Words("m2", "Yes."))[0]);
        // Another one that it also offers by name took over. The effort was not set for that.
        Assert.Empty(Told(acp, Answering("claude-opus-5-5", 7000)));
        Assert.Equal<Report>([new Ran(2, "claude-acp", null, "claude-opus-5-5", null), new Fill(2, 7000, 200_000, "claude-opus-5-5"), new Partial(2, " So.")], Told(acp, Words("m2", " So.")));
        // A choice made in the session is its own model again until the program says more.
        Told(acp, $$"""{"sessionUpdate":"config_option_update","configOptions":{{Options("sonnet", "low")}}}""");
        Assert.Equal(new Ran(2, "claude-acp", null, "sonnet", "low"), Told(acp, Words("m2", " Then."))[0]);
    }

    [Theory]
    [InlineData("1798106400", "2026-12-24T10:00:00Z")]
    [InlineData("1798106400000", "2026-12-24T10:00:00Z")]
    [InlineData("\"2026-12-24T18:00:00+08:00\"", "2026-12-24T10:00:00Z")]
    [InlineData("\"soon\"", null)]
    [InlineData("null", null)]
    public void A_limit_is_known_by_the_program_s_word_and_ends_when_it_says(string resets, string? at)
    {
        var acp = Working();
        var limited = acp.Read(Fill("""{"id":5,"error":{"code":-32603,"message":"You have hit your session limit","data":{"errorKind":"rate_limit","rateLimit":{"status":"rejected","resetsAt":@AT@,"rateLimitType":"five_hour"}}}}""", ("@AT@", resets)));
        Assert.Equal<Report>([new LimitHit(null, at is null ? null : DateTimeOffset.Parse(at)), new TurnEnded(1, "limited")], limited.Publish);
    }

    /// <summary>The names of its fields are no words of its own.</summary>
    [Fact]
    public void A_failure_that_only_shows_the_state_of_a_limit_is_no_limit()
    {
        var failed = Working().Read("""{"id":5,"error":{"code":-32603,"message":"Overloaded","data":{"errorKind":"overloaded","rate_limit":{"status":"allowed"}}}}""");
        Assert.Equal<Report>([TurnEnded.ProviderFailure(1, "Overloaded")], failed.Publish);
    }

    [Theory]
    [InlineData(""" "pointers": { "model": "_meta/model" } """, "`pointers.model`")]
    [InlineData(""" "pointers": { "resets": "" } """, "`pointers.resets`")]
    [InlineData(""" "pointers": { "where": "/a" } """, "where")]
    [InlineData(""" "signInPaste": true """, "`signInPaste`")]
    [InlineData(""" "signInBrowser": true """, "`signInBrowser`")]
    [InlineData(""" "signInMethod": " " """, "`signInMethod`")]
    [InlineData(""" "signIn": ["plot", "login"], "signInMethod": "plan" """, "`signInMethod`")]
    [InlineData(""" "asks": { "classes": ["write"], "meta": ["a"] } """, "meta")]
    public void A_description_that_cannot_be_followed_is_refused_by_the_field(string field, string named) =>
        Assert.Contains(named, Assert.Throws<FormatException>(() => AcpProgram.Read($$"""{ "name": "plot", "command": ["plot"], {{field}} }""")).Message);

    /// <summary>What it leaves unpromised a role can still allow. A class that waits must be one the program really asks about.</summary>
    [Fact]
    public void The_shipped_description_carries_a_careful_role_and_a_reader()
    {
        var card = new AcpDriver(Shipped, new FakeClock()).Describe();
        Assert.Equal([ActClass.Read, ActClass.Write, ActClass.Run, ActClass.Fetch, ActClass.Helper], card.Own.Keys.Order());
        Assert.Equal(ActClass.Read, Assert.Single(card.ReadOnly));
        Assert.Equal("default", card.Resolve(null)!.Name);
        Assert.Equal("Claude", card.FamilyOf("claude-opus-5-6"));
        foreach (var way in new[] { Shipped.Asks!, Shipped.ReadOnly! })
        {
            var tools = way.Meta!["claudeCode"]!["options"]!["tools"]!.AsArray().Select(t => t!.ToString()).ToArray();
            // A helper's acts would not all be asked about, and a plan would leave the mode that is promised.
            Assert.DoesNotContain(tools, t => t is "Agent" or "Task" or "EnterPlanMode" or "ExitPlanMode");
            if (way == Shipped.ReadOnly) Assert.Equal(["Read", "Glob", "Grep"], tools);
            else Assert.Empty(Shipped.Asks!.Meta!["claudeCode"]!["options"]!["settings"]!["permissions"]!["ask"]!.AsArray().Select(t => t!.ToString()).Except(tools));
        }
    }
}
