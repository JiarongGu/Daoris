using System.Threading.Channels;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

public enum AccountPhase { Unchecked, SignedOut, SigningIn, SignedIn, Expired, Limited, NoSignIn }

/// <summary>What a person is shown to sign in: a page to open, and a code to give it where the provider asks for one.</summary>
public sealed record SignInPrompt(string Link, string? Code = null)
{
    /// <summary>The page ends by sending the browser to an address of the provider's own program. Where that program runs at a site the browser may not
    /// reach it, and the person can hand the address over instead (<see cref="SignInReturn"/>).</summary>
    public bool Returns { get; init; }
    /// <summary>The page can end by showing a code instead, which the provider's program waits for (<see cref="AccountProcess.PastedAsync"/>).</summary>
    public bool Pastes { get; init; }
    /// <summary>The code was handed to the program, which has not answered yet.</summary>
    public bool Given { get; init; }
    /// <summary>Why the address or the code last handed over did not finish the sign-in.</summary>
    public string? Problem { get; init; }
    /// <summary>When the sign-in is given up. The host sets it.</summary>
    public DateTimeOffset? Until { get; init; }
}

/// <summary>How far a sign-in is: its program is starting, it waits for the person on the page, or the provider has taken it and the account is being read.</summary>
public enum SignInStep { Starting, Waiting, Reading }

public sealed record AccountReport(AccountPhase Phase, string? Identity = null, IReadOnlyList<string>? Models = null,
    IReadOnlyList<Report.Quota>? Usage = null, DateTimeOffset? Expires = null)
{
    /// <summary>What this login reported. One projection of the identifiers also serves name-only lookups and launch checks.</summary>
    public IReadOnlyList<Model>? Catalog
    {
        get;
        init
        {
            field = value;
            Models = value?.Select(model => model.Name).Distinct().ToArray();
        }
    }

    public string? Incomplete { get; init; }

    public string? ModelProblem(string? model) => model is not null && Models is not null && !Models.Contains(model)
        ? "accounts.notOffered" : null;

    public AccountPhase PhaseAt(DateTimeOffset now) =>
        Phase == AccountPhase.SignedIn && Expires <= now ? AccountPhase.Expired : Phase;
}

/// <summary>A driver that signs in can inspect or sign in to one configured account without opening a session.
/// Only the public challenge and account facts leave the driver's stream protocol. A provider that keeps each login
/// in a folder names the variable holding it, and an account without that home cannot be read; with no home variable
/// the account's whole environment is what the provider reads. A driver with no sign-in declares no access.</summary>
public sealed record AccountAccess(string? HomeVariable,
    Func<AccountProcess, bool, Action<SignInPrompt>, CancellationToken, Task<AccountReport>> Read,
    bool ReportsPercent = false)
{
    /// <summary>Where the provider's program keeps its sign-in at a site when it is told of no other place, as a shell there writes it. An account at a
    /// site needs no home of its own then. None where this driver's program cannot run at one.</summary>
    public string? SiteHome { get; init; }

    /// <summary>Variables the provider's program has on every start, under the account's own, as its runs have them.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>It can also sign in by a code the person types on the provider's page, with nothing sent back to this computer.</summary>
    public bool ByCode { get; init; }
}

/// <summary>The one program of an account's sign-in or check, started for its driver under the account's variables.</summary>
public abstract class AccountProcess
{
    /// <summary>The person asked to sign in by a code (<see cref="AccountAccess.ByCode"/>).</summary>
    public bool ByCode { get; init; }
    public bool StatusOnly { get; init; }
    /// <summary>The folder its programs start in.</summary>
    public abstract string Folder { get; }

    /// <summary>Extra variables for a command on this computer. None at another site, where a local helper cannot run.</summary>
    public virtual IDictionary<string, string>? LocalVariables => null;

    // A provider can change its home before a second program or exchange reports the models.
    // Save these observations even when cancellation interrupts the rest of the exchange.
    internal bool Completed { get; private set; }
    internal AccountReport? Status { get; private set; }
    internal Action? Taken { get; init; }
    /// <summary>The provider has taken the sign-in. What follows only reads the account.</summary>
    public void Authenticated()
    {
        Completed = true;
        Taken?.Invoke();
    }
    public AccountReport Identified(AccountReport status) => Status = status;

    readonly Channel<string> pasted = Channel.CreateUnbounded<string>();
    protected internal void Paste(string code) => pasted.Writer.TryWrite(code);
    /// <summary>The next code the person copied from the page, always one line. A driver whose prompt says <see cref="SignInPrompt.Pastes"/> passes it to its
    /// program.</summary>
    public ValueTask<string> PastedAsync(CancellationToken ct) => pasted.Reader.ReadAsync(ct);

    public abstract Task<T> RunAsync<T>(string[] command, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct);

    // Both protocols use one JSON object per line. Never send diagnostics or
    // the raw reply to the window, including when parsing fails.
    public Task<T> ProtocolAsync<T>(string[] command, Func<StreamReader, StreamWriter, CancellationToken, Task<T>> exchange,
        CancellationToken ct) => RunAsync(command, async (streams, _, until) =>
    {
        using var reader = new StreamReader(streams.Output, leaveOpen: true);
        using var writer = new StreamWriter(streams.Input, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
        using var drain = CancellationTokenSource.CreateLinkedTokenSource(until);
        var error = streams.Error.CopyToAsync(Stream.Null, drain.Token);
        try { return await exchange(reader, writer, until).ConfigureAwait(false); }
        finally
        {
            drain.Cancel();
            try { await error.ConfigureAwait(false); }
            catch (OperationCanceledException) when (drain.IsCancellationRequested) { }
        }
    }, ct);
}
