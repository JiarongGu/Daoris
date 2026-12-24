using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Extension.Tests;

public sealed class DescribedTests : HostProcess
{
    /// <summary>The OpenCode example as it is shipped, with a stand-in for the one program it starts. The role may not run commands, so the
    /// program is started the way its description says it asks.</summary>
    [Fact]
    public async Task A_program_described_in_a_folder_is_a_driver_with_an_account_a_model_the_roles_rules_and_Daoris_s_tools()
    {
        var dotnet = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "x")))!;
        var folder = Describe(_ => { });
        File.WriteAllText(Path.Combine(Home, Scope.Machine.File(grants: false)), JsonSerializer.Serialize(new
        {
            version = 1, doors = new { run = new { kind = "act.own.run@1", @is = "own" } },
            accounts = new { opencode = new[] { new { name = "mine", env = new { } } } },
            defaults = new
            {
                env = new { PATH = string.Join(Path.PathSeparator, dotnet, Environment.GetFolderPath(Environment.SpecialFolder.System)) },
                cast = new { provider = "opencode", model = "openai/gpt-6.3-astra", effort = "high" },
            },
            roles = new { builder = new { doors = new { run = false } } },
        }));

        await Done("extension", "install", folder);
        Assert.Equal("opencode  1.0.0  drivers", (await Done("extension", "list")).Trim());
        await Serve(async seat =>
        {
            await seat.Press("accounts", "inspect");
            var account = await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?
                .SingleOrDefault(p => p.Provider == "opencode")?.Accounts.SingleOrDefault(a => a is { Busy: false, Phase: not AccountPhase.Unchecked }));
            Assert.Equal(AccountPhase.SignedIn, account.Phase);
            Assert.Equal(["anthropic/claude-sonnet-5-6", "openai/gpt-6.3-astra"], account.Models!);

            var id = (await seat.Press("home", "start", new { role = "builder", folder = Work, text = "Tidy the drafts" })).GetProperty("session").GetString();
            var closed = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == $"session/{id}" && r.Evidence.Close is not null));
            Assert.Equal("careful, openai/gpt-6.3-astra, high, command: reject", closed.Evidence.Close!.Result);
            var turn = (await seat.Open($"session/{id}")).Single(r => r.Evidence.Usage is not null).Evidence;
            Assert.Equal(("opencode", "openai/gpt-6.3-astra", "high"), (turn.Ran!.Provider, turn.Ran.Model, turn.Ran.Effort));
            Assert.Equal((1200, 340, new Report.ReportedCost("0.012", "USD")), (turn.Usage!.Input, turn.Usage.Output, turn.Usage.Cost));
        });
        await Done("extension", "remove", "opencode");
        Assert.DoesNotContain("opencode", await Done("extension", "list"));
    }

    /// <summary>The same program as the only one there is. Its description names a model for a role that names none, as one whose person writes nothing
    /// more has to. The settings hold a name for the account: no search path, role, model or project.</summary>
    [Fact]
    public async Task A_described_program_alone_is_found_where_the_person_has_it_and_starts_a_conversation_with_no_project()
    {
        var folder = Describe(described => described["models"] = new JsonArray("anthropic/claude-sonnet-5-6"));
        File.WriteAllText(Path.Combine(Home, Scope.Machine.File(grants: false)), """{ "version": 1, "accounts": { "opencode": [{ "name": "mine", "env": {} }] } }""");
        await Done("extension", "install", folder);
        await Serve(async seat =>
        {
            await seat.Press("accounts", "inspect");
            await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?
                .SingleOrDefault(p => p.Provider == "opencode")?.Accounts.SingleOrDefault(a => a is { Busy: false, Ready: true }));
            var id = (await seat.Press("home", "start", new { role = "writer", text = "Hello" })).GetProperty("session").GetString();
            var closed = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == $"session/{id}" && r.Evidence.Close is not null));
            Assert.StartsWith("build, anthropic/claude-sonnet-5-6, ", closed.Evidence.Close!.Result);
        });
    }

    // The example with a stand-in for its command, in a folder of its own.
    string Describe(Action<JsonNode> change)
    {
        var described = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "examples", "extensions", "opencode", "acp.json")))!;
        described["command"] = new JsonArray("dotnet", Path.Combine(Output("tests/Daoris.Testing"), "Daoris.Testing.dll"), "acp", "OPENCODE_KEPT");
        described["environment"] = new JsonObject { ["OPENCODE_KEPT"] = "here" };
        change(described);
        var folder = Directory.CreateDirectory(Path.Combine(scratch, "described")).FullName;
        File.WriteAllText(Path.Combine(folder, "acp.json"), described.ToJsonString());
        return folder;
    }
}
