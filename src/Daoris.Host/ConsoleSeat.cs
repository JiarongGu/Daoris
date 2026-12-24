using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>D8. The exact launch selects the root entry for this home. No line supplies an actor.</summary>
public sealed class ConsoleSeat
{
    public static async Task<int> RunAsync(string[] args, Func<HostRuntime> create)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        using var stop = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; stop.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try { return await ServeAsync(args, create, Console.In, Console.Out, Console.Error, stop.Token); }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal static async Task<int> ServeAsync(string[] args, Func<HostRuntime> create, TextReader input,
        TextWriter output, TextWriter error, CancellationToken quit)
    {
        var seat = new ConsoleSeat(output);
        if (args is not ["serve", "--seat", "console"])
        {
            if (args is ["import", var from, var to]) return await ImportAsync(from, to, create, seat.current.Language, output, error, quit);
            if (args is ["extension", .. var edit] && await ExtendAsync(edit, create, seat.current.Language, output, error, quit) is { } exit) return exit;
            await error.WriteLineAsync(seat.current.Language["console.usage"]);
            return 2;
        }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(quit);
        try
        {
            var host = create();
            var running = seat.feed.RunAsync(host, Daoris.Configuration.PressSeat.Console, stop.Token);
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
            await error.WriteLineAsync(seat.current.Language.Describe(failure));
            return 1;
        }
    }

    /// <summary>Bring an earlier home into a new folder. Anything it could not do in full is among the lines it ends with.</summary>
    static async Task<int> ImportAsync(string from, string to, Func<HostRuntime> create, Catalogue language, TextWriter output, TextWriter error, CancellationToken quit)
    {
        try
        {
            foreach (var line in await create().ImportAsync(Path.GetFullPath(from), Path.GetFullPath(to), language, line => output.WriteLine(language.Say(line)), quit))
                await output.WriteLineAsync(language.Say(line));
            return 0;
        }
        catch (Exception e)
        {
            await error.WriteLineAsync($"{language["import.failed"]} {language.Describe(e)}");
            return 1;
        }
    }

    /// <summary>Edit the home's native plugins with nothing started and none of them loaded, so one that stops a start can still go.</summary>
    static async Task<int?> ExtendAsync(string[] edit, Func<HostRuntime> create, Catalogue language, TextWriter output, TextWriter error, CancellationToken quit)
    {
        try
        {
            var extensions = create().Extensions;
            if (edit is ["list"])
            {
                var entries = await extensions.ListAsync(quit);
                foreach (var entry in entries) await output.WriteLineAsync($"{entry.Name}  {entry.Version}  {string.Join(' ', entry.Extends)}");
                if (entries.Count == 0) await output.WriteLineAsync(language["extensions.none"]);
                return 0;
            }
            var done = edit switch
            {
                ["install", var folder] => await extensions.InstallAsync(Path.GetFullPath(folder), quit),
                ["remove", var name] => await extensions.RemoveAsync(name, quit),
                ["enable" or "disable", var name] => await extensions.SwitchAsync(name, edit[0] == "enable", quit),
                _ => null,
            };
            if (done is null) return null;
            await extensions.TidyAsync(quit);
            await output.WriteLineAsync(language.Say(new($"extensions.done.{edit[0]}", new Dictionary<string, string> { ["name"] = done.Name })));
            return 0;
        }
        catch (Exception e) when (Extensions.Refuses(e))
        {
            await error.WriteLineAsync($"{language["extensions.refused"]} {e.Message}");
            return 1;
        }
    }

    readonly TextWriter output;
    readonly WindowFeed feed;
    readonly Channel<object> events = Channel.CreateUnbounded<object>();
    ConsoleLayout current = new(new());
    OpenRequest place = new("workspace");
    bool? watchJson;
    long stream, seq, revision;
    sealed record Reply(bool Json, string Name, object Data, string? Key, ConsoleLayout Layout);

    ConsoleSeat(TextWriter output)
    {
        this.output = output;
        feed = new(status => events.Writer.TryWrite(status), change => events.Writer.TryWrite(change));
    }

    async Task Notice(object next)
    {
        if (watchJson is not bool json) return;
        if (next is WindowStatus status && status.Revision > revision)
        {
            revision = status.Revision;
            await Write(json, "status", status, notice: true);
            if (status.Ready && status.Stream > stream)
            {
                OpenReply reply;
                try { reply = Open(place); }
                catch (ArgumentException) { reply = new(status, null, new(new("console.invalid"))); }
                await Write(json, "open", reply, notice: true);
            }
        }
        else if (next is WindowChange update && update.Stream == stream && update.Change.Seq > seq)
        {
            seq = update.Change.Seq;
            await Write(json, "change", update, notice: true);
        }
    }

    OpenReply Open(OpenRequest request)
    {
        var reply = feed.Open(request);
        revision = reply.Status.Revision;
        place = request;
        if (reply.Snapshot is { } snapshot)
        {
            place = request with { Place = snapshot.Place };
            stream = reply.Status.Stream;
            seq = snapshot.Seq;
        }
        return reply;
    }

