using System.Text;
using System.Threading.Channels;
using Daoris.Admission;
using Daoris.Commands;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Keep accepted Run keys through replacement of the host's stream.
/// A late bridge retry must never execute a previous command again.</summary>
public sealed class CommandHistory
{
    readonly HashSet<(string Session, string Key)> started = [];

    internal bool Seen(string session, string key)
    {
        lock (started) return started.Contains((session, key));
    }

    internal bool First(string session, string key)
    {
        lock (started) return started.Add((session, key));
    }
}

/// <summary>Missing: there is no program of that name where it was to run.</summary>
public enum CommandPhase { Permission, Queued, Starting, Running, Exited, Stopped, Denied, Failed, Missing, Timeout }
public sealed record CommandUpdate(string Session, string Operation, CommandPhase Phase,
    string? Output = null, double? Code = null, string? Problem = null, string[]? Argv = null, bool InputClosed = false)
{
    /// <summary>The program and its arguments as one line. The permission card and the terminal both show this one.</summary>
    public string Line => CommandLine.Write(Argv ?? []);

    // A pipe read can reach the observer after the writer has closed.
    public CommandUpdate After(CommandUpdate? previous) =>
        Phase == CommandPhase.Running && previous?.InputClosed == true ? this with { InputClosed = true } : this;

    public static IReadOnlyList<string> Offered(bool available, CommandUpdate? latest) => !available ? [] : latest switch
    {
        { Phase: CommandPhase.Running, InputClosed: false } => ["input", "eof", "cancel"],
        { Phase: CommandPhase.Permission or CommandPhase.Queued or CommandPhase.Starting or CommandPhase.Running } => ["cancel"],
        _ => ["run"],
    };
}

