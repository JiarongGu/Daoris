using Daoris.Kernel;
using System.Text;
using System.Text.Json;

namespace Daoris.Host;

/// <summary>The executable's one entry. `serve` is the headless host over a home (the desktop is the form with a window); any other verb is the client of the host serving it.</summary>
static class HostApp
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            await Console.Error.WriteLineAsync("usage: daoris-host serve [--seat console] | <verb> [args] (repo add, account add|sign-in, agent update|rollback, ask, answer, say, stop, hand-over, rows, policy propose|accept, plugin add|on|off|update|accept)");
            return 2;
        }
        try
        {
            return args is ["serve"] ? await ServeAsync(false) : args is ["serve", "--seat", "console"] ? await ServeAsync(true) : await ClientAsync(Home.Open(), args);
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

    static async Task<int> ServeAsync(bool consoleSeat)
    {
        using var life = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; life.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => life.Cancel();

        await using var host = HostRuntime.Start();
        _ = Task.Run(() => SeatAsync(host, consoleSeat, life.Token), CancellationToken.None);   // a blocking read of the console: not awaited, it ends with the process
        Console.Out.WriteLine($"daoris-host serving pid={Environment.ProcessId} pipe={host.Pipe}");
        Console.Out.Flush();
        try { await Task.Delay(Timeout.Infinite, life.Token); }
        catch (OperationCanceledException) { }
        return 0;
    }

    /// <summary>The headless host's owner seat, only where the launcher asked for it (`--seat console`, D384): the console that runs it (the desktop's is its
    /// window). Without it a line on the standard input is answered that there is no console seat. Each line on its standard input is one press in the
    /// command line's words (`answer q1 yes "fine"`), answered by one line (`{ ok, text }`); a press there is the owner's because the host opened that
    /// channel to its own console and to nobody else. Where nothing is attached the seat is empty.</summary>
    static async Task SeatAsync(HostRuntime host, bool open, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && Console.In.ReadLine() is { } line)
            {
                Reply reply;
                if (!open) reply = new(false, "refused: this host has no console seat; start it with --seat console to open one");
                else
                {
                    try { reply = new(true, await host.PressAsync([.. Words(line)], host.Seat.Owner, ct)); }
                    catch (Refusal e) { reply = new(false, e.Message); }
                    catch (FormatException e) { reply = new(false, "refused: the press could not be read: " + e.Message); }
                }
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
}
