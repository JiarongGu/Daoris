using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Plugins;

public sealed partial class PluginService
{
    async Task<string> RunProgramAsync(Plugin plugin, string repository, Read read, JsonElement input, CancellationToken ct)
    {
        var call = read.Message;
        var env = await programs.EnvironmentAsync(ct);
        var environment = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
        if (path is not null) environment["PATH"] = path;
        var span = TimeSpan.FromMinutes(5);
        var demand = new Demand(Demand.ProgramKind, $"plugin.{plugin.Id}.{plugin.Tool}", repository, call.Message.Subject, Span: span);
        return await programs.RunAsync(demand, "plugin", async run =>
        {
            var until = run.Until;
            var launched = await writes.RetryAsync(() => run.StartAsync([.. plugin.Command], plugin.Folder, environment),
                until, repeat: r => r.Fault is Fault.Busy or Fault.AtCap or Fault.TimedOut);
            if (launched.OrThrow() is not { Streams: { } streams } program) throw new IOException("No plugin process.");
            using (streams)
            {
                var request = call.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var frame = JsonSerializer.SerializeToUtf8Bytes(new { request, key = call.Message.Key, tool = plugin.Tool, arguments = input });
                var output = OutputAsync(streams.Output, until);
                var error = streams.Error.CopyToAsync(Stream.Null, until);
                await streams.Input.WriteAsync(frame, until);
                await streams.Input.WriteAsync("\n"u8.ToArray(), until);
                streams.Input.Close();
                if (await run.ExitAsync(program, Task.WhenAll(output, error)) != 0)
                    throw new IOException($"Plugin {plugin.Id} did not exit successfully.");
                var text = Answer(await output, request);
                run.Passed();
                return text;
            }
        }, ct, forReceipt: read.Receipt);
    }

    // Drain past the bound as well so a full output pipe cannot hide the exit.
    static async Task<byte[]> OutputAsync(Stream stream, CancellationToken ct)
    {
        const int maximum = 1 << 20;
        var buffer = new byte[8192];
        using var output = new MemoryStream();
        while (await stream.ReadAsync(buffer, ct) is > 0 and var count)
            if (output.Length <= maximum) output.Write(buffer, 0, count);
        return output.Length > maximum ? throw new IOException("Plugin answer exceeded 1 MiB.") : output.ToArray();
    }

    static string Answer(byte[] bytes, string request)
    {
        var answer = JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("request", out var id) || !id.ValueEquals(request))
            throw new JsonException("Plugin answered a different request.");
        if (answer.TryGetProperty("error", out var error)) throw new IOException(error.GetString());
        return answer.TryGetProperty("result", out var result) && result.GetString() is { } text
            ? text : throw new JsonException("Expected a text result.");
    }
}
