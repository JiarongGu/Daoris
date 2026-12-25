using System.Text;
using Daoris.Admission;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Plugins;

/// <summary>One connector beside one session, and what the session is judged by.</summary>
readonly record struct Beside(string Plugin, string Connector, long Consumer);

/// <summary>The call went to its connector and no answer came back, so it may have taken effect.</summary>
sealed class NoAnswer(string message) : Exception(message);

/// <summary>How to reach the program: its driver, its start once the environment is known, and the launch of the run that asked.</summary>
sealed record Opening(IPluginDriver Driver, string? Launch, Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<ConnectorStart>> Start);

/// <summary>One connector per session, started in the caller's run when it has one. It shares the admission and exits with that run.
/// Closing a connector releases only its own streams. Its consumer also ends it when the session leaves.</summary>
sealed class Connectors(RecordWrites writes, ProgramRunner programs, CancellationToken closing)
{
    public static readonly TimeSpan Greeting = TimeSpan.FromSeconds(30), Longest = TimeSpan.FromMinutes(10), Grace = TimeSpan.FromSeconds(2);

    public sealed class Live(Installed plugin, Attrs asked)
    {
        internal readonly TaskCompletionSource<(IConnection Connection, TimeSpan? Limit)> Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly CancellationTokenSource Stopping = new();
        internal Task<string?> Life = Task.FromResult<string?>(null);
        public Installed Plugin => plugin;
        /// <summary>The role and place its session's calls are judged at.</summary>
        public Attrs Asked => asked;
    }

    /// <summary>What to tell the record of a connector: its state, and why.</summary>
    public required Func<Beside, string, string, string?, Task> Tell { get; init; }
    public required Func<string, Installed, IReadOnlyList<Tool>, bool> Changed { get; init; }

    readonly HalClient hal = new(writes.Handle);
    readonly Lock gate = new();
    readonly Dictionary<Beside, Live> running = [];
    readonly HashSet<Task> lives = [];

    public KeyValuePair<Beside, Live>[] Running { get { lock (gate) return [.. running]; } }

    public void Stop(Func<Beside, bool> which)
    {
        foreach (var (key, live) in Running) if (which(key)) live.Stopping.Cancel();
    }

