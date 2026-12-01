using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The host over one home, as one composition: the units, the looks, the command line's anonymous pipe, the role holders and the views.
/// `daoris-host serve` and the desktop both start it, so there is one code path. Starting takes the home's lock (a refusal names its holder) and
/// opens the units, which is the recovery; disposing stops everything and lets go.</summary>
public sealed class HostRuntime : IAsyncDisposable
{
    readonly FileStream held;
    readonly CancellationTokenSource life = new();
    readonly Units units;
    readonly ViewService views;
    readonly Verbs verbs;
    readonly Desk desk;
    readonly Task ticking, listening, holding;
    int stopping;

    HostRuntime(Home home, TimeSpan? period, string? profile, Action<string>? openFolder)
    {
        Home = home;
        held = home.TakeLock();
        try
        {
            var log = new HostLog(home.Sub("host.log"));
            units = new Units(home, log.Write, profile, openFolder);   // opening the units is the recovery
            var looks = new Looks(
            [
                ("delivery", Knobs.Faulty("delivery", units.Delivery.LookAsync, log.Write)),
                ("lines", Knobs.Faulty("lines", units.Lines.LookAsync, log.Write)),
            ], period ?? Knobs.Period(log.Write), Knobs.Bound(log.Write), log.Write);
            OwnerRows? owner = null;
            Desk? front = null;
            var setup = new SetupRows(home, units, new SystemClock(), log.Write);
            verbs = new Verbs(home, units, () => { _ = looks.Once(life.Token); owner?.Refresh(); _ = setup.RefreshAsync(life.Token); front?.Refresh(); });
            // Each long-running task says its own fault the moment it ends with one, not when the host stops.
            Task Said(string name, Task task) =>
                task.ContinueWith(t => { if (t.IsFaulted) log.Write($"{name}: {t.Exception!.GetBaseException()}"); }, TaskScheduler.Default);
            ticking = Said("looks", looks.RunAsync(life.Token));
            listening = Said("pipe", ListenAsync(home.Pipe, verbs, log, life.Token));
            owner = new OwnerRows(home, units, verbs, new SystemClock(), openFolder);
            desk = front = DeskTools.Open(home, units, verbs, setup, new SystemClock());
            views = new ViewService([.. units.Sources, owner, setup, desk], home.Sub("views"), new SystemClock(), () => { _ = looks.Once(life.Token); desk.Refresh(); }, log.Write, Catalogues());
            holding = Task.WhenAll(Said("bus", units.Bus.RunAsync(life.Token)), Said("holders", units.Holders.RunAsync(life.Token)));
            Seat = new Seat(views, units.Actors.Owner);
        }
        catch
        {
            life.Cancel();
            units?.Dispose();
            held.Dispose();
            throw;
        }
    }

    /// <summary>The words of every unit this host is made of, read once for the views to match what the owner types.</summary>
    static Lexicon Catalogues() =>
        Lexicon.Of(typeof(HostRuntime).Assembly.GetReferencedAssemblies().Where(a => a.Name!.StartsWith("Daoris.", StringComparison.Ordinal)).Select(System.Reflection.Assembly.Load).Prepend(typeof(HostRuntime).Assembly));

    internal Home Home { get; }

    /// <summary>The views and the owner: what the owner's own window is given. A press through it is the owner's.</summary>
    public Seat Seat { get; }

    /// <summary>The name of the command line's pipe.</summary>
    public string Pipe => Home.Pipe;

    /// <summary>Starts the host over `folder` (`DAORIS_HOME`, else the machine's default when null). `period` is the looks' pace where a caller sets it, else the knob's or the default; `profile` is where the agents' own sign-ins of this machine are kept (the user's profile folder when null).</summary>
    public static HostRuntime Start(string? folder = null, TimeSpan? period = null, string? profile = null, Action<string>? openFolder = null) => new(folder is null ? Home.Open() : new Home(folder), period, profile, openFolder);

    /// <summary>A press as `by` (a verb and its words); what it came to, or the refusal's words as an exception.</summary>
    public Task<string> PressAsync(string[] words, Actor by, CancellationToken ct) =>
        Volatile.Read(ref stopping) != 0 ? throw new Refusal("refused: the host is stopping")
        : words.Length == 0 ? throw new Refusal("refused: not a press") : verbs.RunAsync(words[0], words[1..], by, ct);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref stopping, 1) != 0) return;
        life.Cancel();
        try { await Task.WhenAll(ticking, listening, holding); }
        catch { }   // a task that faulted has said so in the log; what it held is still let go below
        finally
        {
            views.Dispose();
            desk.Dispose();
            units.Dispose();
            held.Dispose();
            life.Dispose();
        }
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
        catch (IOException e) { log.Write($"pipe: the listener ended: {e.Message}"); }   // the host goes on, without the command line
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
