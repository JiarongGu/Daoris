namespace Daoris.Kernel;

/// <summary>What to start. A null environment value removes the variable; with ClearInherited the environment is exactly the
/// non-null entries. A non-null Stdin is written and the input closed; null leaves the input open for the caller. A line it writes past MaxLine
/// characters, on either stream, ends that stream's read with an InvalidDataException.</summary>
public sealed record ProcessSpec(string Program, IReadOnlyList<string> Arguments, string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment, bool ClearInherited, string? Stdin)
{
    public int MaxLine { get; init; } = int.MaxValue;
}

/// <summary>What a record file says about a held process, so a later host can tell a stray from a live one.</summary>
public sealed record ProcessRecord(int Pid, DateTimeOffset ProcessStart, string Owner, int OwnerPid, DateTimeOffset OwnerStart,
    DateTimeOffset RecordedAt, string Program);
