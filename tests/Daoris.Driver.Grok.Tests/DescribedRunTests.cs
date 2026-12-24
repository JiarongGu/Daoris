using System.Text.Json;
using Daoris.Configuration;
using Daoris.Driver.Acp;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

/// <summary>The account and the opening of a described program that says more than the least.</summary>
public sealed partial class RunTests
{
    /// <summary>A program with an account of its own: how it signs in, what it says of that, and whether it opens a session.</summary>
    async Task<(Task<AccountReport> Report, List<string> Asked)> Checked(string[] states, string methods = "[]", bool login = false, bool statusOnly = false, string more = "")
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        List<string> asked = [];
        processes.Register("plot", async (program, killed) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            var told = 0;
            while (await input.ReadLineAsync(ct) is { } line)
            {
                var request = JsonElement.Parse(line);
                var (id, method) = (request.GetProperty("id").GetInt32(), request.GetProperty("method").GetString()!);
                asked.Add(request.GetProperty("params").TryGetProperty("methodId", out var by) ? $"{method} {by}" : method);
                var state = method == "auth/status" ? states[Math.Min(told++, states.Length - 1)] : "";
                await Send(Fill(method switch
                {
                    "initialize" => """{"id":@ID@,"result":{"protocolVersion":1,"authMethods":@METHODS@,"agentCapabilities":{"auth":{@STATUS@},"sessionCapabilities":{"delete":{}}}}}""",
                    "auth/status" when state != "fails" => """{"id":@ID@,"result":{"state":"@STATE@","accounts":[{"label":"Old"},{"label":"Max","active":true,"email":"agent@example.test"}]}}""",
                    "auth/status" => """{"id":@ID@,"error":{"code":-32603,"message":"not now"}}""",
                    "session/new" => """{"id":@ID@,"result":{"sessionId":"s","models":{"currentModelId":"sky","availableModels":[{"modelId":"sky"}]}}}""",
                    _ => """{"id":@ID@,"result":{}}""",
                }, ("@ID@", id.ToString()), ("@METHODS@", methods), ("@STATUS@", states.Length > 0 ? "\"status\":{}" : ""), ("@STATE@", state)));
            }
            return 0;
        });
        var driver = new AcpDriver(AcpProgram.Read($$"""{ "name": "plot", "command": ["plot"]{{more}} }"""), new FakeClock());
        return (driver.Accounts.Read(new Checking(machine) { StatusOnly = statusOnly }, login, _ => { }, ct), asked);
    }

    /// <summary>A program's word for its account goes before what its ways to sign in suggest. One that does not know yet is asked again when its session stands.</summary>
    [Theory]
    [InlineData("authenticated", "[]", AccountPhase.SignedIn, "agent@example.test")]
    [InlineData("not_required", """[{"id":"own"}]""", AccountPhase.NoSignIn, null)]
    [InlineData("unauthenticated", """[{"id":"own"}]""", AccountPhase.SignedOut, null)]
    [InlineData("unknown authenticated", """[{"id":"own"}]""", AccountPhase.SignedIn, "agent@example.test")]
    [InlineData("unknown unauthenticated", """[{"id":"own"}]""", AccountPhase.SignedOut, null)]
    [InlineData("fails", """[{"id":"own"}]""", AccountPhase.SignedIn, null)]
    [InlineData("unknown", "[]", AccountPhase.NoSignIn, null)]
    [InlineData("", """[{"id":"own"}]""", AccountPhase.SignedIn, null)]
    [InlineData("", "[]", AccountPhase.NoSignIn, null)]
    public async Task An_account_is_what_its_program_says_it_is(string states, string methods, AccountPhase phase, string? identity)
    {
        var (reading, asked) = await Checked(states.Split(' ', StringSplitOptions.RemoveEmptyEntries), methods);
        var report = await reading;
        Assert.Equal((phase, identity), (report.Phase, report.Identity));
        Assert.Equal(phase == AccountPhase.SignedOut ? null : ["sky"], report.Models);
        // A session opened only to be asked is taken away again, whatever it told.
        Assert.Equal(asked.Contains("session/new"), asked.Contains("session/delete"));
    }

    [Fact]
    public async Task An_account_that_is_known_needs_no_session_to_say_so_again()
    {
        var (reading, asked) = await Checked(["authenticated"], statusOnly: true);
        Assert.Equal(new(AccountPhase.SignedIn, "agent@example.test"), await reading);
        Assert.Equal(["initialize", "auth/status"], asked);
    }

    /// <summary>One maker's first way is a key that is paid by use, and the plan a person has is another.</summary>
    [Theory]
    [InlineData("", "key")]
    [InlineData(""", "signInMethod": "plan" """, "plan")]
    [InlineData(""", "signInMethod": "gone" """, null)]
    [InlineData(""", "signInMethod": "shell" """, null)]
    public async Task A_program_with_several_ways_to_sign_in_is_asked_for_the_one_described(string more, string? method)
    {
        var (reading, asked) = await Checked([], """[{"id":"shell","type":"terminal"},{"id":"key"},{"id":"plan","type":"agent"}]""", login: true, more: more);
        if (method is null)
        {
            Assert.Contains("key, plan", (await Assert.ThrowsAsync<IOException>(() => reading)).Message);
            return;
        }
        Assert.Equal(AccountPhase.SignedIn, (await reading).Phase);
        Assert.Equal($"authenticate {method}", asked[1]);
    }

    /// <summary>Some programs take what narrows them only with the session, in the field the protocol leaves to them.</summary>
    [Theory]
    [InlineData("free", null)]
    [InlineData("careful", """{"plot":{"ask":["Write"]}}""")]
    [InlineData("reader", """{"plot":{"tools":["Read"]}}""")]
    public async Task A_role_s_way_to_start_can_go_with_the_session(string role, string? meta)
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        JsonElement opened = default;
        processes.Register("plot", async (program, killed) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            await Answer("initialize", Initialized);
            opened = (await Answer("session/new", Created().Replace("grok-4.7", "sky"))).GetProperty("params");
            await Answer("session/set_config_option", Configured(3).Replace("grok-4.7", "sky"));
            return await input.ReadLineAsync(ct) is null ? 0 : 1;
        });
        var driver = new AcpDriver(AcpProgram.Read("""
            { "name": "plot", "command": ["plot"], "asks": { "classes": ["write"], "meta": { "plot": { "ask": ["Write"] } } },
              "readOnly": { "classes": ["read"], "meta": { "plot": { "tools": ["Read"] } } } }
            """), new FakeClock());
        var start = Start with { Cast = new("plot", "sky", null), ReadOnly = role == "reader" };
        if (role == "careful") start = start with { Own = OwnRules.Free.With(Cell.Ask, ActClass.Write) };
        await using (await driver.Open(start, this, machine, ct)) await Next<Ready>();
        Assert.Equal(meta, opened.TryGetProperty("_meta", out var given) ? given.GetRawText() : null);
    }
}
