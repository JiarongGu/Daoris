using System.Security.Cryptography;
using System.Text;

namespace Daoris.Hal;

/// <summary>A key the system keeps for Daoris: its 32 bytes, which no layer above reads, and its id, written in every value
/// sealed with it: the first 16 bytes of the key's SHA-256, so a key and its id cannot part.</summary>
public sealed class SealKey
{
    public SealKey(byte[] bytes)
    {
        if (bytes.Length != Sealing.KeySize) throw new ArgumentException($"a key is {Sealing.KeySize} bytes, not {bytes.Length}", nameof(bytes));
        Bytes = [.. bytes];   // its own copy: a keeper may clear what it gave
        Id = new Guid(SHA256.HashData(Bytes).AsSpan(0, 16));
    }

    public Guid Id { get; }

    internal byte[] Bytes { get; }
}

/// <summary>What a keeper answers.</summary>
public abstract record Kept
{
    Kept() { }

    /// <summary>The key, and where each keyring the owner replaced was set aside, for the owner to restore (on Windows, once
    /// the old password is back or the domain in reach) or remove: named on every answer until it is removed.
    /// <see cref="RecoveryCodeId"/> names the recovery code the keyring holds now (none where it holds none): the layer
    /// above keeps which id the owner confirmed, and where the id is another, or none, asks for a new code, so a code that
    /// never reached the owner (made by a seal, by another process, before a crash) is met. <see cref="NewRecoveryCode"/>
    /// is the code made with this answer, given this once, and never printed.</summary>
    public sealed record Key(SealKey Value, IReadOnlyList<string> SetAside) : Kept
    {
        public string? RecoveryCodeId { get; init; }

        public string? NewRecoveryCode { get; init; }

        protected override bool PrintMembers(StringBuilder builder)
        {
            builder.Append($"Value = {Value.Id}, SetAside = [{string.Join(", ", SetAside)}], RecoveryCodeId = {RecoveryCodeId}");
            if (NewRecoveryCode is not null) builder.Append(", NewRecoveryCode = (given)");
            return true;
        }
    }

    /// <summary>The system holds a key it will not open now, or one damaged: nothing moves and nothing is made. The owner's
    /// recovery code opens it (<see cref="IKeeper.RecoverAsync"/>); it may open again by itself (a domain back in reach, the
    /// old password restored); or, every way lost, the owner starts over (<see cref="IKeeper.ReplaceAsync"/>). <paramref name="Damaged"/>: waiting will not help. <paramref name="Found"/>
    /// is the keeper's name for exactly the bytes refused (the first 16 bytes of their SHA-256, as lowercase hex), so a
    /// replace takes those and no other; the layer above shows it, records the owner's consent with it, and
    /// tells a fault once for it.</summary>
    public sealed record Refused(bool Damaged, string Found, string Why, IReadOnlyList<string> SetAside) : Kept;

    /// <summary>The system cannot give the key now (its file held, out of reach, or written by a later build): it is asked
    /// again next time.</summary>
    public sealed record Unavailable(string Why) : Kept;

    /// <summary>This system keeps no key for Daoris, so nothing is sealed: there is no key of Daoris's own to fall back to.</summary>
    public sealed record NotProtected(string Why) : Kept;
}

/// <summary>The keeper of the sealing key (<see cref="Keeper"/> on every system), two ways at once in one keyring
/// (<see cref="Keyring"/>), either of which opens it: the system's protection for this user (DPAPI on Windows, the Keychain on macOS, the Secret Service on Linux), which
/// opens it unattended, and a recovery code the owner keeps on paper (<see cref="RecoveryCode"/>), so the system's
/// protection is never the only way. Any program of the user may ask the system for the key, and with it every value:
/// the boundary every system's protection has.</summary>
public interface IKeeper
{
    /// <summary>The key, its keyring made the first time it is asked for with both ways and its recovery code given once:
    /// two asking at once, in one process or in two, get the same one, and no key is given before it is kept. Asking never
    /// changes a keyring that is there: one the system will not open is refused and left as it is.</summary>
    ValueTask<Kept> KeyAsync(CancellationToken ct = default);

