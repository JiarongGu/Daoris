namespace Daoris.Hal;

/// <summary>Daoris's own folders. Config holds what the owner sets; State what Daoris keeps, sealed values among them (it never
/// roams: a sealed value opens for this user, and on another machine only where the user's profile roams); Cache what can be made again; Logs; Run what lives only while
/// Daoris runs. Each system's implementation places them where that system expects; one home holds them all when set.</summary>
public sealed record Folders(FilePath Config, FilePath State, FilePath Cache, FilePath Logs, FilePath Run)
{
    /// <summary>All five under one home (the owner's `DAORIS_HOME`, or a test's folder).</summary>
    public static Folders Under(FilePath home) => new(home / "config", home / "state", home / "cache", home / "logs", home / "run");
}
