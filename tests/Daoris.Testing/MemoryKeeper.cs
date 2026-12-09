using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A keeper in memory: one key of its own and its recovery code (<see cref="Code"/>), or the answer a test sets
/// instead (unavailable, refused, not protected, another key). Its code opens it again while it answers refused; a
/// replace of the key refused as found makes it a new key of its own.</summary>
public sealed class MemoryKeeper : IKeeper
{
    readonly List<string> setAside = [];
    Kept own = new Kept.Key(new SealKey(RandomNumberGenerator.GetBytes(Sealing.KeySize)), []);

    /// <summary>What it answers from now on; none for its own key.</summary>
    public Kept? Answer { get; set; }

    /// <summary>Its recovery code now.</summary>
    public string Code { get; private set; } = RecoveryCode.New(out _);

    public ValueTask<Kept> KeyAsync(CancellationToken ct = default) => ValueTask.FromResult(Answer ?? own);

    public ValueTask<Kept> RecoverAsync(string code, CancellationToken ct = default)
    {
        if (Answer is Kept.Refused && RecoveryCode.Read(code) is { } given && given.AsSpan().SequenceEqual(RecoveryCode.Read(Code)))
            Answer = null;
        return KeyAsync(ct);
    }

    public ValueTask<Kept> NewRecoveryCodeAsync(CancellationToken ct = default)
    {
        if (Answer is not null) return KeyAsync(ct);
        Code = RecoveryCode.New(out _);
        return ValueTask.FromResult<Kept>(((Kept.Key)own) with { NewRecoveryCode = Code });
    }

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