public sealed partial class RuntimeService
{
    // Check the key and command in inbox order. Only a new Run needs a consumer. A Run without arguments is a script: its text goes
    // whole to a shell of the system the session's agent is on, which is known once the session is prepared.
    public async Task<bool> TerminalAsync(string id, string key, string verb, string[]? argv, string? operation, string? text,
        ProgramEnvironment? handed, CommandHistory history, Action<CommandUpdate> show, CancellationToken closing)
    {
        using var deadline = new CancellationTokenSource(leases.Runtime, clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, closing, stop.Token);
        async Task<bool> Press(Life life, Session session)
        {
            if (until.IsCancellationRequested || !session.CanRunCommand || string.IsNullOrWhiteSpace(key)) return false;
            if (verb != "run") return life.Command?.Control(operation, key, verb, text) == true;
            if (history.Seen(id, key)) return true;
            if (life.Command is { Ended.IsCompleted: false } || (argv is null ? string.IsNullOrWhiteSpace(text)
                : argv is not [var program, ..] || string.IsNullOrWhiteSpace(program) || argv.Any(a => a is null))) return false;
            if (life.Agent is null && session.Listening)
                await PrepareAsync(id, life, Machine.Prepare(session), forCommand: true).ConfigureAwait(false);
            session = Table()[id];
            if (until.IsCancellationRequested || life.Agent is null || !session.CanRunCommand || life.Prepared != session.Attempt) return false;
            if (history.First(id, key)) life.Command = new(session, key, argv ?? CommandLine.Script(text!, windows: life.Given!.Site is null), handed, life, programs, sites, writes, forFolder, show, closing);
            return true;
        }
        var lookup = new Life.Lookup<bool>(Press);
        try { return Post(id, lookup) && await lookup.Task.WaitAsync(until.Token).ConfigureAwait(false); }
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
    readonly Lock gate = new();
    readonly Action<CommandUpdate> show;
    CommandUpdate current;
    public Task Ended { get; }

    public TerminalCommand(Session session, string key, string[] argv, ProgramEnvironment? handed, Life life, ProgramRunner runner,
        SiteEnvironments sites, RecordWrites writes, FolderVariables? forFolder, Action<CommandUpdate> publish, CancellationToken closing)
    {
        stop = CancellationTokenSource.CreateLinkedTokenSource(life.Token, closing);
        seen.Add(key);
        show = publish;
        current = new(session.Id, key, CommandPhase.Permission, Argv: argv);
        show(current);
        Ended = ExecuteAsync(session, life.Agent!, life.Given!, runner, sites, handed, writes, forFolder);
    }

    public void Cancel()
    {
        try { stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public bool Control(string? operation, string key, string verb, string? text)
    {
        lock (gate)
        {
            if (current.Operation != operation) return false;
            if (seen.Contains(key)) return true;
            if (!CommandUpdate.Offered(true, current).Contains(verb)) return false;
            if (verb == "eof") CloseInput();
            else if (verb == "input" && (text is null || !lines.Writer.TryWrite(text))) return false;
            seen.Add(key);
        }
        if (verb == "cancel") Cancel();
        return true;
    }

    void Publish(CommandUpdate update)
    {
        lock (gate) show(current = update);
    }

    // Under the gate, stop accepting lines and publish that decision together.
    // The writer can still be draining earlier lines when the person cancels.
    void CloseInput()
    {
        if (current.InputClosed) return;
        lines.Writer.TryComplete();
        show(current = current with { InputClosed = true });
    }

    async Task ExecuteAsync(Session session, Handle agent, Given given,
        ProgramRunner runner, SiteEnvironments sites, ProgramEnvironment? handed, RecordWrites writes, FolderVariables? forFolder)
    {
        var command = current;
        var argv = command.Argv!;
        CommandUpdate result;
        try
        {
            using var bound = new CancellationTokenSource(TimeSpan.FromHours(1), writes.Clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, bound.Token);
            var ct = linked.Token;
            var act = new Message(RuntimeProtocol.Own(ActClass.Run), session.Id)
            {
                Key = $"terminal/{command.Operation}",
                Body = session.Folder + "\n" + command.Line,
            };
            var answer = await agent.CallAsync(act, cancel: ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!Machine.Allowed(answer))
                result = command with { Phase = CommandPhase.Denied, Problem = Machine.Why(answer) };
            else
            {
                Publish(command with { Phase = CommandPhase.Queued });
                var demand = new Demand(Demand.ProgramKind, $"terminal.{argv[0]}",
                    session.Place.Repository ?? session.Place.Workspace ?? "", session.Id, Span: TimeSpan.FromMinutes(10));
                var exit = await runner.RunAsync(demand, "terminal", async run =>
                {
                    Publish(command with { Phase = CommandPhase.Starting });
                    // It runs where the session's agent does, so both see the same programs and the same folder.
                    var system = given.Site is { } site ? (await sites.ReadAsync(site, false, run.Until).ConfigureAwait(false)).Required()
                        : await runner.EnvironmentAsync(run.Until).ConfigureAwait(false);
                    IReadOnlyDictionary<string, string> env = system.Start(given.Site is null ? handed?.Variables : null, given.Env);
                    if (forFolder is not null)
                        env = await writes.RetryAsync(() => forFolder(new(agent), system, session.Folder, env, writes.Deadline, run.Until), run.Until).ConfigureAwait(false);
                    var program = (await run.StartAsync(argv, system.Folder(session.Folder), env, ProgramGrace.WhenAsked, given.Site).ConfigureAwait(false)).OrThrow()!;
                    using var streams = program.Streams!;
                    Publish(command with { Phase = CommandPhase.Running });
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
                        lock (gate) CloseInput();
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
        // At a site a shell starts the program, and says itself that there is none.
        catch (HalFault e) when (e.Fault == Fault.NotFound && given.Site is null) { result = command with { Phase = CommandPhase.Missing, Problem = e.Message }; }
        catch (Exception e) { result = command with { Phase = CommandPhase.Failed, Problem = e.Message }; }
        stop.Dispose();
        Publish(result);
    }

    async Task ReadAsync(Stream stream, CancellationToken ct)
    {
        // A prompt can fill a buffer exactly and then wait for input. Publish each pipe
        // read immediately, retaining only an incomplete UTF-8 sequence until the next.
        var bytes = new byte[4096];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
        var decoder = Encoding.UTF8.GetDecoder();
        while (true)
        {
            var n = await stream.ReadAsync(bytes, ct).ConfigureAwait(false);
            var count = decoder.GetChars(bytes, 0, n, chars, 0, flush: n == 0);
            if (count > 0)
                lock (gate) show(current with { Output = new string(chars, 0, count) });
            if (n == 0) return;
        }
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
        finally { lock (gate) CloseInput(); }
    }
}
