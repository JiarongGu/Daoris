using System.Collections.Frozen;
using System.Security.Cryptography;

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

/// <summary>A start's environment, beside the act and never in the record: the act's `env` names its variables, and that is what the gate reads; a sealed
/// value stands as its envelope under its variable, the act's `sealed` naming its label. The values are a frozen copy made with it, so the names the
/// service compares are the names it starts with. Disposing it disposes the envelopes.</summary>
public sealed class ProgramEnvironment(IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, Confidential>? sealedValues = null) : IDisposable
{
    public IReadOnlyDictionary<string, string> Values { get; } = values.ToFrozenDictionary(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, Confidential> Sealed { get; } =
        sealedValues?.ToFrozenDictionary(StringComparer.Ordinal) ?? FrozenDictionary<string, Confidential>.Empty;

    public void Dispose()
    {
        foreach (var envelope in Sealed.Values) envelope.Dispose();
    }
}

/// <summary>Bytes the record must never hold, beside an act or its answer, plain or sealed alike. It holds the array it is given, and disposing it zeroes
/// them.</summary>
public sealed class Confidential(byte[] bytes) : IDisposable
{
    public ReadOnlySpan<byte> Bytes => bytes;

    public void Dispose() => CryptographicOperations.ZeroMemory(bytes);
}
