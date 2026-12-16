using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class PluginPreviewTests
{
    [Fact]
    public async Task Preview_relates_an_installed_tool_to_the_rule_that_blocks_it()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"plugins":{"orchard":{"folder":"/work","command":["pick"],
             "tools":{"pick":{"description":"摘果子","input":{"required":["fruit"]}}},"rules":{"act.plugin.*":false}}}}
            """);
        var reply = await rig.Window.CallAsync(new(ConfigurationService.Explain, "preview")
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1), Attrs = Attrs.None.With("role", "reader"),
        }, cancel: Patience.Token);
        var preview = RolePreview.From(Given.FromBody(reply.Reply!.Message.Body));
        var tool = Assert.Single(Assert.Single(preview.Plugins).Tools);
        Assert.Equal("摘果子", tool.Description);
        Assert.Contains("fruit", tool.Schema);
        var rule = Assert.Single(preview.Rules, r => r.Kind == "act.plugin.*");
        Assert.Equal("status.refused", rule.Permission.Key);
        Assert.Equal(rule.Permission, tool.Permission);
    }
}
