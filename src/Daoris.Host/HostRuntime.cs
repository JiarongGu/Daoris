using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Daoris.Drivers;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The host over one home, as one composition: the units, the bus, the command line's anonymous pipe, the role holders and the views.
/// `daoris-host serve` and the desktop both start it, so there is one code path. Starting takes the home's lock (a refusal names its holder) and
/// opens the units, which is the recovery; disposing stops everything and lets go.</summary>
public sealed class HostRuntime : IAsyncDisposable
{
    readonly FileStream held;
    readonly CancellationTokenSource life = new();
    readonly Units units;
    readonly ViewService views;
    readonly Verbs verbs;
    readonly Assistant assistant;
    readonly Task starting, listening, holding, standingTask;
    int stopping;

    HostRuntime(Home home, string? profile, Action<string>? openFolder, Action<string>? openLink)
    {
        Home = home;
        var log = new HostLog(home.Sub("host.log"));   // opened first: a start that fails says why, and nothing is held yet if it cannot
        held = home.TakeLock();
        try
        {
            units = new Units(home, log.Write, life.Token, profile, openFolder, openLink);   // opening the units is the recovery: each session is looked at once
            RootRows? root = null;
            Assistant? front = null;
            var setup = new SetupRows(home, units, TimeProvider.System, log.Write);
            verbs = new Verbs(home, units, () => { root?.Refresh(); _ = setup.RefreshAsync(life.Token); front?.Refresh(); });
            // Each long-running task says its own fault the moment it ends with one, not when the host stops.
            Task Said(string name, Task task) =>
                task.ContinueWith(t => { if (t.IsFaulted) log.Write($"{name}: {t.Exception!.GetBaseException()}"); }, TaskScheduler.Default);
            // Each open run is judged once at the start; from then on a fact, a holder's answer or a bus timer wakes a run or a session, never a period.
            starting = Said("delivery", units.Delivery.LookAsync(life.Token));
            listening = Said("pipe", ListenAsync(home.Pipe, verbs, log, life.Token));
 root = new RootRows(home, units, verbs, TimeProvider.System, openFolder);
            (assistant, var standing) = AssistantTools.Open(home, units, verbs, setup, TimeProvider.System, log.Write, life.Token);
            front = assistant;
            standingTask = Said("assistant", standing);
            views = new ViewService(units.Work.Access, [.. units.Sources, root, setup, assistant], home.Sub("views"), TimeProvider.System, log.Write, Catalogues());
            views.Looking += place => _ = units.AccountRows.Look(place == Views.Places.DomainPlace("accounts"));   // stale readings are read while the accounts page is in front, and not otherwise
            holding = Task.WhenAll(Said("bus", units.Bus.RunAsync(life.Token)), Said("holders", units.Holders.RunAsync(life.Token)));
            OwnerSurface = new Views.OwnerSurface(views, units.Actors.Root);
        }
        catch (Exception e)
        {
            log.Write($"start failed: {e}");
            life.Cancel();
            units?.Dispose();
            held.Dispose();
            throw;
        }
    }

    /// <summary>The words of every unit this host is made of, read once for the views to match what root types.</summary>
    static Lexicon Catalogues() =>
        Lexicon.Of(typeof(HostRuntime).Assembly.GetReferencedAssemblies().Where(a => a.Name!.StartsWith("Daoris.", StringComparison.Ordinal)).Select(System.Reflection.Assembly.Load).Prepend(typeof(HostRuntime).Assembly));

    internal Home Home { get; }

    /// <summary>The views and root: what root's own window is given. A press through it is root's.</summary>
    public Views.OwnerSurface OwnerSurface { get; }

    /// <summary>The name of the command line's pipe.</summary>
    public string Pipe => Home.Pipe;

    /// <summary>Starts the host over `folder` (`DAORIS_HOME`, else the machine's default when null). `profile` is where the agents' own sign-ins of this machine are kept (the user's profile folder when null); `openFolder` opens a folder for root where the desktop gives one, and `openLink` an https address of an agent's own sign-in in root's browser.</summary>
    public static HostRuntime Start(string? folder = null, string? profile = null, Action<string>? openFolder = null, Action<string>? openLink = null) => new(folder is null ? Home.Open() : new Home(folder), profile, openFolder, openLink);

    /// <summary>A press as `by` (a verb and its words); what it came to, or the refusal's words as an exception.</summary>
    public Task<string> PressAsync(string[] words, Actor by, CancellationToken ct) =>
        Volatile.Read(ref stopping) != 0 ? throw new Refusal("refused: the host is stopping")
        : words.Length == 0 ? throw new Refusal("refused: not a press") : verbs.RunAsync(words[0], words[1..], by, ct);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref stopping, 1) != 0) return;
        life.Cancel();
        try { await Task.WhenAll(starting, listening, holding, standingTask).WaitAsync(TimeSpan.FromSeconds(30)); }
        catch { }   // a task that faulted has said so in the log; what it held is still let go below
        finally
        {
            views.Dispose();
            assistant.Dispose();
            units.Dispose();
            held.Dispose();
            life.Dispose();
        }
    }

    /// <summary>The command line's pipe: whoever connects is anonymous (reads rows); each press one line in, one line out.</summary>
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
        WireReply reply;
        try
        {
            using var read = CancellationTokenSource.CreateLinkedTokenSource(ct);
            read.CancelAfter(TimeSpan.FromSeconds(10));
            var line = await new StreamReader(pipe, Encoding.UTF8, false, 4096, true).ReadLineAsync(read.Token);
            var press = line is null ? null : JsonSerializer.Deserialize<PipeCommand>(line, Wire.Json);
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
