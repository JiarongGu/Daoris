using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Plugins;

public sealed partial class PluginService
{
    static T? Read<T>(CallResult<T> result) where T : class =>
        result.Fault is { } fault ? throw new HalFault(fault, $"{fault}: {result.Reason}") : result.Value;

    async Task<string> RunProgramAsync(Plugin plugin, string repository, Stored call, JsonElement input, CancellationToken ct)
    {
        var env = await OwedAsync(async () => Read(await hal.EnvironmentAsync(writes.Deadline, ct)) ??
            throw new IOException("No launch environment."), ct);
        var environment = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
        if (path is not null) environment["PATH"] = path;
        var span = TimeSpan.FromMinutes(5);
        var demand = new Demand(Demand.ProgramKind, $"plugin.{plugin.Id}.{plugin.Tool}", repository, call.Message.Subject, Span: span);
        using var ticket = await OwedAsync(() => AdmissionService.AskAsync(Handle, demand, writes.Deadline, ct), ct);
        var grant = await ticket.Granted.WaitAsync(ct);
        using var deadline = new CancellationTokenSource(grant.Bound ?? span, writes.Clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, ct);
        var until = stop.Token;
        var group = $"plugin-{Guid.NewGuid():N}";
        var exit = exits[group] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var began = writes.Clock.GetTimestamp();
        string text;
        GroupUsage? usage;
        try
        {
            await OwedAsync(async () => Read(await hal.OpenGroupAsync(group, writes.Deadline, cancel: until)), until);
            ticket.Track(group);
            until.ThrowIfCancellationRequested();
            var argv = plugin.Command;
            var launched = await writes.RetryAsync(() => hal.StartAsync(argv[0], argv[1..], plugin.Folder, environment,
                writes.Deadline, group, cancel: until), until, repeat: r => r.Fault is Fault.Busy or Fault.AtCap or Fault.TimedOut);
            if (Read(launched) is not { Streams: { } streams } program) throw new IOException("No plugin process.");
            using (streams)
            {
                var request = call.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var frame = JsonSerializer.SerializeToUtf8Bytes(new { request, key = call.Message.Key, tool = plugin.Tool, arguments = input });
                var output = OutputAsync(streams.Output, until);
                var error = streams.Error.CopyToAsync(Stream.Null, until);
                await streams.Input.WriteAsync(frame, until);
                await streams.Input.WriteAsync("\n"u8.ToArray(), until);
                streams.Input.Close();
                await Task.WhenAll(output, error, exit.Task).WaitAsync(until);
                var ended = await exit.Task;
                if (ended.Subject != program.Tree || ended.Attrs["end"] != Value.Of("Finished") || ended.Attrs["code"] != Value.Of(0))
                    throw new IOException($"Plugin {plugin.Id} did not exit successfully.");
                text = Answer(await output, request);
                until.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Plugin {plugin.Id} exceeded its grant.");
        }
        finally
        {
            stop.Cancel();
            exits.TryRemove(group, out _);
            usage = await OwedAsync(async () => Read(await hal.EndGroupAsync(group, writes.Deadline, closing.Token)), closing.Token);
            ticket.Finished(group);
        }
        var elapsed = writes.Clock.GetElapsedTime(began);
        if (usage is not null && elapsed > TimeSpan.Zero) ticket.Learn(demand.Key, new(usage.MemoryPeak, usage.Processor / elapsed));
        return text;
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
