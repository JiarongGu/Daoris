using System.Text.Json;
using Daoris.Kernel;
using Daoris.Plugins;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed class PluginPressTests
{
    static PressRequest Press(string verb, object payload) => new("plugins", 0, verb, JsonSerializer.SerializeToElement(payload), "key");
    static Answer Done(string text) => new(5, new(6, null, default, new(RuntimeProtocol.Done, "window") { Text = text }), "", null, null);

    [Fact]
    public void A_look_carries_the_folder_and_answers_with_what_installing_would_start()
    {
        var look = Press("look", new { folder = "/work/tidy" });
        var (request, error) = Presses.Request(look, default);
        Assert.Null(error);
        Assert.Equal((PluginService.Look, "/work/tidy"), (request!.Kind, JsonElement.Parse(request.Body).GetProperty("folder").GetString()));
        var package = new Package("tidy", "Tidy", "") { Skills = [new("sweep", "Sweeps.")], Connectors = [new("tidy", "node serve.js")] };
        var found = Assert.Single(Presses.Reply(look, Done(JsonSerializer.Serialize(
            new[] { new Daoris.Plugins.Found("paper", package, "/work/old") }, JsonSerializerOptions.Web))).Packages!);
        Assert.Equal(("tidy", "sweep", "node serve.js", "/work/old"),
            (found.Id, Assert.Single(found.Skills), Assert.Single(found.Connectors).Runs, found.Installed));
    }

    [Theory]
    [InlineData("refresh", PluginService.Refresh)]
    [InlineData("remove", PluginService.Remove)]
    public void A_change_names_its_plugin_as_the_subject_and_is_refused_without_one(string verb, string kind)
    {
        var press = Press(verb, new { id = "tidy" });
        var request = Presses.Request(press, default).Request!;
        Assert.Equal((kind, "tidy"), (request.Kind, request.Subject));
        Assert.Equal($"plugins.done.{verb}", Presses.Reply(press, Done("tidy")).Outcome?.Key);
        Assert.Equal("views.invalid", Presses.Request(Press(verb, new { }), default).Error?.Refusal?.Words.Key);
        Assert.Equal("views.invalid", Presses.Request(Press("install", new { folder = "/work/tidy" }), default).Error?.Refusal?.Words.Key);
    }
}
