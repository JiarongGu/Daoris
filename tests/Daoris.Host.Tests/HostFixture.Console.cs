using System.Text.Json;
using System.Threading.Channels;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

// The same host from its console seat.
public abstract partial class HostFixture
{
    private protected static readonly string[] serve = ["serve", "--seat", "console"];
    private protected sealed record Line(string? Reply, string? Event, string? OperationId, JsonElement Data);

    // A human response can span several lines. Preserve whole writes even
    // when the next command receives its JSON reply first.
    private protected sealed class Transcript : StringWriter
    {
        public readonly Channel<Line> Lines = Channel.CreateUnbounded<Line>();
        public override Task WriteLineAsync(string? line) => line?.StartsWith('{') == true
            ? Lines.Writer.WriteAsync(JsonSerializer.Deserialize<Line>(line, Messages.Json)!).AsTask() : base.WriteLineAsync(line);
    }

    private protected static ConsoleCommand PressCommand(string row, string verb, object? payload = null, long version = 0, string? key = null) =>
        new("press", Row: row, Verb: verb, Version: version, OperationId: key ?? Guid.NewGuid().ToString(),
            Payload: JsonSerializer.SerializeToElement(payload, Messages.Json));

    // Preserve event order when a watch update overtakes the reply that caused it.
    private protected sealed class Client(CancellationToken token) : TextReader
    {
        readonly Channel<string?> input = Channel.CreateUnbounded<string?>();
        public readonly Transcript Output = new();
        public readonly Queue<Line> Events = [];
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => input.Reader.ReadAsync(ct);
        public void Send(ConsoleCommand command) => input.Writer.TryWrite(JsonSerializer.Serialize(command, Messages.Json));

        public Task<JsonElement> Ask(ConsoleCommand command)
        {
            Send(command);
            return Reply(command.Command, command.OperationId);
        }

        public async Task<JsonElement> Reply(string expected, string? key = null)
        {
            while (true)
            {
                var line = await Output.Lines.Reader.ReadAsync(token);
                if (line.Event is not null) { Events.Enqueue(line); continue; }
                Assert.Equal(expected, line.Reply);
                if (key is not null) Assert.Equal(key, line.OperationId);
                return line.Data;
            }
        }

        public Task<JsonElement> Press(string row, string verb, object? payload = null, long version = 0, string? key = null) =>
            Ask(PressCommand(row, verb, payload, version, key));

        public async Task<T> Event<T>(string name, Func<T, bool>? match = null)
        {
            while (true)
            {
                if (!Events.TryDequeue(out var line)) line = await Output.Lines.Reader.ReadAsync(token);
                Assert.Null(line.Reply);
                if (line.Event != name) continue;
                var data = line.Data.Deserialize<T>(Messages.Json)!;
                if (match is null || match(data)) return data;
            }
        }

        public async Task<Permission> Run(string id, string text)
        {
            await Press("terminal/" + id, "run", new { text }, key: "tool");
            return Assert.Single((await Event<WindowStatus>("status", s => s.Asks.Count > 0)).Asks);
        }

        public Task<JsonElement> Answer(Permission card, string answer) =>
            Press($"ask/{card.Seq}", "answer", new { answer }, card.Version);
    }

    private protected Client Connect()
    {
        quit.Dispose();
        quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var client = new Client(bound.Token);
        var error = new StringWriter();
        var served = running = ConsoleSeat.ServeAsync(serve, () => host, client, client.Output, error, quit.Token);
        // A seat that ended answers no more: a wait for its next line ends with what it said of that, not at the test's bound.
        _ = served.ContinueWith(_ => client.Output.Lines.Writer.TryComplete(new IOException($"The console seat ended. {error}")), TaskScheduler.Default);
        return client;
    }

    private protected async Task Disconnect(Client client)
    {
        await client.Ask(new("quit"));
        await running.WaitAsync(bound.Token);
        Assert.Empty(client.Output.ToString());
    }
}
