using System.Text.Json;
using Daoris.Runtime;
using Daoris.Views;
using Xunit;

namespace Daoris.Extension.Tests;

public sealed class InstallTests : HostProcess
{
    Task<JsonElement> Begin(Seat seat, string text) => seat.Press("home", "start", new { role = "builder", folder = Work, text });

    static async Task<string[]> Providers(Seat seat) =>
        [.. await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?.Select(p => p.Provider).ToArray())];

    [Fact]
    public async Task A_journal_attaches_at_the_bus_and_at_the_display_then_replays_and_leaves()
    {
        await Done("extension", "install", Example("Echo"));
        await Done("extension", "install", Example("Journal"));
        const string words = "First light";
        string? target = null;
        // The panel is drawn beside the window, so it can come a paint after the session's own row.
        Task<Panel> Latest(Seat seat) => seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == "panel/journal" && r.Panel?.Target == target)?.Panel);
        await Serve(async seat =>
        {
            target = "session/" + (await Begin(seat, words)).GetProperty("session").GetString();
            var result = await Latest(seat);
            Assert.Equal(target, result.Target);
            Assert.Contains(words, result.Blocks[0].Text!.Text);
            Assert.Equal("table", result.Blocks.Single(b => b.Kind == "tabs").Items![0].Kind);
        });
        await Serve(async seat => Assert.Equal(target, (await Latest(seat)).Target));
        await Done("extension", "remove", "Daoris.Example.Journal");
        await Serve(async seat =>
        {
            Assert.Equal("Daoris.Example.Echo", Assert.Single(await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "extensions")?.Extensions)).Name);
            Assert.DoesNotContain(await seat.Open("home"), row => row.Id == "panel/journal");
        });
    }

    static Task<PluginView[]> Plugins(Seat seat, int count) => seat.Until("settings", rows =>
        rows.SingleOrDefault(r => r.Id == "plugins")?.Plugins is { } plugins && plugins.Count == count ? plugins.ToArray() : null);

    [Fact]
    public async Task A_format_built_on_the_contracts_alone_reads_its_plugins_and_speaks_to_their_programs_here()
    {
        var sample = Path.Combine(Root, "examples", "extensions", "Daoris.Example.Paper", "sample");
        var folder = Path.Combine(Work, "trip").Replace('\\', '/');
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(sample, "money.mjs"), Path.Combine(folder, "money.mjs"));
        // This home's PATH has no Node, so the copy names it whole.
        var node = Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator).Select(at => Path.Combine(at, "node.exe")).First(File.Exists).Replace('\\', '/');
        File.WriteAllText(Path.Combine(folder, "paper.json"), File.ReadAllText(Path.Combine(sample, "paper.json")).Replace("\"node\"", $"\"{node}\""));

        await Done("extension", "install", Example("Paper"));
        await Serve(async seat =>
        {
            var found = Assert.Single((await seat.Press("plugins", "look", new { folder })).GetProperty("packages").EnumerateArray());
            Assert.Equal(("paper", "trip"), (found.GetProperty("format").GetString(), found.GetProperty("id").GetString()));
            await seat.Press("plugins", "install", new { folder, id = "trip" });
            var plugin = Assert.Single(await Plugins(seat, 1));
            Assert.Equal(["plugin.trip.money.total", "plugin.trip.skill.settle"], plugin.Offers.Select(o => o.Door));
            Assert.Null(Assert.Single(plugin.Connectors).Problem);
        });
        await Done("extension", "remove", "Daoris.Example.Paper");
        await Serve(async seat => Assert.Contains("no driver for paper",
            await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "plugins")?.Plugins?.SingleOrDefault(p => p.Files == PluginFiles.Failed)?.Problem)));
    }

    [Fact]
    public async Task A_plugin_folder_is_found_installed_kept_across_a_start_and_removed_from_the_window()
    {
        var folder = Path.Combine(Root, "examples", "plugins", "reading-list").Replace('\\', '/');
        await Serve(async seat =>
        {
            var found = (await seat.Press("plugins", "look", new { folder })).GetProperty("packages");
            Assert.Equal("reading-list", Assert.Single(found.EnumerateArray()).GetProperty("id").GetString());
            await seat.Press("plugins", "install", new { folder, id = "reading-list" });
            // This home's PATH has no Node, so its tools cannot be listed. The skill needs no program and stays.
            var plugin = Assert.Single(await Plugins(seat, 1));
            Assert.Equal("weekly-pick", Assert.Single(plugin.Offers).Title);
            Assert.NotNull(Assert.Single(plugin.Connectors).Problem);
        });
        await Serve(async seat =>
        {
            Assert.Equal(PluginFiles.Ready, Assert.Single(await Plugins(seat, 1)).Files);
            await seat.Press("plugins", "remove", new { id = "reading-list" });
            Assert.Empty(await Plugins(seat, 0));
        });
    }

    [Fact]
    public async Task An_installed_driver_carries_a_session_to_its_end_and_is_gone_once_removed()
    {
        await Serve(async seat => Assert.DoesNotContain("echo", await Providers(seat)));
        await Done("extension", "install", Example("Echo"));
        await Serve(async seat =>
        {
            Assert.Contains("echo", await Providers(seat));
            var id = (await Begin(seat, "say it back")).GetProperty("session").GetString();
            var row = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == $"session/{id}" && r.Evidence.Close is not null));
            Assert.Equal("say it back", row.Evidence.Close!.Result);
        });
        await Done("extension", "remove", "Daoris.Example.Echo");
        await Serve(async seat => Assert.DoesNotContain("echo", await Providers(seat)));
    }

    [Fact]
    public async Task A_driver_installs_from_the_folder_of_its_build_with_the_extension_it_stands_on_and_takes_its_own_turn_alone()
    {
        // It is built on the driver for ACP programs, which lies in the same folder and is an extension too.
        var folder = Output("src/Daoris.Driver.Grok");
        Assert.True(File.Exists(Path.Combine(folder, "Daoris.Driver.Acp.dll")));
        await Done("extension", "install", folder);
        await Serve(async seat =>
        {
            var entry = Assert.Single(await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "extensions")?.Extensions));
            Assert.Equal(("Daoris.Driver.Grok", ExtensionState.Running, "drivers/grok"),
                (entry.Name, entry.State, string.Join(' ', entry.Layers.Select(l => $"{l.Contract}/{l.Name}"))));
            Assert.Single(await Providers(seat), "grok");
        });
    }

    [Fact]
    public async Task An_installed_platform_is_the_one_every_service_stands_on()
    {
        async Task<int> Processors()
        {
            var count = 0;
            await Serve(async seat => count = (await seat.Until("home", rows => rows.Select(r => r.Machine).FirstOrDefault(m => m is not null), machine: true)).Processors);
            return count;
        }
        var whole = await Processors();
        await Done("extension", "install", Example("Headroom"));
        Assert.Equal(whole - whole / 4, await Processors());
        await Done("extension", "remove", "Daoris.Example.Headroom");
        Assert.Equal(whole, await Processors());
    }
}
