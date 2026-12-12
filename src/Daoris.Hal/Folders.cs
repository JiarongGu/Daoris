namespace Daoris.Hal;

/// <summary>Config is what the settings hold, State what Daoris keeps (never roams), Cache can be made again, Run lives only while Daoris runs.</summary>
public sealed record Folders(FilePath Config, FilePath State, FilePath Cache, FilePath Logs, FilePath Run)
{
    public static Folders Under(FilePath home) => new(home / "config", home / "state", home / "cache", home / "logs", home / "run");
}
