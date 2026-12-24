using System.Collections.Immutable;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Daoris.Driver;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Plugins.Connections.Tests;

public sealed class McpConnectionTests
{
    [Fact]
    public void A_format_brings_its_own_contracts_and_no_kernel_service_or_model_driver()
    {
        Assert.Equal(["Daoris.Driver.Protocol", "Daoris.Extension", "Daoris.Hal.Calls", "Daoris.Plugins.Connections", "Daoris.Plugins.Connections.Tests",
            "Daoris.Plugins.Protocol"],
            Directory.GetFiles(AppContext.BaseDirectory, "Daoris.*.dll").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal));
        Assert.Equal(["Daoris.Hal.Calls"], typeof(IPluginDriver).Assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Daoris.", StringComparison.Ordinal)));
        // A host counts the extensions in an installed folder, and this lies beside the format in it.
        Assert.DoesNotContain(typeof(McpConnection).Assembly.GetExportedTypes(), t => t.IsAssignableTo(typeof(IExtension)));
    }

    /// <summary>The talk itself is tried with the client (tests/Packages/Daoris.Driver.Protocol.Tests).</summary>
    [Fact]
    public async Task A_program_s_tools_and_what_they_return_come_in_the_terms_of_a_plugin()
    {
        var ct = Patience.Token;
        Pipe asked = new(), answered = new();
        ImmutableArray<McpFile> files = [new("image/jpeg", "pixels"u8.ToArray()), new("image/svg+xml", []), new("text/plain; charset=utf-8", []), new("odd/a.b", []), new(null, [])];
        var serving = new McpServer("garden", "1", [new("draw", "Draws", JsonElement.Parse("""{"type":"object","x":1}""")) { Title = "Draw", Destructive = true }])
            .ServeAsync(answered.Writer.AsStream(), asked.Reader.AsStream(), (_, given, _) => Task.FromResult(new McpResult(given.GetRawText(), Failed: true) { Files = files }), ct);
        await using (var open = await new McpConnection(new ProgramStreams(asked.Writer.AsStream(), answered.Reader.AsStream(), Stream.Null, () => { }), "/work").OpenAsync(ct))
        {
            var tool = Assert.Single(open.Tools);
            Assert.Equal(("draw", "Draw", "Draws", """{"type":"object","x":1}""", true), (tool.Name, tool.Title, tool.Description, tool.Input.GetRawText(), tool.Destructive));
            var drawn = await open.CallAsync("draw", JsonElement.Parse("""{"bed":2}"""), ct);
            Assert.Equal(("""{"bed":2}""", true), (drawn.Text, drawn.Failed));
            Assert.Equal(["jpg", "svg", "txt", "bin", "bin"], drawn.Files.Select(f => f.Extension));
            Assert.Equal("pixels", Encoding.UTF8.GetString(drawn.Files[0].Content));
        }
        await asked.Writer.CompleteAsync();
        await serving;
    }
}
