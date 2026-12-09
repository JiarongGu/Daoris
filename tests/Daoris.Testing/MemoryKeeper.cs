using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A keeper in memory: one key of its own, made with it, or the answer a test sets instead (unavailable, refused,
/// not protected, another key). A replace of the key refused as found makes it a new key of its own.</summary>
public sealed class MemoryKeeper : IKeeper
{
    readonly List<string> setAside = [];
    Kept own = new Kept.Key(new SealKey(RandomNumberGenerator.GetBytes(Sealing.KeySize)), []);

    /// <summary>What it answers from now on; none for its own key.</summary>
    public Kept? Answer { get; set; }

    public ValueTask<Kept> KeyAsync(CancellationToken ct = default) => ValueTask.FromResult(Answer ?? own);

    public ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default)
    {
        if (Answer is Kept.Refused refused && refused.Found == found)
        {
            setAside.Add($"key.{found}.aside");
            (own, Answer) = (new Kept.Key(new SealKey(RandomNumberGenerator.GetBytes(Sealing.KeySize)), [.. setAside]), null);
        }
        return KeyAsync(ct);
    }
}
