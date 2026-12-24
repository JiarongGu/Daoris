using System.Collections.Immutable;
using System.IO.Pipelines;
using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;

namespace Daoris.Accounts.Tests;

/// <summary>A host of its own: programs are functions over their streams, and one other system may stand beside this one.</summary>
sealed class StandInHost(StringComparer? names = null) : IAccountHost
{
    public const string Hill = "hill:1";
    static readonly ProgramEnvironment There = new(new Dictionary<string, string> { ["HOME"] = "/people/me", ["PATH"] = "/hill/bin" }, StringComparison.Ordinal)
    {
        Site = new(Hill, "/people/me", [new("//hill", "")]) { Name = "Hill" }, LoopbackGet = ["ask"],
    };

    public Dictionary<string, Func<StreamReader, Task<int>>> Programs { get; } = [];
    /// <summary>Programs this computer does not have.</summary>
    public HashSet<string> Absent { get; } = [];
    public List<AccountStart> Started { get; } = [];
    public StringComparer VariableNames => names ?? StringComparer.Ordinal;
    public string Folder => "/here";

    public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new ProgramEnvironment(new Dictionary<string, string> { ["PATH"] = Path }, StringComparison.Ordinal));
    /// <summary>The person's search path as it is now.</summary>
    public string Path { get; set; } = "/bin";
    public Func<CancellationToken, Task<ProgramSites?>> Sites { get; init; } = _ => Task.FromResult<ProgramSites?>(new("Here", [new(Hill, "Hill")]));
    public Task<ProgramSites?> SitesAsync(CancellationToken ct) => Sites(ct);
    public Task<CallResult<ProgramEnvironment>> SiteAsync(string site, bool again, CancellationToken ct) =>
        Task.FromResult(site == Hill ? new CallResult<ProgramEnvironment>(null, Value: There) : new(Fault.NotFound));

    public async Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct)
    {
        lock (Started) Started.Add(start);
        if (Absent.Contains(start.Command[0])) throw new HalFault(Fault.NotFound, start.Command[0]);
        var input = new Pipe();
        using var reader = new StreamReader(input.Reader.AsStream(), Encoding.UTF8);
        var ended = Programs[start.Command[0]](reader);
        using var streams = new ProgramStreams(input.Writer.AsStream(), Stream.Null, Stream.Null, () => { });
        return await exchange(streams, async () => await ended.WaitAsync(ct), ct);
    }
}

/// <summary>A driver's word about accounts alone. It opens no run.</summary>
sealed class Maker(string provider, AccountAccess? access) : IDriver
{
    public Card Describe() => new(provider) { Models = [], Seeding = Seeding.Native };
    public AccountAccess? Accounts => access;
    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>One book over a host, and what it last published.</summary>
sealed class Desk : IAsyncDisposable
{
    readonly Lock gate = new();
    IReadOnlyList<ProviderReading> shown = [];
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Desk(StandInHost host, params (string Provider, AccountAccess? Access)[] makers) =>
        Book = new(makers.ToDictionary(m => m.Provider, m => (IDriver)new Maker(m.Provider, m.Access) is var driver ? (driver, driver.Describe()) : default), host, Clock,
            readings =>
            {
                lock (gate) { shown = readings; changed.TrySetResult(); changed = new(TaskCreationOptions.RunContinuationsAsynchronously); }
            }, CancellationToken.None);

    public FakeClock Clock { get; } = new();
    public AccountBook Book { get; }
    public ProviderReading Provider(string name) { lock (gate) return shown.Single(p => p.Provider == name); }

    public async Task<AccountReading> Until(string provider, Func<AccountReading, bool> ready)
    {
        var guard = Patience.Token;
        while (true)
        {
            // A publication comes from inside the book. A predicate may look back into it.
            IReadOnlyList<ProviderReading> snapshot;
            Task next;
            lock (gate) (snapshot, next) = (shown, changed.Task);
            if (snapshot.SingleOrDefault(p => p.Provider == provider)?.Accounts.SingleOrDefault(ready) is { } found) return found;
            await next.WaitAsync(guard);
        }
    }

    public static Account Named(string name, string? site = null, params (string Name, string Value)[] env) =>
        new(name, env.ToImmutableSortedDictionary(v => v.Name, v => v.Value), true) { Site = site };

    public ValueTask DisposeAsync() => Book.DisposeAsync();
}
