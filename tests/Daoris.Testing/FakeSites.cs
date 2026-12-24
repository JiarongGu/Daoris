using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>Sites in memory. Each names this system's own files under <see cref="Mount"/>, and keeps its own under a folder of this system's, as a
/// Linux beside Windows does. What runs there is a program of <see cref="FakeProcesses"/>.</summary>
public sealed class FakeSites : ISites
{
    public const string Garden = "hill:1", Mount = "/mnt/here", Kept = "/hill", Home = "/people/me";

    readonly Dictionary<string, (string Name, SiteResult Result)> sites = [];
    int opened;

    /// <summary>One site, Garden, with a program that asks for an address on its loopback.</summary>
    public FakeSites() => Set(Garden, "Hill: Garden", new SiteResult.Read(new(
        new Dictionary<string, string> { ["HOME"] = Home, ["PATH"] = "/site/bin" }, Home, [new(Kept, ""), new("", Mount)]) { LoopbackGet = ["ask"] }));

    public string Here => "Here";

    /// <summary>What an open waits on, given its caller's token: a site that is slow to start.</summary>
    public Func<CancellationToken, Task>? Starting { get; init; }

    /// <summary>How many times a site was opened.</summary>
    public int Opened => Volatile.Read(ref opened);

    public void Set(string id, string name, SiteResult result)
    {
        lock (sites) sites[id] = (name, result);
    }

    public void Remove(string id)
    {
        lock (sites) sites.Remove(id);
    }

    public IReadOnlyList<Site> List()
    {
        lock (sites) return [.. sites.Select(s => new Site(s.Key, s.Value.Name))];
    }

    public async Task<SiteResult> OpenAsync(string id, bool again, CancellationToken cancel)
    {
        Interlocked.Increment(ref opened);
        if (Starting is { } starting) await starting(cancel).ConfigureAwait(false);
        lock (sites) return sites.TryGetValue(id, out var site) ? site.Result : new SiteResult.NotRead(SiteFailure.Missing, $"'{id}' is not on this computer");
    }
}