    async Task<Reply> Execute(ConsoleCommand command, bool json, ConsoleLayout layout, CancellationToken stop, CancellationToken detach)
    {
        var name = command.Command;
        string? key = null;
        object data;
        try
        {
            var timeout = TimeSpan.FromSeconds(30);
            switch (name)
            {
                case "help":
                    data = new Words("console.help");
                    break;
                case "language" when command.Language is "en" or "zh-Hans":
                    layout = current = new(new(command.Language));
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
                    data = Open(command is { Place: null, Tail: null, Pages: null, Anchor: null, Machine: null } ? place :
                        new(command.Place ?? place.Place, command.Tail, command.Pages, command.Anchor, command.Machine));
                    if (name == "watch") watchJson = json;
                    break;
                case "context" when !string.IsNullOrWhiteSpace(command.Session):
                    data = await feed.ContextAsync(new(command.Session)).WaitAsync(timeout, stop);
                    break;
                case "press" when !string.IsNullOrWhiteSpace(command.Row) && !string.IsNullOrWhiteSpace(command.Verb):
                    key = command.OperationId ?? Guid.NewGuid().ToString("N");
                    var press = new PressRequest(command.Row, command.Version, command.Verb, command.Payload, key);
                    // A console has no dialog to open, so it always names the folder.
                    if (press is { Row: "home", Verb: "folder" } && press.Value("path") is null)
                        return new(json, name, PressReply.Denied("console.path"), key, layout);
                    var call = feed.PressAsync(press, () => Task.FromResult<string?>(null));
                    // These calls can outlive the seat. Detach only the wait,
                    // leaving a committed operation available to the next seat.
                    data = press.Verb is "stop" or "interrupt" or "resume" or "move"
                        ? await call.WaitAsync(detach)
                        : await call.WaitAsync(press.Verb == "folder" ? Timeout.InfiniteTimeSpan : timeout, stop);
                    break;
                default:
                    name = "error";
                    data = PressReply.Denied("console.invalid");
                    break;
            }
        }
        catch (OperationCanceledException) when (detach.IsCancellationRequested)
        {
            data = PressReply.Denied("views.quitting");
        }
        catch (TimeoutException)
        {
            data = PressReply.Denied("views.pressTimeout", retryable: true);
        }
        catch (ArgumentException)
        {
            name = "error";
            data = PressReply.Denied("console.invalid");
        }
        return new(json, name, data, key, layout);
    }

    // The reader, the watch and each call wake one writer. Queue even a
    // faulted task so the writer observes its exception and drains Host.
    async Task Queue(Task task)
    {
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        events.Writer.TryWrite(task);
    }

    async Task ReadAsync(TextReader input, CancellationToken stop)
    {
        // Console.In may implement ReadLineAsync with a blocking terminal read.
        void Read() => _ = Queue(Task.Run(async () => await input.ReadLineAsync(stop), stop));
        var deferred = new Queue<(ConsoleCommand Command, bool Json, ConsoleLayout Layout)>();
        using var detach = CancellationTokenSource.CreateLinkedTokenSource(stop);
        int pending = 0;
        void Submit(ConsoleCommand command, bool json, ConsoleLayout layout)
        {
            pending++;
            _ = Queue(Execute(command, json, layout, stop, detach.Token));
        }
        var eof = false;
        bool? bye = null;
        var starting = true;
        Read();
        while (!eof || pending != 0 || deferred.Count != 0)
        {
            stop.ThrowIfCancellationRequested();
            if (!starting && deferred.TryDequeue(out var saved))
            {
                Submit(saved.Command, saved.Json, saved.Layout);
                continue;
            }
            var next = await events.Reader.ReadAsync(stop);
            if (next is Task<Reply> done)
            {
                pending--;
                var reply = await done;
                await Write(reply.Json, reply.Name, reply.Data, reply.Key, layout: reply.Layout);
                continue;
            }
            if (next is not Task<string?> read)
            {
                if (next is WindowStatus { Ready: true } or WindowStatus { Asks.Count: > 0 }) starting = false;
                await Notice(next);
                continue;
            }
            if (await read is not { } line) { eof = true; detach.Cancel(); continue; }
            var (command, json) = ConsoleCommand.Parse(line);
            if (command.Command == "quit") { bye = json; eof = true; detach.Cancel(); continue; }
            // Defer the script, never the reader. Status remains usable
            // even before the first take or snapshot.
            if (starting && command.Command is "open" or "watch" or "unwatch" or "evidence" or "context" or "press")
                deferred.Enqueue((command, json, current));
            else Submit(command, json, current);
            Read();
        }
        if (bye is bool format) await Write(format, "quit", new Words("console.bye"));
    }

    async Task Write(bool json, string name, object data, string? operationId = null, bool notice = false, ConsoleLayout? layout = null)
    {
        var line = json ? JsonSerializer.Serialize(new { reply = notice ? null : name, @event = notice ? name : null, operationId, data }, Messages.Json)
            : (layout ?? current).Print(name, data, operationId);
        await output.WriteLineAsync(line);
        await output.FlushAsync();
    }
}
