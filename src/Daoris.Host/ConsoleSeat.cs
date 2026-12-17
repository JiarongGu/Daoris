using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Hal;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>D8. The exact launch selects the root entry for this home. No line supplies an actor.</summary>
sealed class ConsoleSeat
{
    static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        using var stop = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; stop.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try { return await ServeAsync(args, () => HostRuntime.Create(Home.Resolve()), Console.In, Console.Out, Console.Error, stop.Token); }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal static async Task<int> ServeAsync(string[] args, Func<HostRuntime> create, TextReader input,
        TextWriter output, TextWriter error, CancellationToken quit)
    {
        var seat = new ConsoleSeat(output);
        if (args is not ["serve", "--seat", "console"])
        {
            await error.WriteLineAsync(seat.words["console.usage"]);
            return 2;
        }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(quit);
        try
        {
            var running = seat.feed.RunAsync(create(), stop.Token);
            try
            {
                // A failed host (including a busy home) cannot wait for a terminal keystroke.
                var lines = seat.ReadAsync(input, stop.Token);
                await Task.WhenAny(running, lines);
                stop.Cancel();
                await lines;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally
            {
                stop.Cancel();
                await running.WaitAsync(TimeSpan.FromMinutes(1));
            }
            return 0;
        }
        catch (OperationCanceledException) when (quit.IsCancellationRequested) { return 0; }
        catch (Exception failure)
        {
            await error.WriteLineAsync(seat.words.Describe(failure));
            return 1;
        }
    }

    readonly TextWriter output;
    readonly WindowFeed feed;
    readonly Channel<object> events = Channel.CreateUnbounded<object>();
    Catalogue words = new();
    OpenRequest place = new("workspace");
    bool? watchJson;
    long stream, seq, revision;
    Task<bool>? available;

    ConsoleSeat(TextWriter output)
    {
        this.output = output;
        feed = new(status => events.Writer.TryWrite(status), change => events.Writer.TryWrite(change));
    }

    // One writer interleaves complete events with replies, even during a slow press.
    // Feed callbacks only enqueue. They never wait for the reader of stdout.
    async Task<T> Follow<T>(Task<T> pending, CancellationToken stop)
    {
        while (!pending.IsCompleted)
        {
            available ??= events.Reader.WaitToReadAsync(stop).AsTask();
            if (await Task.WhenAny(pending, available) == pending) break;
            stop.ThrowIfCancellationRequested();
            available = null;
            if (events.Reader.TryRead(out var next) && watchJson is bool json)
            {
                if (next is WindowStatus status && status.Revision > revision)
                {
                    revision = status.Revision;
                    await Write(json, "status", status, notice: true);
                    if (status.Ready && status.Stream > stream)
                        await Write(json, "open", Open(place), notice: true);
                }
                else if (next is WindowChange update && update.Stream == stream && update.Change.Seq > seq)
                {
                    seq = update.Change.Seq;
                    await Write(json, "change", update, notice: true);
                }
            }
        }
        return await pending;
    }

    OpenReply Open(OpenRequest request)
    {
        var reply = feed.Open(request);
        revision = reply.Status.Revision;
        if (reply.Snapshot is { } snapshot)
        {
            place = request with { Place = snapshot.Place };
            stream = reply.Status.Stream;
            seq = snapshot.Seq;
        }
        return reply;
    }

    async Task ReadAsync(TextReader input, CancellationToken stop)
    {
        var starting = true;
        while (!stop.IsCancellationRequested)
        {
            // Console.In can implement ReadLineAsync with a blocking terminal read.
            var read = Task.Run(async () => await input.ReadLineAsync(stop), stop);
            if (await Follow(read, stop) is not { } line) return;
            line = line.Trim();
            var json = line.StartsWith('{') || line.StartsWith('[');
            string? key = null;
            string name = "error";
            object data;
            try
            {
                var command = ConsoleCommand.Parse(line, json);
                name = command.Command;
                // Wait for the first usable picture before processing a script.
                // Status, quit and a live take can all precede the end of replay.
                if (starting && name is "open" or "watch" or "evidence" or "context" or "press")
                {
                    while (feed.Status is { Ready: false, Asks.Count: 0 }) await events.Reader.ReadAsync(stop);
                    starting = false;
                }
                switch (name)
                {
                    case "quit":
                        await Write(json, name, new Words("console.bye"));
                        return;
                    case "help":
                        data = new Words("console.help");
                        break;
                    case "language" when command.Language is "en" or "zh-Hans":
                        words = new(command.Language);
                        data = new Words("settings.language");
                        break;
                    case "status":
                        data = feed.Status;
                        break;
                    case "unwatch":
                        watchJson = null;
                        data = new Words("console.unwatch");
                        break;
                    case "open" or "watch" or "evidence":
                        data = Open(command is { Place: null, Tail: null, Pages: null, Anchor: null } ? place :
                            new(command.Place ?? place.Place, command.Tail, command.Pages, command.Anchor));
                        if (name == "watch") watchJson = json;
                        break;
                    case "context" when !string.IsNullOrWhiteSpace(command.Session):
                        data = await Follow(feed.ContextAsync(new(command.Session)).WaitAsync(TimeSpan.FromSeconds(30), stop), stop);
                        break;
                    case "press" when !string.IsNullOrWhiteSpace(command.Row) && !string.IsNullOrWhiteSpace(command.Verb):
                        key = command.OperationId ?? Guid.NewGuid().ToString("N");
                        var press = new PressRequest(command.Row, command.Version, command.Verb, command.Payload, key);
                        Task<string?> Pick() => Task.FromResult(press.Field("path") is { } path
                            ? FilePath.Parse(path.Replace('\\', '/')).Text : null);
                        data = await Follow(feed.PressAsync(press, Pick).WaitAsync(TimeSpan.FromSeconds(30), stop), stop);
                        break;
                    default:
                        throw new JsonException();
                }
            }
            catch (TimeoutException)
            {
                data = PressReply.Denied("views.pressTimeout", retryable: true);
            }
            catch (Exception e) when (e is JsonException or ArgumentException or FormatException or OverflowException)
            {
                name = "error";
                data = PressReply.Denied("console.invalid");
            }
            await Write(json, name, data, key);
        }
    }

    async Task Write(bool json, string name, object data, string? operationId = null, bool notice = false)
    {
        var line = json ? JsonSerializer.Serialize(new { reply = notice ? null : name, @event = notice ? name : null, operationId, data }, Messages.Json)
            : words.Print(name, data, operationId);
        await output.WriteLineAsync(line);
        await output.FlushAsync();
    }
}
