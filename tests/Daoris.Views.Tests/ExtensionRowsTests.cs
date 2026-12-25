using System.Text.Json;
using Daoris.Configuration;
using Daoris.Extension;
using Daoris.Kernel;
using Daoris.Plugins;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class ExtensionRowsTests : IDisposable
{
    readonly ViewService views = new((_, _, _) => []);
    long pos;

    public void Dispose() => views.Dispose();

    void Send(Message message)
    {
        Assert.Contains(message.Kind, views.Watch.Kinds);
        views.Watch.Row(new(new(++pos, null, default, message), pos, 0, 0, null, false, default, false));
    }

    static string Settings(string revision, params object[] plugins) => JsonSerializer.Serialize(new { revision, plugins }, Messages.Json);

    static object Tidy(string read) => new
    {
        id = "tidy", title = "Tidy", enabled = true, package = new
        {
            format = "paper", folder = "/work/tidy", path = "", read, version = "1.4",
            offers = new[] { new { door = "plugin.tidy.search", name = "search", title = "Search", summary = "Finds a note.", connector = "tidy", asks = false, hidden = false } },
            connectors = new[] { new { name = "tidy", runs = "node serve.js", read = "a" } },
        },
    };

    static Message State(string state, string? why = null, string? connector = null, string tag = "first")
    {
        var attrs = Attrs.None.With("state", state).With("tag", tag);
        return new(PluginService.State, "tidy") { Attrs = connector is null ? attrs : attrs.With("connector", connector).With("consumer", 7), Text = why };
    }

    PluginView Plugin() => Assert.Single(views.Open(new("settings")).Rows.Single(r => r.Id == "plugins").Plugins!);

    [Fact]
    public void A_plugin_says_what_its_files_and_programs_became_until_it_is_registered_again()
    {
        Send(new(ConfigurationService.Loaded, "settings") { Body = Settings("1", Tidy("first")) });
        Send(State("running", connector: "tidy", tag: "retiring"));
        Send(State("running", connector: "tidy"));
        Send(State("stopped", connector: "tidy", tag: "retiring"));
        Send(State("changed"));
        views.Watch.CaughtUp(pos);
        var plugin = Plugin();
        Assert.Equal((PluginFiles.Changed, "/work/tidy", "plugin.tidy.search"), (plugin.Files, plugin.Folder, Assert.Single(plugin.Offers).Door));
        Assert.Equal(1, Assert.Single(plugin.Connectors).Running);

        Send(State("failed", "It stopped.", "tidy"));
        var changed = Assert.Single(Assert.Single(views.Paint()!.Upsert, r => r.Id == "plugins").Plugins!);
        Assert.Equal((0, "It stopped."), (Assert.Single(changed.Connectors).Running, changed.Connectors[0].Problem));

        Send(new(ConfigurationService.Changed, "settings") { Body = Settings("2", Tidy("second")) });
        Assert.Equal((PluginFiles.Ready, null), (Plugin().Files, Plugin().Connectors[0].Problem));
        Send(new(ConfigurationService.Changed, "settings") { Body = Settings("3") });
        Assert.Empty(views.Open(new("settings")).Rows.Single(r => r.Id == "plugins").Plugins!);
        Assert.DoesNotContain(views.Open(new("home")).Rows, r => r.Id is "plugins" or "extensions");
    }

    [Fact]
    public void A_service_speaks_beside_its_extension_and_a_new_start_forgets_what_the_last_one_said()
    {
        var journal = new ExtensionEntry("Journal", "1.0", "content", ExtensionState.Running, [new("services", "journal"), new("displays", "journal")]);
        var listed = new Message(ExtensionProtocol.Listed, "extensions") { Body = JsonSerializer.Serialize(new ExtensionList([journal]), Messages.Json) };
        var loaded = new Message(ConfigurationService.Loaded, "settings") { Body = Settings("1") };
        Send(loaded);
        Send(listed);
        Send(new(ExtensionProtocol.Status, "journal") { Text = "24 entries kept." });
        views.Watch.CaughtUp(pos);
        IReadOnlyList<ExtensionLayer> Layers() => Assert.Single(views.Open(new("settings")).Rows.Single(r => r.Id == "extensions").Extensions!).Layers;
        Assert.Equal(["24 entries kept.", null], Layers().Select(l => l.Says));
        Send(loaded);
        Send(listed);
        Assert.All(Layers(), layer => Assert.Null(layer.Says));
    }
}
