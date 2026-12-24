using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Daoris.Driver;

// Both sides of MCP in a program that is no part of Daoris (README.md). It starts and ends the other program itself: the package only speaks.
Console.OutputEncoding = Encoding.UTF8;
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stop.Cancel();
};
try
{
    switch (args)
    {
        case ["serve"]:
            await Toolbox.Server.ServeAsync(Console.OpenStandardOutput(), Console.OpenStandardInput(), Toolbox.CallAsync, stop.Token);
            return 0;
        case ["use", .. var command, "--call", var tool, var arguments] when command.Length > 0:
            return await UseAsync(command, client => CallAsync(client, tool, JsonElement.Parse(arguments)));
        case ["use", .. var command] when command.Length > 0:
            return await UseAsync(command, client =>
            {
                foreach (var tool in client.Tools) Console.WriteLine($"{tool.Name}{(tool.Destructive ? " (asks first)" : "")}: {tool.Description}");
                return Task.FromResult(0);
            });
        default:
            Console.Error.WriteLine("toolbox serve\ntoolbox use <program> [arguments ...] [--call <tool> <json>]");
            return 2;
    }
}
catch (OperationCanceledException) { return 130; }
catch (Exception e) when (e is IOException or JsonException or McpRefused or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

async Task<int> CallAsync(McpClient client, string tool, JsonElement arguments)
{
    var result = await client.CallAsync(tool, arguments, stop.Token);
    Console.WriteLine(result.Text);
    foreach (var file in result.Files) Console.WriteLine($"[{file.Type}, {file.Content.Length} bytes]");
    return result.Failed ? 1 : 0;
}

async Task<int> UseAsync(string[] command, Func<McpClient, Task<int>> use)
{
    using var program = Process.Start(new ProcessStartInfo(command[0], command[1..]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })!;
    try
    {
        await using var client = new McpClient(program.StandardInput.BaseStream, program.StandardOutput.BaseStream, "toolbox", "1.0.0") { Folder = Environment.CurrentDirectory.Replace('\\', '/') };
        await client.OpenAsync(stop.Token);
        return await use(client);
    }
    finally
    {
        // A server ends when its input does.
        program.StandardInput.Close();
        if (!program.WaitForExit(TimeSpan.FromSeconds(5))) program.Kill(entireProcessTree: true);
    }
}

static class Toolbox
{
    public static readonly McpServer Server = new("toolbox", "1.0.0",
    [
        new("budget", "Add up what things cost and draw each one's share.", JsonElement.Parse(
            """{"type":"object","required":["items"],"properties":{"items":{"type":"object","description":"What each thing costs, by its name","additionalProperties":{"type":"number"}}}}""")),
        new("remind", "Say something again after some seconds.", JsonElement.Parse(
            """{"type":"object","required":["words","seconds"],"properties":{"words":{"type":"string"},"seconds":{"type":"number"}}}""")),
    ]);

    // What this throws reaches the model as the tool's failure. A reminder that is given up ends here, and holds nothing else back while it waits.
    public static async Task<McpResult> CallAsync(string tool, JsonElement given, CancellationToken ct)
    {
        if (tool == "budget") return Budget(given.Field("items") is { ValueKind: JsonValueKind.Object } items ? items : throw new ArgumentException("Give the items."));
        await Task.Delay(TimeSpan.FromSeconds(given.GetProperty("seconds").GetDouble()), ct);
        return new(given.Text("words"));
    }

    static McpResult Budget(JsonElement items)
    {
        var costs = items.EnumerateObject().Select(item => (item.Name, Cost: item.Value.GetDecimal())).ToArray();
        if (costs.Length == 0 || costs.Any(c => c.Cost < 0)) throw new ArgumentException("Give at least one item, and no cost below zero.");
        var most = Math.Max(costs.Max(c => c.Cost), 1);
        var bars = costs.Select((c, at) => string.Create(CultureInfo.InvariantCulture, $"""<rect y="{at * 24}" width="{c.Cost / most * 300:0}" height="20"/>"""));
        var picture = $"""<svg xmlns="http://www.w3.org/2000/svg" width="300" height="{costs.Length * 24}">{string.Concat(bars)}</svg>""";
        return new(string.Create(CultureInfo.InvariantCulture, $"{string.Join('\n', costs.Select(c => $"{c.Name}  {c.Cost}"))}\nTogether  {costs.Sum(c => c.Cost)}"))
            { Files = [new("image/svg+xml", Encoding.UTF8.GetBytes(picture))] };
    }
}
