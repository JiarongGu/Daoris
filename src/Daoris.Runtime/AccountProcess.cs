using Daoris.Admission;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

public enum AccountPhase { Unchecked, SignedOut, SigningIn, SignedIn, Expired, Limited, NoSignIn }
public sealed record SignInPrompt(string Link, string? Code = null);
public sealed record AccountReport(AccountPhase Phase, string? Identity = null, IReadOnlyList<string>? Models = null,
    IReadOnlyList<Report.Quota>? Usage = null, DateTimeOffset? Expires = null)
{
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
    bool ReportsPercent = false);

public sealed class AccountProcess(ProgramRunner programs, string folder, string provider, IReadOnlyDictionary<string, string> variables)
{
    // A provider can change its home before a second program or exchange reports the models.
    // Save these observations even when cancellation interrupts the rest of the exchange.
    internal bool Completed { get; private set; }
    internal AccountReport? Status { get; private set; }
    public bool StatusOnly { get; internal init; }
    public void Authenticated() => Completed = true;
    public AccountReport Identified(AccountReport status) => Status = status;

    public async Task<T> RunAsync<T>(string[] command, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange,
        CancellationToken ct)
    {
        var env = (await programs.EnvironmentAsync(ct).ConfigureAwait(false)).Start(variables);
        var demand = new Demand(Demand.ProgramKind, $"account.{provider}", "", "window", Span: TimeSpan.FromMinutes(10));
        return await programs.RunAsync(demand, "account", async run =>
        {
            var result = await run.StartAsync(command, folder, env).ConfigureAwait(false);
            var process = result.OrThrow() ?? throw new IOException();
            using var streams = process.Streams ?? throw new IOException();
            Task<double?> Exit() => run.ExitAsync(process, Task.CompletedTask);
            var answer = await exchange(streams, Exit, run.Until).ConfigureAwait(false);
            run.Passed();
            return answer;
        }, ct).ConfigureAwait(false);
    }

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
