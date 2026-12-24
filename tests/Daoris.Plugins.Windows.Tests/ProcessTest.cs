using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Plugins.Packages;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;

namespace Daoris.Plugins.Windows.Tests;

public sealed class ProcessTest
{
    /// <summary>The example a person would choose from a folder, with a real program behind it: found, installed, called by an agent, and removed.</summary>
    [Fact]
    public async Task The_example_plugin_is_installed_from_its_folder_used_by_an_agent_and_removed()
    {
        using var scratch = new Scratch("plugin ");
        var paths = new WindowsPaths();
        var home = paths.FromSystem(scratch.Path).Text;
        // As a maker's catalogue lays it out: the folder chosen holds the plugin one level down, beside one that is not there.
        var shelf = Directory.CreateDirectory(scratch.Sub("shelf")).FullName;
        Copy(Path.Combine(AppContext.BaseDirectory, "reading-list"), Path.Combine(shelf, "plugins", "reading-list"));
        Directory.CreateDirectory(Path.Combine(shelf, ".some-plugin"));
        await File.WriteAllTextAsync(Path.Combine(shelf, ".some-plugin", "marketplace.json"), """
            { "plugins": [
              { "name": "reading-list", "source": "./plugins/reading-list" },
              { "name": "gone", "source": "./plugins/gone" }, // a catalogue may say more than the folder holds
            ] }
            """);
        var folder = paths.FromSystem(shelf).Text;
        Directory.CreateDirectory(scratch.Sub("settings"));
        var lease = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(lease);
        var ct = bound.Token;
        await File.WriteAllTextAsync(scratch.Sub("settings/machine.json"), """{"version":1,"defaults":{"harness":"full"}}""", ct);
        var clock = TimeProvider.System;
        var services = new Services(HalService.Member, ConfigurationService.Member, AdmissionService.Member,
            PluginService.Member, WindowAsks.Member);
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, services.Charter, TimeSpan.FromSeconds(1), lease);
        var handles = services.Attach(kernel);
        var system = new WindowsPlatform();
        var hal = await HalService.OpenAsync(handles["hal"], system.Files, system.Processes, system.Load, 4, lease, clock, ct, person: () => system.ProgramEnvironment);
        var serving = hal.RunAsync();
        var names = system.Processes.VariableNames;
        var config = (await ConfigurationService.OpenAsync(handles["config"], services, home, lease, clock,
            system.Paths.FolderComparer, StringComparer.FromComparison(names), system.Paths.Portable, ct)).RunAsync();
        var admission = (await AdmissionService.OpenAsync(handles["admission"], home, lease, clock, ct)).RunAsync();
        var plugins = (await PluginService.OpenAsync(handles["plugins"], home, [new PackageDriver()], lease, clock, ct)).RunAsync();
        async Task<Message> Ask(Handle by, string kind, string subject, string body = "", Attrs? attrs = null, string expects = RuntimeProtocol.Done)
        {
            var answer = await by.CallAsync(new(kind, subject) { Request = true, Deadline = clock.GetUtcNow() + lease, Body = body, Attrs = attrs ?? Attrs.None }, cancel: ct);
            Assert.True(answer.Reply?.Message.Kind == expects, answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word);
            return answer.Reply!.Message;
        }
        try
        {
            var window = handles["window"];
            var look = await Ask(window, PluginService.Look, "window", JsonSerializer.Serialize(new { folder }));
            var found = JsonSerializer.Deserialize<Found[]>(look.Text!, JsonSerializerOptions.Web)!;
            Assert.Equal(["reading-list", "gone"], found.Select(f => f.Package.Id));
            Assert.Equal("plugins/reading-list", found[0].Package.Path);
            Assert.Equal("[how much time there is]", Assert.Single(found[0].Package.Skills).Hint);
            Assert.Contains("not there", found[1].Package.Problem);

            await Ask(window, PluginService.Install, "window", JsonSerializer.Serialize(new { folder, id = "reading-list" }));
            var registered = JsonElement.Parse(await File.ReadAllTextAsync(scratch.Sub("settings/plugins/reading-list.json"), ct));
            var asks = Assert.Single(registered.GetProperty("defaults").GetProperty("doors").EnumerateObject());
            Assert.Equal(("plugin.reading-list.list.remove", "ask"), (asks.Name, asks.Value.GetString()));

            var given = Given.FromBody((await window.CallAsync(new(ConfigurationService.Prepare, "s")
            {
                Request = true, Deadline = clock.GetUtcNow() + lease,
                Attrs = Attrs.None.With("session", "s").With("role", "writer").With("attempt", 1),
            }, cancel: ct)).Reply!.Message.Body);
            await using (var agent = kernel.Attach(given.Consumer!.Value))
            {
                Task<Message> Use(string door, string body, string expects = RuntimeProtocol.Done) =>
                    Ask(agent, RuntimeProtocol.Act($"plugin.reading-list.{door}"), "s", body, Attrs.None.With("folder", home), expects);
                Assert.Contains("holds 1", (await Use("list.add", """{"title":"山海经","why":"for the trip"}""")).Text);
                Assert.Contains("山海经 (for the trip)", (await Use("list.show", "{}")).Text);
                Assert.Contains("Give a title", (await Use("list.add", """{"title":" "}""", RuntimeProtocol.ActFailed)).Text);
                var skill = (await Use("skill.weekly-pick", """{"arguments":"one evening"}""")).Text!;
                Assert.Contains("fits this much time: one evening", skill);
                Assert.Contains($"{folder}/plugins/reading-list/skills/weekly-pick", skill);
                var kept = scratch.Sub("plugins/reading-list/list.json");
                Assert.True(File.Exists(kept));

                await Ask(window, PluginService.Remove, "reading-list", "{}");
                Assert.False(File.Exists(kept));
                Assert.True(File.Exists(Path.Combine(shelf, "plugins", "reading-list", "server.mjs")));   // the person's own folder stays
                await Use("list.show", "{}", RuntimeProtocol.Refused);
            }
        }
        finally
        {
            foreach (var name in new[] { "plugins", "admission", "config", "hal" }) await handles[name].DisposeAsync();
            await Task.WhenAll(plugins, config, admission, serving).WaitAsync(ct);
        }
    }

    static void Copy(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }
}
