using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

/// <summary>On Windows a thread that asks nobody is refused every command, reads included, where its account has no sandbox (note 218).</summary>
public sealed class ReaderSandboxTests : Rows
{
    static readonly RunStart Reader = Start with { ReadOnly = true };

    static JsonElement Said(Reading start) => JsonElement.Parse(start.Lines.Last()).GetProperty("params");
    static string? Given(Reading start) => Said(start).GetProperty("config").Field("windows").Said("sandbox");
    static Ready Opened(Reading start) => Assert.IsType<Ready>(Assert.Single(
        Reply(Thread(start, policy: Said(start).GetProperty("approvalPolicy")), new { data = Array.Empty<object>() }).Reports));

    [Fact]
    public void A_reader_whose_account_has_no_sandbox_brings_one_for_its_own_thread_and_finds_that_thread_again()
    {
        var start = Checked(level: null, launch: Launch.For(Reader, Required));
        Assert.Equal("unelevated", Given(start));
        Assert.Equal(("read-only", "never"), (Said(start).GetProperty("sandbox").GetString(), Said(start).GetProperty("approvalPolicy").GetString()));
        var ready = Opened(start);
        Assert.Equal("unelevated", Launch.SandboxOf(ready));

        var again = Checked(level: null, launch: Launch.For(Reader with { Mark = ready.Mark }, Required));
        Assert.Equal("thread/resume", JsonElement.Parse(again.Lines.Last()).GetProperty("method").GetString());
        Assert.Equal("unelevated", Given(again));
    }

    [Theory]
    [InlineData("elevated", "windows")]
    [InlineData("unelevated", "windows")]
    [InlineData("mxc", "windows")]
    [InlineData(null, "linux")]
    public void A_reader_leaves_an_account_that_has_one_and_another_system_as_they_are(string? level, string os)
    {
        var start = Checked(level, Launch.For(Reader, Required), os);
        Assert.Null(Given(start));
        Assert.Equal(level, Launch.SandboxOf(Opened(start)));
    }

    [Fact]
    public void An_agent_that_can_be_asked_works_without_one()
    {
        var start = Checked(level: null);
        Assert.Null(Given(start));
        Assert.Equal("disabled", Launch.SandboxOf(Opened(start)));
    }

    // As Codex 0.180 sends them. A named server stands where Codex otherwise names itself, and is then in the arguments too.
    [Theory]
    [InlineData("codex", "list_mcp_resources", "{}", ActClass.Read)]
    [InlineData("codex", "list_mcp_resource_templates", "{}", ActClass.Read)]
    [InlineData("notes", "list_mcp_resources", """{"server":"notes"}""", ActClass.Read)]
    [InlineData("notes", "read_mcp_resource", """{"server":"notes","uri":"note://a"}""", ActClass.Read)]
    [InlineData("notes", "read_mcp_resource", "{}", ActClass.Other)]
    [InlineData("notes", "write_note", """{"server":"notes"}""", ActClass.Other)]
    public void Looking_at_what_a_server_offers_is_a_read_and_a_servers_own_tool_is_not(string server, string tool, string arguments, ActClass of)
    {
        var item = new { type = "mcpToolCall", id = "m", server, tool, arguments = JsonElement.Parse(arguments), status = "completed" };
        var act = Assert.IsType<ActProposed>(Item(Begin().State, item, true).Reports.Single());
        Assert.Equal((of, $"{server}/{tool}"), (act.Class, act.About!.Tool));
    }
}
