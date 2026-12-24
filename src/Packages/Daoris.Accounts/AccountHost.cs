using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>What the accounts need of the program that holds them. It alone starts and ends processes, and reaches another system.</summary>
public interface IAccountHost
{
    /// <summary>How this system tells two variables apart.</summary>
    StringComparer VariableNames { get; }

    /// <summary>The folder a provider's program starts in on this system.</summary>
    string Folder { get; }

    /// <summary>What a program needs on this system before the account's own variables.</summary>
    Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct);

    /// <summary>Start one program and give the exchange its streams and a wait for its exit code, none where something ended it. However the exchange ends,
    /// the program and all it started have ended before this returns. A program that is not there is a <see cref="HalFault"/> of <see cref="Fault.NotFound"/>.</summary>
    Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct);

    /// <summary>The systems beside this one, asked for each time a person comes to look.</summary>
    Task<ProgramSites?> SitesAsync(CancellationToken ct) => Task.FromResult<ProgramSites?>(null);

    /// <summary>The environment of one of them, as last read or read <paramref name="again"/>.</summary>
    Task<CallResult<ProgramEnvironment>> SiteAsync(string site, bool again, CancellationToken ct) =>
        Task.FromResult(new CallResult<ProgramEnvironment>(Fault.NotFound));
}

/// <summary>What the person has of their own on the system Daoris runs on: the folder their programs keep their sign-ins under, spelled as an account's home
/// is, and the search path as it is each time a program starts.</summary>
public sealed record PersonPrograms(string? Folder, Func<string?> SearchPath)
{
    /// <summary>The folder a sign-in kept apart from the person's own goes under, spelled the same way. The host's to keep, so a folder in it is made when a
    /// program first needs it.</summary>
    public string? Separate { get; init; }
}

/// <summary>One start of a provider's program for an account. The environment is whole: the host adds nothing.</summary>
public sealed record AccountStart(string Provider, string[] Command, string Folder, IReadOnlyDictionary<string, string> Environment)
{
    /// <summary>The system beside this one it runs at.</summary>
    public string? Site { get; init; }
    /// <summary>The account's home as this system opens it, to make first where it is missing: a provider refuses one that is. None for a home the account
    /// names here itself.</summary>
    public string? Home { get; init; }
}

/// <summary>The programs of one check or sign-in, each started for its driver under the account's variables. The site's environment was read before the
/// first of them; none for the system Daoris runs on.</summary>
sealed class AccountAttempt(IAccountHost host, string provider, IReadOnlyDictionary<string, string> variables, string? home, ProgramEnvironment? site) : AccountProcess
{
    public ProgramEnvironment? Site => site;
    /// <summary>What the driver gives its program on every start (<see cref="AccountAccess.Environment"/>).</summary>
    public IReadOnlyDictionary<string, string>? Given { get; init; }
    /// <summary>The person's own search path, for an account that names none.</summary>
    public Func<string?>? SearchPath { get; init; }
    public override IDictionary<string, string>? LocalVariables { get; } = site is null ? new Dictionary<string, string>(host.VariableNames) : null;
    public override string Folder => site?.Site?.Home ?? host.Folder;

    public override async Task<T> RunAsync<T>(string[] command, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange,
        CancellationToken ct)
    {
        var system = site ?? await host.EnvironmentAsync(ct).ConfigureAwait(false);
        KeyValuePair<string, string>[] own = SearchPath?.Invoke() is { } path ? [new("PATH", path)] : [];
        return await host.RunAsync(new AccountStart(provider, command, Folder, system.Start(own, Given, variables, LocalVariables))
        {
            Site = system.Site?.Id, Home = system.Site is { } there && home is not null ? there.ToHost(there.Expand(home)) : home,
        }, exchange, ct).ConfigureAwait(false);
    }
}
