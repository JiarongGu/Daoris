using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;

namespace Daoris.Plugins.Windows.Tests;

public sealed class ProcessTest
{
    [Fact]
    public async Task A_real_program_reads_one_call_and_returns_the_answer_through_Hal()
    {
        using var scratch = new Scratch("plugin ");
        var home = new WindowsPaths().FromSystem(scratch.Path).Text;
        const string script = """
            const input = JSON.parse(require("node:fs").readFileSync(0, "utf8"));
            console.log(JSON.stringify({request: input.request, result: input.tool + " " + input.arguments.text}));
            """;
        Directory.CreateDirectory(scratch.Sub("settings"));
        var machine = new { version = 1, plugins = new { orchard = new {
            folder = home, command = new[] { "node", "-e", script },
            tools = new { pick = new { description = "Pick one", input = new { required = new[] { "text" } } } }
        } } };
        var lease = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(lease);
        var ct = bound.Token;
        await File.WriteAllTextAsync(scratch.Sub("settings/machine.json"), JsonSerializer.Serialize(machine), ct);
        var clock = TimeProvider.System;
        var services = new Services(HalService.Member, ConfigurationService.Member, AdmissionService.Member,
            PluginService.Member, WindowAsks.Member);
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, services.Charter, TimeSpan.FromSeconds(1), lease);
        var handles = services.Attach(kernel);
        var hal = await HalService.OpenAsync(handles["hal"], new SystemFiles(clock), new SystemProcesses(), new SystemLoad(), 4, lease, clock, ct);
        var serving = hal.RunAsync();
        var config = (await ConfigurationService.OpenAsync(handles["config"], services, home, lease, clock, ct)).RunAsync();
        var admission = (await AdmissionService.OpenAsync(handles["admission"], home, lease, clock, ct)).RunAsync();
        var plugins = (await PluginService.OpenAsync(handles["plugins"], lease, clock, ct, new(new WindowsPlatform().ProgramEnvironment))).RunAsync();
        try
        {
            var open = await handles["window"].CallAsync(new(ConfigurationService.Prepare, "s")
            {
                Request = true, Deadline = clock.GetUtcNow() + lease,
                Attrs = Attrs.None.With("session", "s").With("role", "writer").With("attempt", 1),
            }, cancel: ct);
            var given = Given.FromBody(open.Reply!.Message.Body);
            await using var agent = kernel.Attach(given.Consumer!.Value);
            var answer = await agent.CallAsync(new("act.plugin.orchard.pick@1", "s")
            {
                Request = true, Deadline = clock.GetUtcNow() + lease, Key = "fruit",
                Body = """{"text":"苹果"}""",
            }, cancel: ct);
            Assert.True(answer.Reply?.Message.Kind == RuntimeProtocol.Done, answer.Reply?.Message.Text ?? answer.Word);
            Assert.Equal("pick 苹果", answer.Reply!.Message.Text);
        }
        finally
        {
            foreach (var name in new[] { "plugins", "admission", "config", "hal" }) await handles[name].DisposeAsync();
            await Task.WhenAll(plugins, config, admission, serving).WaitAsync(ct);
        }
    }
}
