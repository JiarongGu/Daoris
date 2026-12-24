using Daoris.Admission;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>What the accounts need of Daoris: a provider's program started through Hal with the room Admission gives it, and the sites Hal reads.</summary>
sealed class AccountPrograms(ProgramRunner programs, SiteEnvironments sites, string folder, StringComparer variables) : IAccountHost
{
    internal const int NoProgram = 127;
    public StringComparer VariableNames => variables;
    public string Folder => folder;
    public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct) => programs.EnvironmentAsync(ct);
    public Task<ProgramSites?> SitesAsync(CancellationToken ct) => sites.ListAsync(ct);
    public Task<CallResult<ProgramEnvironment>> SiteAsync(string site, bool again, CancellationToken ct) => sites.ReadAsync(site, again, ct);

    public async Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct)
    {
        if (start.Home is { } home) (await programs.Hal.CreateFolderAsync(home, programs.Deadline, ct).ConfigureAwait(false)).Check();
        var demand = new Demand(Demand.ProgramKind, $"account.{start.Provider}", "", "window", Span: TimeSpan.FromMinutes(10));
        return await programs.RunAsync(demand, "account", async run =>
        {
            var result = await run.StartAsync(start.Command, start.Folder, start.Environment, ProgramGrace.AtInputsEnd, start.Site).ConfigureAwait(false);
            var process = result.OrThrow() ?? throw new IOException();
            using var streams = process.Streams ?? throw new IOException();
            Task<double?> Exit() => run.ExitAsync(process, Task.CompletedTask);
            T answer;
            try { answer = await exchange(streams, Exit, run.Until).ConfigureAwait(false); }
            // At a site the shell that was to start the program says by this code that there is none.
            catch (Exception e) when (start.Site is not null && e is not OperationCanceledException)
            {
                if (await run.CodeAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false) == NoProgram)
                    throw new HalFault(Fault.NotFound, $"{start.Command[0]} is not installed at {start.Site}");
                throw;
            }
            run.Passed();
            return answer;
        }, ct).ConfigureAwait(false);
    }
}
