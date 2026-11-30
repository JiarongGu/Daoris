using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Daoris.Host;

/// <summary>The executable's one entry. `serve` is the host over a home; any other verb is the client of the host serving it.</summary>
static class HostApp
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            await Console.Error.WriteLineAsync("usage: daoris-host serve | <verb> [args] (repo add, account add|sign-in, agent update|rollback, ask, answer, say, stop, hand-over, rows, policy propose|accept)");
            return 2;
        }
        try
        {
            if (args[0] == "connect") return await ConnectAsync(args);
            return args[0] == "serve" && args.Length == 1 ? await ServeAsync(Home.Open()) : await ClientAsync(Home.Open(), args);
        }
        catch (Refusal e)
        {
            await Console.Error.WriteLineAsync("daoris-host: " + e.Message);
            return 1;
        }
    }

    /// <summary>`connect <home> <line>`: the connector an agent is handed, an MCP server on stdio whose two tools go to the agents' door.</summary>
    static async Task<int> ConnectAsync(string[] args)
    {
        if (args.Length != 3) throw new Refusal("usage: daoris-host connect <home> <line>");
        var home = new Home(args[1]);
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            await McpServer.RunAsync(args[2], Console.In, Console.Out, (verb, a, ct) => AgentDoor.SendAsync(home, verb, a, ct), wait.Token);
        }
        catch (OperationCanceledException) { }
        return 0;
    }

    static async Task<int> ClientAsync(Home home, string[] args)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(15));   // a sign-in may wait for the owner's browser
        var reply = await Wire.SendAsync(home, args[0], args[1..], stop.Token);
        await (reply.Ok ? Console.Out : Console.Error).WriteLineAsync(reply.Text);
        return reply.Ok ? 0 : 1;
    }

    static async Task<int> ServeAsync(Home home)
    {
        using var held = home.TakeLock();
        var log = new HostLog(home.Sub("host.log"));
        var key = home.EnsureKey(log.Write);
        using var life = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; life.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => life.Cancel();

        using var units = new Units(home, log.Write);   // opening the units is the recovery
        var looks = new Looks(
        [
            ("delivery", Knobs.Faulty("delivery", units.Delivery.LookAsync, log.Write)),
            ("lines", Knobs.Faulty("lines", units.Lines.LookAsync, log.Write)),
        ], Knobs.Period(log.Write), Knobs.Bound(log.Write), log.Write);
        var verbs = new Verbs(home, units, () => _ = looks.Once(life.Token));
        var verifier = new Verifier(key);

        var ticking = looks.RunAsync(life.Token);
        var listening = ListenAsync(home.Pipe, verifier, verbs, log, life.Token);
        var agents = AgentDoor.ListenAsync(AgentDoor.PipeOf(home), units.Lines, log, life.Token);
        var holding = units.Holders.RunAsync(life.Token).ContinueWith(t => { if (t.IsFaulted) log.Write($"holders: {t.Exception!.GetBaseException()}"); }, TaskScheduler.Default);
        Console.Out.WriteLine($"daoris-host serving pid={Environment.ProcessId} pipe={home.Pipe}");
        Console.Out.Flush();
        await Task.WhenAll(ticking, listening, agents, holding);
        return 0;
    }

    /// <summary>The pipe, limited to the current user: each press one line in, one line out.</summary>
    static async Task ListenAsync(string name, Verifier verifier, Verbs verbs, HostLog log, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var server = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct);
                _ = Task.Run(() => AnswerAsync(server, verifier, verbs, log, ct), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) { }
    }

    static async Task AnswerAsync(NamedPipeServerStream pipe, Verifier verifier, Verbs verbs, HostLog log, CancellationToken ct)
    {
        await using var _ = pipe;
        Reply reply;
        try
        {
            using var read = CancellationTokenSource.CreateLinkedTokenSource(ct);
            read.CancelAfter(TimeSpan.FromSeconds(10));
            var line = await new StreamReader(pipe, Encoding.UTF8, false, 4096, true).ReadLineAsync(read.Token);
            var press = line is null ? null : JsonSerializer.Deserialize<PressLine>(line, Wire.Json);
            if (press is null || press.Args is null || press.Verb is null) reply = new(false, "refused: not a press");
            else if (verifier.Check(press) is { } refused) reply = new(false, refused);
            else reply = new(true, await verbs.RunAsync(press.Verb, press.Args, ct));
        }
        catch (Refusal e) { reply = new(false, e.Message); }
        catch (Exception e) when (e is JsonException or OperationCanceledException or IOException)
        {
            reply = new(false, "refused: the press could not be read: " + e.Message);
        }
        catch (Exception e)
        {
            log.Write($"press: {e}");
            reply = new(false, "the host failed: " + e.Message);
        }
        try
        {
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply, Wire.Json) + "\n"), CancellationToken.None);
            await pipe.FlushAsync(CancellationToken.None);
        }
        catch (IOException) { }   // the one who pressed has gone
    }
}