    public async Task<ToolResult> CallAsync(Beside key, Installed plugin, Attrs asked, Opening opening, string tool, System.Text.Json.JsonElement input, CancellationToken ct)
    {
        Live live;
        lock (gate)
        {
            if (!running.TryGetValue(key, out live!) || live.Stopping.IsCancellationRequested)
            {
                running[key] = live = new(plugin, asked);
                lives.RemoveWhere(l => l.IsCompleted);
                lives.Add(live.Life = LiveAsync(key, live, opening));
            }
        }
        // An interrupted call leaves a start in progress to the next one.
        var (connection, own) = await live.Ready.Task.WaitAsync(ct).ConfigureAwait(false);
        var limit = own ?? Longest;
        using var late = new CancellationTokenSource(limit, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct, late.Token);
        try { return await connection.CallAsync(tool, input, bound.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (late.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new NoAnswer($"{tool} did not answer in {limit.TotalSeconds:0} seconds.");
        }
        catch (IOException broken)
        {
            if (live.Stopping.IsCancellationRequested) throw new NoAnswer($"{key.Connector} was stopped during the call.");
            string? why;
            // Its exit tells more than the broken stream does.
            try { why = await live.Life.WaitAsync(Grace * 2, writes.Clock, ct).ConfigureAwait(false); }
            catch (TimeoutException) { why = broken.Message; }
            throw new NoAnswer($"{key.Connector} stopped during the call. {why ?? "Its run ended."}");
        }
        catch (Exception e) when (e is not OperationCanceledException) { throw new NoAnswer($"The answer of {tool} could not be read. {e.Message}"); }
    }

    /// <summary>Greet a connector that was just started, within its time. A failure says how the program ended or what it wrote last.</summary>
    public async Task<IConnection> GreetAsync(IPluginDriver driver, ProgramStreams streams, string folder, LastLines lines, Task<Message>? exit, CancellationToken ct)
    {
        using var late = new CancellationTokenSource(Greeting, writes.Clock);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct, late.Token);
        try { return await driver.ConnectAsync(streams, folder, bound.Token).ConfigureAwait(false); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            if (late.IsCancellationRequested) throw new TimeoutException(lines.After($"It did not answer in {Greeting.TotalSeconds:0} seconds"));
            if (exit is null) throw new IOException(lines.After(e.Message));
            await Task.WhenAny(exit, Task.Delay(Grace, writes.Clock, ct)).ConfigureAwait(false);
            throw new IOException(exit.IsCompletedSuccessfully ? await ExitedAsync(exit.Result, lines).ConfigureAwait(false) : lines.After(e.Message));
        }
    }

    async Task<string> ExitedAsync(Message exit, LastLines lines)
    {
        await Task.WhenAny(lines.Ended, Task.Delay(Grace, writes.Clock)).ConfigureAwait(false);
        return lines.After(exit.Attrs[HalProtocol.AttrNames.Code] is Value.Number { V: var code } ? $"It exited with code {code:0}" : "It was ended");
    }

    // One owner from the group's opening to its end. It leaves the table first, so a call made while it cleans up starts a fresh one.
    async Task<string?> LiveAsync(Beside key, Live live, Opening opening)
    {
        await Task.Yield();
        var name = $"plugin-{Guid.NewGuid():N}";
        var exit = programs.Ending(name);
        var lines = new LastLines();
        ProgramStreams? streams = null;
        IConnection? connection = null;
        string? why = null;
        var failed = false;
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(closing, live.Stopping.Token);
            var environment = (await programs.EnvironmentAsync(stop.Token).ConfigureAwait(false)).Start();
            var start = await opening.Start(environment, stop.Token).ConfigureAwait(false);
            foreach (var (variable, value) in start.Environment) environment[variable] = value;
            var started = (await writes.RetryAsync(() => hal.StartAsync(start.Command[0], [.. start.Command.Skip(1)], start.Folder, environment,
                ProgramGrace.AtInputsEnd, writes.Deadline, opening.Launch, cancel: stop.Token, tag: name), stop.Token).ConfigureAwait(false)).Required();
            streams = started.Streams!;
            lines.Read(streams.Error);
            connection = await GreetAsync(opening.Driver, streams, start.Folder, lines, exit, stop.Token).ConfigureAwait(false);
            await Tell(key, name, Changed(key.Connector, live.Plugin, connection.Tools) ? "changed" : "running", null).ConfigureAwait(false);
            live.Ready.TrySetResult((connection, start.CallLimit));
            await exit.WaitAsync(stop.Token).ConfigureAwait(false);
            // At its run's end its input closes, and a well-behaved one then leaves by itself, with code 0. One that is killed after its grace did nothing wrong either.
            if (exit.Result.Attrs[HalProtocol.AttrNames.End] == Value.Of("Finished"))
                (failed, why) = (exit.Result.Attrs[HalProtocol.AttrNames.Code] != Value.Of(0), await ExitedAsync(exit.Result, lines).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested || live.Stopping.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }   // Daoris is quitting.
        catch (Exception e) { (failed, why) = (true, e.Message); }
        finally
        {
            lock (gate) if (running.GetValueOrDefault(key) == live) running.Remove(key);
            live.Ready.TrySetException(new IOException(why is null ? $"{key.Connector} was stopped." : $"{key.Connector} could not start. {why}"));
            _ = live.Ready.Task.Exception;
        }
        try
        {
            try { if (connection is not null) await connection.DisposeAsync().ConfigureAwait(false); }
            finally { streams?.Dispose(); }
            // Closing the pipes starts Hal's grace period. Only the exit of this program proves it stopped.
            if (!failed && streams is not null) await exit.WaitAsync(closing).ConfigureAwait(false);
            await Tell(key, name, failed ? "failed" : "stopped", why).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
        finally { programs.Forget(name); }
        return why;
    }

    public Task CloseAsync()
    {
        lock (gate) return Task.WhenAll(lives);
    }
}

/// <summary>The last lines a program wrote to its error stream, for the reason given when it stops.</summary>
sealed class LastLines
{
    readonly Queue<string> lines = [];
    public Task Ended { get; private set; } = Task.CompletedTask;

    public void Read(Stream errors) => Ended = Task.Run(async () =>
    {
        try
        {
            using var reader = new StreamReader(errors, Encoding.UTF8, leaveOpen: true);
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
                if (line.Trim() is { Length: > 0 } said)
                    lock (lines)
                    {
                        lines.Enqueue(said.Length <= 300 ? said : said[..300]);
                        if (lines.Count > 5) lines.Dequeue();
                    }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
    });

    public string After(string sentence)
    {
        sentence = sentence.TrimEnd('.');
        lock (lines) return lines.Count == 0 ? sentence + "." : $"{sentence}. It last wrote:\n{string.Join('\n', lines)}";
    }
}
