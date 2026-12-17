using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Admission;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>Keep accepted Run keys through replacement of the host's stream.
/// A late bridge retry must never execute a previous command again.</summary>
public sealed class CommandHistory
{
    readonly HashSet<(string Session, string Key)> started = [];

    internal bool First(string session, string key)
    {
        lock (started) return started.Add((session, key));
    }
}

public enum CommandPhase { Permission, Queued, Starting, Running, Exited, Stopped, Denied, Failed, Timeout }
public sealed record CommandUpdate(string Session, string Operation, CommandPhase Phase,
    string? Output = null, double? Code = null, string? Problem = null, string[]? Argv = null, bool InputClosed = false);

public sealed partial class RuntimeService
{
    // Resolve the attempt in the session inbox, including a parked session whose consumer was released.
    public async Task<bool> TerminalAsync(string id, string key, string verb, string[]? argv, string? operation, string? text,
        string? path, CommandHistory history, Action<CommandUpdate> show, CancellationToken closing)
    {
        using var deadline = new CancellationTokenSource(leases.Runtime, clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, closing, stop.Token);
        bool Press(Life life, Session session)
        {
            if (until.IsCancellationRequested || !session.CanRunCommand) return false;
            if (life.Command is { } current)
            {
                if (current.Seen(key)) return true;
                if (verb != "run") return current.Control(operation, key, verb, text);
                if (!current.Ended.IsCompleted) return false;
            }
            if (verb != "run" || argv is not [var program, ..] || string.IsNullOrWhiteSpace(program) ||
                argv.Any(a => a is null)) return false;
            if (history.First(id, key)) life.Command = new(session, key, argv, path, life, programs, clock, show, closing);
            return true;
        }
        var lookup = new Life.Lookup { Press = Press };
        try { return Post(id, lookup) && await lookup.Task.WaitAsync(until.Token).ConfigureAwait(false) is not null; }
        catch (OperationCanceledException) { return false; }
    }
}

/// <summary>The session publishes the same native Run act as a driver. Only after its
/// release does Runtime take a program ticket. No agent turn or transcript entry is needed.</summary>
sealed class TerminalCommand
{
    readonly CancellationTokenSource stop;
    readonly HashSet<string> seen = [];
    readonly Channel<string> lines = Channel.CreateBounded<string>(64);
    readonly CommandUpdate command;
    readonly Action<CommandUpdate> show;
    volatile bool accepting;
    volatile bool inputClosed;
    public Task Ended { get; }

    public TerminalCommand(Session session, string key, string[] argv, string? path, Life life, ProgramRunner runner,
        TimeProvider clock, Action<CommandUpdate> publish, CancellationToken closing)
    {
        stop = CancellationTokenSource.CreateLinkedTokenSource(life.Token, closing);
        seen.Add(key);
        show = publish;
        command = new(session.Id, key, CommandPhase.Permission, Argv: argv);
        show(command);
        Ended = ExecuteAsync(session, life.Agent!, life.Given!.Env, runner, path, clock);
    }

    public bool Seen(string key) => seen.Contains(key);

    public void Cancel()
    {
        try { stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public bool Control(string? operation, string key, string verb, string? text)
    {
        if (command.Operation != operation || Ended.IsCompleted) return false;
        if (verb == "cancel") Cancel();
        else if (!accepting || inputClosed) return false;
        else if (verb == "eof")
        {
            inputClosed = true;
            lines.Writer.TryComplete();
        }
        else if (verb != "input" || text is null || !lines.Writer.TryWrite(text)) return false;
        seen.Add(key);
        return true;
    }

    async Task ExecuteAsync(Session session, Handle agent, IReadOnlyDictionary<string, string> variables,
        ProgramRunner runner, string? path, TimeProvider clock)
    {
        var argv = command.Argv!;
        CommandUpdate result;
        try
        {
            using var bound = new CancellationTokenSource(TimeSpan.FromHours(1), clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, bound.Token);
            var ct = linked.Token;
            var act = new Message(RuntimeService.Own(ActClass.Run), session.Id)
            {
                Key = $"terminal/{command.Operation}", Body = JsonSerializer.Serialize(new { argv, folder = session.Folder }),
            };
            var answer = await agent.CallAsync(act, cancel: ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!Machine.Allowed(answer))
                result = command with { Phase = CommandPhase.Denied, Problem = Machine.Why(answer) };
            else
            {
                show(command with { Phase = CommandPhase.Queued });
                var demand = new Demand(Demand.ProgramKind, $"terminal.{argv[0]}",
                    session.Place.Repository ?? session.Place.Workspace ?? "", session.Id, Span: TimeSpan.FromMinutes(10));
                var exit = await runner.RunAsync(demand, "terminal", async run =>
                {
                    show(command with { Phase = CommandPhase.Starting });
                    var env = new Dictionary<string, string>(await runner.EnvironmentAsync(run.Until).ConfigureAwait(false),
                        StringComparer.OrdinalIgnoreCase);
                    if (path is not null) env["PATH"] = path;
                    foreach (var (name, value) in variables) env[name] = value;
                    var program = (await run.StartAsync(argv, session.Folder, env).ConfigureAwait(false)).OrThrow()!;
                    using var streams = program.Streams!;
                    accepting = true;
                    show(command with { Phase = CommandPhase.Running });
                    using var io = CancellationTokenSource.CreateLinkedTokenSource(run.Until);
                    var writer = WriteAsync(streams.Input, io.Token);
                    var pipes = Task.WhenAll(ReadAsync(streams.Output, io.Token), ReadAsync(streams.Error, io.Token));
                    try
                    {
                        var code = await run.ExitAsync(program, pipes).ConfigureAwait(false);
                        if (code == 0) run.Passed();
                        return code;
                    }
                    finally
                    {
                        accepting = false;
                        io.Cancel();
                        try { await Task.WhenAll(writer, pipes).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (io.IsCancellationRequested) { }
                    }
                }, ct).ConfigureAwait(false);
                result = command with { Phase = exit.HasValue ? CommandPhase.Exited : CommandPhase.Stopped, Code = exit };
            }
        }
        catch (Exception) when (stop.IsCancellationRequested) { result = command with { Phase = CommandPhase.Stopped }; }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            result = command with { Phase = CommandPhase.Timeout };
        }
        catch (Exception e) { result = command with { Phase = CommandPhase.Failed, Problem = e.Message }; }
        stop.Dispose();
        show(result);
    }

    async Task ReadAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        var buffer = new char[4096];
        while (await reader.ReadAsync(buffer, ct).ConfigureAwait(false) is var n && n > 0)
            show(command with { Phase = CommandPhase.Running, Output = new string(buffer, 0, n), InputClosed = inputClosed });
    }

    async Task WriteAsync(Stream stream, CancellationToken ct)
    {
        try
        {
            await foreach (var line in lines.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).ConfigureAwait(false);
            stream.Dispose();
        }
        catch (IOException) { }
        finally
        {
            inputClosed = true;
            show(command with { Phase = CommandPhase.Running, InputClosed = true });
        }
    }
}
