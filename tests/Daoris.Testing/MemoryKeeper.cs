using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A keeper in memory: one key of its own, made with it, or the answer a test sets instead (unavailable, not
/// protected, or another key, as one made after a loss).</summary>
public sealed class MemoryKeeper : IKeeper
{
    readonly Kept own = new Kept.Key(new SealKey(Guid.NewGuid(), RandomNumberGenerator.GetBytes(Sealing.KeySize)), null);

    /// <summary>What it answers from now on; none for its own key.</summary>
    public Kept? Answer { get; set; }

    public ValueTask<Kept> KeyAsync(CancellationToken ct = default) => ValueTask.FromResult(Answer ?? own);
}
