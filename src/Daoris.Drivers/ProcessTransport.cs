using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>What the transports that speak JSON-RPC lines to the agent's process share (D380, D387): starting it under the run's lease, the tools the run serves, the turn that is
/// settled once however it ends, what an exit or an error reply says, and an ask handed to the gate. The ACP transport and the Codex transport are the two; each adds its protocol's own
/// open, turn and answers.</summary>
internal abstract class ProcessTransport : ITransport
{
    protected ProcessTransport(TransportStart start)
    {
        Start = start;
        conversation = start.Resume ?? "";
        served = new ServedTools(start.Tools, () => start.Core.Report(new ServerGiven(start.Core.Now, ServedTools.Name, true)));
    }

    /// <summary>How long a stop waits on the agent (its interrupt written, or answered) before the process is ended anyway, on the run's clock.</summary>
    internal static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    protected TransportStart Start { get; }

    /// <summary>Under `turn`: which turn runs and whether it has been settled; whichever of a turn's endings comes first settles it.</summary>
    protected readonly object turn = new();
    protected int turnId;
    protected bool settled;

    /// <summary>The conversation's id: the one resumed, else the one the open is given.</summary>
    protected string conversation;

    protected IProcess? process;
    /// <summary>What the process was started as: its program, arguments and environment.</summary>
    protected ProcessSpec? spec;
    protected JsonLinesPeer? peer;
    protected Stderr? stderr;
    /// <summary>The run is reaped: a tool call still waiting ends with the run it came over.</summary>
    protected readonly ServedTools served;

    public abstract Task<string> OpenAsync(string prompt, CancellationToken ct);
    public abstract void Say(string words);
    public abstract Task InterruptAsync();
    public abstract Task<bool?> SignInAsync(Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct);
    public ModeRan? Mode { get; protected set; }

    /// <summary>Starts the process and reads its lines into <paramref name="incoming"/>; the exception where it could not start.</summary>
    protected Exception? Launch(Action<string, JsonObject> incoming)
    {
        try { process = Start.Held.Start(spec = Start.Spec(), Start.Owner); }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return e; }
        stderr = new Stderr(process, Start.Core.Seal.Another());
        peer = new JsonLinesPeer(process.Lines, process.Input, process.Exited, Start.Core.Clock, incoming);
        Start.Core.Watch(process);
        return null;
    }

    /// <summary>The opening of a run that could not start its process: the run fails with the words of why. True where the process started.</summary>
    protected bool Started(Action<string, JsonObject> incoming)
    {
        if (Launch(incoming) is not { } unstarted) return true;
        Start.Core.Fail(Start.Fatal(unstarted.Message));
        return false;
    }

    /// <summary>Begins a turn: a new turn number, not yet settled, <paramref name="reset"/> run under the lock, and <paramref name="request"/> sent off the caller's thread.</summary>
    protected void BeginTurn(Action reset, Func<int, Task> request)
    {
        int id;
        lock (turn)
        {
            id = ++turnId;
            settled = false;
            reset();
        }
        _ = Task.Run(() => request(id));
    }

    /// <summary>One message to the agent, awaited until <paramref name="ct"/>; an agent that no longer reads, or reads none of it in time, changes nothing an answer
    /// to it could (its end is read from its exit).</summary>
    protected async Task SendQuietly(JsonObject message, CancellationToken ct = default)
    {
        try { await peer!.SendAsync(message, ct); }
        catch (Exception e) when (e is IOException or OperationCanceledException) { }
    }

    /// <summary>A stop's grace on the run's clock: what it waits on the agent for, before the process is ended anyway.</summary>
    protected CancellationTokenSource Grace() => new(StopGrace, Start.Core.Clock);

    public async Task ReapAsync()
    {
        served.End();
        if (process is not null) await process.EndTreeAsync();
    }

    protected bool Settle(int id)
    {
        lock (turn)
        {
            if (id != turnId || settled) return false;
            return settled = true;
        }
    }

    protected async Task Failed(Failure failure)
    {
        await ReapAsync();
        Start.Core.Fail(failure);
    }

    /// <summary>The words an agent that died or refused left: its error, else what it wrote to its error stream.</summary>
    protected async Task<Failure> ReadAsync(Exception e)
    {
        var words = e.Message;
        if (e is PeerError { FromExit: true } && stderr is not null && await stderr.TailAsync() is { Length: > 0 } tail) words = tail;
        return Start.Read(words);
    }

    /// <summary>The reply to one ask of the agent's, <paramref name="request"/> as it sent it. One that carries a value Daoris holds, anywhere in its serialized text (its title, its
    /// arguments, a property's name), is refused at once: the seal stops a disclosure and never rewrites the act the gate decides on (design 46), and no agent needs its key in a
    /// command or a path. Else the run's mode answers it where its driver says the mode does (<paramref name="answer"/>), else the gate; an ask that fails is denied.</summary>
    protected async Task<PermissionReply> Ask(JsonNode? request, PermissionAsk ask, PermissionReply? answer = null)
    {
        if (Start.Core.Seal.Finds(request)) return PermissionReply.Deny("this request carries a key Daoris holds");
        if (answer is not null) return answer;
        try { return await Start.Ask(ask, CancellationToken.None); }
        catch (Exception) { return PermissionReply.Deny("the ask failed"); }
    }
}