    /// <summary>The owner's recovery code opens the key the system refuses, and the system's way is made again, so the system
    /// opens it by itself from then on; no value is sealed again. Where the system cannot make its way again in this logon,
    /// the key opens for this keeper's life all the same. A code that opens nothing changes nothing and is never told back;
    /// where no keyring is, none is made; where the key opens already, it is given, the code untried.</summary>
    ValueTask<Kept> RecoverAsync(string code, CancellationToken ct = default);

    /// <summary>A new recovery code in the old one's place, given once (the paper lost, a code that never reached the owner,
    /// or the code out of the drawer after a recovery); the old one opens this keyring no more, though a copy of the keyring
    /// made before still opens with it. Only while the system's way opens the key: where it opens only by the code just
    /// given, the code in hand stays the way, and the answer is unavailable.</summary>
    ValueTask<Kept> NewRecoveryCodeAsync(CancellationToken ct = default);

    /// <summary>The owner's act of starting over, every way lost: a copy of the keyring refused as <paramref name="found"/>
    /// is set aside whole, and a new one, with a new recovery code, written in its place. Only those bytes are copied, and
    /// only while the keeper's last look still finds them refused (that look is the decision: a key that opens again an
    /// instant after goes aside as the owner chose, whole); no copy set aside is overwritten, and nothing is deleted;
    /// keepers replacing at once make one new key. Where the key is no longer the one found (another replaced it, it opens
    /// again, it changed), nothing changes and the answer is what is there now. A replace cut short before its new
    /// keyring lands (a cancel, a crash) leaves the refused one in place, perhaps a copy aside, and the next replace writes
    /// its own; once the new keyring lands the replace is done, and a code that did not reach the owner then is met as any
    /// such code is (<see cref="Kept.Key.RecoveryCodeId"/>).</summary>
    ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default);
}

/// <summary>A sealing: the value, Daoris's envelope; or why nothing could be sealed.</summary>
public abstract record SealResult
{
    SealResult() { }

    public sealed record Sealed(byte[] Value) : SealResult;

    public sealed record Unavailable(string Why) : SealResult;

    public sealed record NotProtected(string Why) : SealResult;
}

/// <summary>An opening, each outcome a different act above. Opened: the value. NotOurs: sealed elsewhere (another machine,
/// another user, a key set aside, a version this build does not read) or not sealed at all: nothing is broken, the value
/// is entered again. Damaged: Daoris's envelope, altered, cut short, or opened for another purpose (its tag cannot say
/// which): entered again, and a fault. Unavailable: the key cannot be had now: wait, ask nothing, overwrite nothing.</summary>
public abstract record OpenResult
{
    OpenResult() { }

    public sealed record Opened(byte[] Value) : OpenResult;

    public sealed record NotOurs(string Why) : OpenResult;

    public sealed record Damaged(string Why) : OpenResult;

    public sealed record Unavailable(string Why) : OpenResult;
}

