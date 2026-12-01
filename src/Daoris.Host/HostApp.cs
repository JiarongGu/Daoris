using Daoris.Kernel;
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
            return args[0] == "serve" && args.Length == 1 ? await ServeAsync(Home.Open()) : await ClientAsync(Home.Open(), args);
        }
        catch (Refusal e)
        {
            await Console.Error.WriteLineAsync("daoris-host: " + e.Message);
            return 1;
        }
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

        var ticking = looks.RunAsync(life.Token);
        var listening = ListenAsync(home.Pipe, verbs, log, life.Token);
        _ = Task.Run(() => SeatAsync(verbs, units.Actors.Owner, life.Token), CancellationToken.None);   // a blocking read of the console: not awaited, it ends with the process
        var holding = units.Holders.RunAsync(life.Token).ContinueWith(t => { if (t.IsFaulted) log.Write($"holders: {t.Exception!.GetBaseException()}"); }, TaskScheduler.Default);
        Console.Out.WriteLine($"daoris-host serving pid={Environment.ProcessId} pipe={home.Pipe}");
        Console.Out.Flush();
        await Task.WhenAll(ticking, listening, holding);
        return 0;
    }

    /// <summary>The owner's seat: the console that runs the host. Each line on its standard input is one press in the command line's words (`answer q1 yes "fine"`),
    /// answered by one line (`{ ok, text }`);
    /// a press there is the owner's because the host opened that channel to its own console and to nobody else. Where nothing is attached the seat is empty.</summary>
    static async Task SeatAsync(Verbs verbs, Actor owner, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && Console.In.ReadLine() is { } line)
            {
                Reply reply;
                try
                {
                    var words = Words(line);
                    reply = words.Count == 0 ? new(false, "refused: not a press") : new(true, await verbs.RunAsync(words[0], [.. words.Skip(1)], owner, ct));
                }
                catch (Refusal e) { reply = new(false, e.Message); }
                catch (FormatException e) { reply = new(false, "refused: the press could not be read: " + e.Message); }
                await Console.Out.WriteLineAsync(JsonSerializer.Serialize(reply, Wire.Json).AsMemory(), ct);
                await Console.Out.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>A line split as a shell splits a command: spaces part the words, double quotes keep spaces in one, a backslash keeps the next character
    /// (`\n` is a new line, since one press is one line).</summary>
    internal static List<string> Words(string line)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false, any = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '\\' && i + 1 < line.Length) { var next = line[++i]; word.Append(next == 'n' ? '\n' : next); any = true; }   // `\n` is a new line inside a word
            else if (c == '"') { quoted = !quoted; any = true; }
            else if (char.IsWhiteSpace(c) && !quoted) { if (any) words.Add(word.ToString()); word.Clear(); any = false; }
            else { word.Append(c); any = true; }
        }
        if (quoted) throw new FormatException("a quote is not closed");
        if (any) words.Add(word.ToString());
        return words;
    }

    /// <summary>The command line's pipe: whoever connects is anonymous (reads rows and does what the policy lets anyone); each press one line in, one line out.</summary>
    static async Task ListenAsync(string name, Verbs verbs, HostLog log, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var server = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                _ = Task.Run(() => AnswerAsync(server, verbs, log, ct), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) { }
    }

    static async Task AnswerAsync(NamedPipeServerStream pipe, Verbs verbs, HostLog log, CancellationToken ct)
    {
        await using var _ = pipe;
        Reply reply;
        try
        {
            using var read = CancellationTokenSource.CreateLinkedTokenSource(ct);
            read.CancelAfter(TimeSpan.FromSeconds(10));
            var line = await new StreamReader(pipe, Encoding.UTF8, false, 4096, true).ReadLineAsync(read.Token);
            var press = line is null ? null : JsonSerializer.Deserialize<Press>(line, Wire.Json);
            if (press is null || press.Args is null || press.Verb is null) reply = new(false, "refused: not a press");
            else reply = new(true, await verbs.RunAsync(press.Verb, press.Args, Actor.Anonymous, ct));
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
