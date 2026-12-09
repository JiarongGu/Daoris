using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>A keeper in memory: one key of its own and its recovery code (<see cref="Code"/>), or the answer a test sets
/// instead (unavailable, refused, not protected, another key). Its code opens it again while it answers refused; a
/// replace of the key refused as found makes it a new key of its own.</summary>
public sealed class MemoryKeeper : IKeeper
{
    readonly List<string> setAside = [];
    Kept.Key own;

    public MemoryKeeper() => own = new Kept.Key(new SealKey(RandomNumberGenerator.GetBytes(Sealing.KeySize)), []) { RecoveryCodeId = IdOf(Code) };

    static string IdOf(string code) => Convert.ToHexStringLower(SHA256.HashData(RecoveryCode.Read(code)!), 0, 16);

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
        own = own with { RecoveryCodeId = IdOf(Code) };
        return ValueTask.FromResult<Kept>(own with { NewRecoveryCode = Code });
    }

    public ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default)
    {
        if (Answer is Kept.Refused refused && refused.Found == found)
        {
            setAside.Add($"keyring.{found}.aside");
            Code = RecoveryCode.New(out _);
            (own, Answer) = (new Kept.Key(new SealKey(RandomNumberGenerator.GetBytes(Sealing.KeySize)), [.. setAside]) { RecoveryCodeId = IdOf(Code) }, null);
        }
        return KeyAsync(ct);
    }
}