/// <summary>Seals small values (a token, a key the owner pastes) to this user on this machine, in one envelope on every
/// system, the system keeping only the key (<see cref="IKeeper"/>), as Chromium's os_crypt does: a mark, a version, the
/// key's id, a random nonce, and the value in AES-256-GCM with its tag; the version, the key's id and the purpose are bound
/// in, so a value opens only for the purpose it was sealed for. It holds no key: each sealing and opening asks the keeper,
/// so a key replaced in another run is followed at once, and while the key is refused nothing is sealed or opened. Random
/// nonces are safe for about 2^32 values a key. Who may open a value is the layers' above.</summary>
public sealed class Sealing(IKeeper keeper)
{
    public const int KeySize = 32;
    const byte Version = 1;
    const int Mark = 4, IdAt = Mark + 1, NonceAt = IdAt + 16, ValueAt = NonceAt + 12, TagSize = 16, Overhead = ValueAt + TagSize;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x5E, 0xA1];

    static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>A purpose that is not whole text (half a surrogate pair) is refused: as UTF-8 it would read as another.</summary>
    public async ValueTask<SealResult> SealAsync(ReadOnlyMemory<byte> plain, string purpose, CancellationToken ct = default)
    {
        var bound = Strict.GetBytes(purpose);
        return await keeper.KeyAsync(ct) switch
        {
            Kept.Key key => new SealResult.Sealed(Seal(key.Value, plain.Span, bound)),
            Kept.Refused r => new SealResult.Unavailable(r.Why),
            Kept.NotProtected n => new SealResult.NotProtected(n.Why),
            var other => new SealResult.Unavailable(((Kept.Unavailable)other).Why),
        };
    }

    /// <summary>What it reads, in order: Daoris's mark, or it is not ours; then a version this build reads, or not ours; then
    /// the whole head and tag, or damaged; then the key, its id the value's, or not ours; then the tag, or damaged. A purpose
    /// is refused as a sealing refuses it.</summary>
    public async ValueTask<OpenResult> OpenAsync(ReadOnlyMemory<byte> value, string purpose, CancellationToken ct = default)
    {
        var bound = Strict.GetBytes(purpose);
        if (value.Length < Mark || !value.Span[..Mark].SequenceEqual(Marked)) return new OpenResult.NotOurs("not a value Daoris sealed");
        if (value.Length == Mark) return new OpenResult.Damaged("cut short after its mark");
        if (value.Span[Mark] != Version) return new OpenResult.NotOurs($"sealed in version {value.Span[Mark]}, which this build does not read");
        if (value.Length < Overhead) return new OpenResult.Damaged($"cut short at {value.Length} bytes");
        return await keeper.KeyAsync(ct) switch
        {
            Kept.Key key => Open(key.Value, value.Span, bound),
            Kept.Refused r => new OpenResult.Unavailable(r.Why),
            Kept.NotProtected => new OpenResult.NotOurs("no key is kept on this system"),
            var other => new OpenResult.Unavailable(((Kept.Unavailable)other).Why),
        };
    }

    /// <summary>How secrets are kept now, for the layer above to tell the owner (as Orca tells how its secrets are sealed):
    /// the keeper's answer.</summary>
    public ValueTask<Kept> StateAsync(CancellationToken ct = default) => keeper.KeyAsync(ct);

    /// <summary>The owner's act of starting over with a new key, the one refused as <paramref name="found"/> set aside
    /// (<see cref="IKeeper.ReplaceAsync"/>): the values sealed with it read as not ours from then on.</summary>
    public ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default) => keeper.ReplaceAsync(found, ct);

    /// <summary>The owner's recovery code, given to the keeper (<see cref="IKeeper.RecoverAsync"/>).</summary>
    public ValueTask<Kept> RecoverAsync(string code, CancellationToken ct = default) => keeper.RecoverAsync(code, ct);

    /// <summary>A new recovery code from the keeper (<see cref="IKeeper.NewRecoveryCodeAsync"/>).</summary>
    public ValueTask<Kept> NewRecoveryCodeAsync(CancellationToken ct = default) => keeper.NewRecoveryCodeAsync(ct);

    static byte[] Seal(SealKey key, ReadOnlySpan<byte> plain, byte[] purpose)
    {
        var value = new byte[Overhead + plain.Length];
        Marked.CopyTo(value);
        value[Mark] = Version;
        key.Id.TryWriteBytes(value.AsSpan(IdAt..NonceAt));
        RandomNumberGenerator.Fill(value.AsSpan(NonceAt..ValueAt));
        using var aes = new AesGcm(key.Bytes, TagSize);
        aes.Encrypt(value.AsSpan(NonceAt..ValueAt), plain, value.AsSpan(ValueAt, plain.Length), value.AsSpan(^TagSize), Bound(value, purpose));
        return value;
    }

    static OpenResult Open(SealKey key, ReadOnlySpan<byte> value, byte[] purpose)
    {
        if (new Guid(value[IdAt..NonceAt]) != key.Id) return new OpenResult.NotOurs("sealed with a key this machine does not hold: another machine's or user's, or one set aside");
        var plain = new byte[value.Length - Overhead];
        using var aes = new AesGcm(key.Bytes, TagSize);
        try { aes.Decrypt(value[NonceAt..ValueAt], value[ValueAt..^TagSize], value[^TagSize..], plain, Bound(value, purpose)); }
        catch (AuthenticationTagMismatchException) { return new OpenResult.Damaged("altered, or opened for another purpose than it was sealed for"); }
        return new OpenResult.Opened(plain);
    }

    /// <summary>What the tag binds beside the value: its version and key id, then the purpose, last so it needs no length.</summary>
    static byte[] Bound(ReadOnlySpan<byte> value, byte[] purpose) => [.. value[Mark..NonceAt], .. purpose];
}
