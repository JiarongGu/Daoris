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
        (Id, Bytes) = (new Guid(SHA256.HashData(bytes).AsSpan(0, 16)), bytes);
    }

    public Guid Id { get; }

    internal byte[] Bytes { get; }
}

/// <summary>What a keeper answers.</summary>
public abstract record Kept
{
    Kept() { }

    /// <summary>The key, and where each key the owner replaced was set aside, for the owner to restore (on Windows, once the
    /// old password is back or the domain in reach) or remove: named on every answer until it is removed.</summary>
    public sealed record Key(SealKey Value, IReadOnlyList<string> SetAside) : Kept;

    /// <summary>The system holds a key it will not open now, or one damaged: nothing moves and nothing is made, so it may open
    /// again (a domain back in reach, the old password restored) until the owner chooses to replace it
    /// (<see cref="IKeeper.ReplaceAsync"/>). <paramref name="Damaged"/>: waiting will not help. <paramref name="Found"/>
    /// names exactly the bytes refused, so a replace takes those and no other; the layer above shows it, records the
    /// owner's consent with it, and tells a fault once for it.</summary>
    public sealed record Refused(bool Damaged, string Found, string Why, IReadOnlyList<string> SetAside) : Kept;

    /// <summary>The system cannot give the key now (its file held, out of reach, or written by a later build): nothing was
    /// made, nothing moved, and it is asked again next time.</summary>
    public sealed record Unavailable(string Why) : Kept;

    /// <summary>This system keeps no key for Daoris, so nothing is sealed: there is no key of Daoris's own to fall back to.</summary>
    public sealed record NotProtected(string Why) : Kept;
}

/// <summary>The system's keeper of the sealing key: DPAPI on Windows, the Keychain on macOS, the Secret Service on Linux.
/// It holds the key for this user on this machine, as each system holds a secret of its user's; any program of the user
/// may open it, and with it every value, which is the boundary every keeper of these has.</summary>
public interface IKeeper
{
    /// <summary>The key, made the first time it is asked for: two asking at once, in one process or in two, get the same one,
    /// and no key is given before it is kept. Asking never changes a key that is there: one the system will not open is
    /// refused and left as it is.</summary>
    ValueTask<Kept> KeyAsync(CancellationToken ct = default);

    /// <summary>The owner's act: the key refused as <paramref name="found"/> is set aside whole and a new one made. Only those
    /// bytes move, and never once they open; nothing is overwritten or deleted; keepers replacing at once make one new key.
    /// Where the key is no longer the one found (another replaced it, it opens again, it changed), nothing moves and the
    /// answer is what is there now.</summary>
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
/// in, so a value opens only for the purpose it was sealed for. A key, once given, is held for the process's life. Random
/// nonces are safe for about 2^32 values a key. Who may open a value is the layers' above.</summary>
public sealed class Sealing(IKeeper keeper)
{
    public const int KeySize = 32;
    const byte Version = 1;
    const int Mark = 4, IdAt = Mark + 1, NonceAt = IdAt + 16, ValueAt = NonceAt + 12, TagSize = 16, Overhead = ValueAt + TagSize;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x5E, 0xA1];

    static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    SealKey? held;

    /// <summary>A purpose that is not whole text (half a surrogate pair) is refused: as UTF-8 it would read as another.</summary>
    public async ValueTask<SealResult> SealAsync(ReadOnlyMemory<byte> plain, string purpose, CancellationToken ct = default)
    {
        var bound = Strict.GetBytes(purpose);
        return await Key(ct) switch
        {
            Kept.Unavailable u => new SealResult.Unavailable(u.Why),
            Kept.NotProtected n => new SealResult.NotProtected(n.Why),
            var kept => new SealResult.Sealed(Seal(((Kept.Key)kept).Value, plain.Span, bound)),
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
        return await Key(ct) switch
        {
            Kept.Unavailable u => new OpenResult.Unavailable(u.Why),
            Kept.NotProtected => new OpenResult.NotOurs("no key is kept on this system"),
            var kept => Open(((Kept.Key)kept).Value, value.Span, bound),
        };
    }

    /// <summary>How secrets are kept now, for the layer above to tell the owner (as Orca tells how its secrets are sealed):
    /// the keeper's answer on each ask. The first key it gives is held for sealing and opening, whatever it answers after.</summary>
    public async ValueTask<Kept> StateAsync(CancellationToken ct = default)
    {
        var answer = await keeper.KeyAsync(ct);
        if (answer is Kept.Key given) held ??= given.Value;
        return answer;
    }

    /// <summary>The owner's act of starting over with a new key, the one refused as <paramref name="found"/> set aside
    /// (<see cref="IKeeper.ReplaceAsync"/>): the values sealed with it read as not ours from then on.</summary>
    public ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default) => keeper.ReplaceAsync(found, ct);

    async ValueTask<Kept> Key(CancellationToken ct) => held is { } key ? new Kept.Key(key, []) : await StateAsync(ct);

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
