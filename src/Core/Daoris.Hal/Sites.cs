namespace Daoris.Hal;

/// <summary>Another system on this machine that a program can run in, with its own files, programs and sign-ins, as Windows keeps a Linux beside it.
/// The id is what a setting keeps. The name is for a person to read.</summary>
public sealed record Site(string Id, string Name);

/// <summary>A folder as this system names it and as the site does. Both end where a name may follow, without the separator.</summary>
public sealed record SiteRoot(string Here, string There);

/// <summary>What a site was found to be: the environment its owner's own shell gives a program there, their home, and the folders
/// both systems reach. The first root to hold a path names it.</summary>
public sealed record SiteReading(IReadOnlyDictionary<string, string> Environment, string Home, IReadOnlyList<SiteRoot> Roots)
{
    public StringComparison VariableNames { get; init; } = StringComparison.Ordinal;

    /// <summary>A command at this site that reads a loopback URL on stdin and requests it. Absent if unavailable.</summary>
    public string[]? LoopbackGet { get; init; }
}

public enum SiteFailure
{
    /// <summary>No such site is registered here.</summary>
    Missing,
    /// <summary>It is registered and could not be started or read.</summary>
    Unreadable,
}

public abstract record SiteResult
{
    SiteResult() { }

    public sealed record Read(SiteReading Reading) : SiteResult;

    public sealed record NotRead(SiteFailure Why, string Detail) : SiteResult;
}

/// <summary>The other systems of this machine. A start names one in <see cref="StartSpec.Site"/>.</summary>
public interface ISites
{
    /// <summary>What a person calls the system Daoris itself runs on.</summary>
    string Here { get; }

    /// <summary>The sites registered here, the one their owner made the default first. Listing starts none of them.</summary>
    IReadOnlyList<Site> List();

    /// <summary>Reads a site, which starts it where it is stopped. A reading is kept until somebody asks <paramref name="again"/>, as after a program
    /// was installed there, and a failed one is not kept. What an earlier Daoris left running there is ended first.</summary>
    Task<SiteResult> OpenAsync(string id, bool again, CancellationToken cancel);
}
