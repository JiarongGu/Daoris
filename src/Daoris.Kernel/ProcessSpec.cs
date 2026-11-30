namespace Daoris.Kernel;

/// <summary>What to start. A null environment value removes the variable; with ClearInherited the environment is exactly the
/// non-null entries. A non-null Stdin is written and the input closed; null leaves the input open for the caller.</summary>
public sealed record ProcessSpec(string Program, IReadOnlyList<string> Arguments, string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment, bool ClearInherited, string? Stdin);

/// <summary>What a record file says about a held process, so a later host can tell a stray from a live one.</summary>
public sealed record ProcessRecord(int Pid, DateTimeOffset ProcessStart, string Owner, int OwnerPid, DateTimeOffset OwnerStart,
    DateTimeOffset RecordedAt, string Program);
