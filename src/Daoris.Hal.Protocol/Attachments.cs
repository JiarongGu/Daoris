using System.Collections.Frozen;

namespace Daoris.Hal.Protocol;

/// <summary>A program's three streams, beside a start's reply and never in the record: bytes flow straight between its caller and the program. Disposing
/// them lets the program go: the Hal service disposes its tree, once, which ends it where it still runs.</summary>
public sealed class ProgramStreams(Stream input, Stream output, Stream error, Action release) : IDisposable
{
    int released;

    public Stream Input => input;
    public Stream Output => output;
    public Stream Error => error;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) release();
    }
}

/// <summary>A start's environment, beside the act and never in the record: the act's `env` names its variables, and that is what the gate reads. The values
/// are a frozen copy made with it, so the names the service compares are the names it starts with.</summary>
public sealed class ProgramEnvironment(IReadOnlyDictionary<string, string> values) : IDisposable
{
    public IReadOnlyDictionary<string, string> Values { get; } = values.ToFrozenDictionary(StringComparer.Ordinal);

    public void Dispose() { }
}
