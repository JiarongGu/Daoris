using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class PluginPreviewTests
{
    [Fact]
    public async Task Preview_relates_an_installed_tool_to_the_rule_that_blocks_it()
    {
        await using var first = await Rig.Open("""{"version":1,"defaults":{"doors":{"plugin.orchard.pick":false}}}""");
        var file = FilePath.Parse(Rig.Home) / Scope.Plugin("orchard").File(grants: false);
        await first.Files.CreateFolderAsync(file.Parent!.Value);
        await first.Files.WriteWholeAsync(file, """
            {"version":1,"plugin":{"title":"Orchard","enabled":true,"package":{"folder":"/work"}},
             "doors":{"plugin.orchard.pick":{"kind":"act.plugin.orchard.pick@1","is":"plugin","description":"摘果子","input":{"type":"object","required":["fruit"]}}}}
            """u8.ToArray());
        await using var rig = await first.Restart();
        var reply = await rig.Window.CallAsync(new(ConfigurationService.Explain, "preview")
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1), Attrs = Attrs.None.With("role", "reader"),
        }, cancel: Patience.Token);
        var preview = RolePreview.From(Given.FromBody(reply.Reply!.Message.Body));
        var tool = Assert.Single(Assert.Single(preview.Plugins).Tools);
        Assert.Equal("摘果子", tool.Description);
        Assert.Contains("fruit", tool.Schema);
        var rule = Assert.Single(preview.Rules, r => r.Kind == "act.plugin.orchard.pick@1");
        Assert.Equal("status.refused", rule.Permission.Key);
        Assert.Equal(rule.Permission, tool.Permission);
    }
}
