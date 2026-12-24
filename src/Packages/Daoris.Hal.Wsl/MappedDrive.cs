namespace Daoris.Hal.Wsl;

/// <summary>A drive letter that stands for a folder of a network, as Windows keeps it: `Z:` for `//server/share`. Both are written without a last
/// separator. A distribution can have mounted either name, and a share can be the distribution's own files.</summary>
public sealed record MappedDrive(string Letter, string Share);
