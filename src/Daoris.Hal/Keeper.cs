using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Daoris.Hal;

/// <summary>What a system gives the keyring's system slot (<see cref="Keeper"/>): a few bytes sealed for this user on this
/// machine, and opened again unattended (DPAPI on Windows, the Keychain on macOS, the Secret Service on Linux).</summary>
public interface ISystemSlot
{
    /// <summary>The bytes sealed for this user; none, with why, where the system will not seal now.</summary>
    byte[]? Seal(byte[] plain, out string why);

    /// <summary>The bytes opened; none, with why, where the system will not open them: <paramref name="damaged"/> where
    /// waiting will not help (the bytes altered or cut), not where they may open yet (another user's, another machine's, a
    /// password reset, a domain out of reach).</summary>
    byte[]? Open(byte[] blob, out bool damaged, out string why);
}

/// <summary>The keeper of every system (<see cref="IKeeper"/>), over the system's files and its system slot, as
/// <see cref="Group"/> stands on the place a system gives it: the keyring (<see cref="Keyring"/>) in one file, `keyring`, in
/// the folder the layer above gives, which must be this machine's and never roam. The first keyring is made with both
/// ways, its system slot opened again to the same key before it is kept (so a logon whose protection cannot work makes
/// nothing), by a whole write that lands only where nothing is. A keyring the system will not open, or one not whole, is
/// refused and left as it is: a refusal is no proof of loss (a domain user off the network opens it again once the domain
/// is in reach; design 56's `fable-seal-2.md`). A change of the keyring (the first making, the system slot made again
/// after a recovery, a new code, starting over) takes its turn at `keyring.lock` (<see cref="IFiles.HoldAsync"/>), so no
/// two changes cross; reading takes no turn, as a whole write shows a reader the old file or the new. Starting over writes
/// a copy of exactly the bytes it read and found refused to `keyring.{their hash}.aside`, or with a suffix where anything
/// holds that name, then writes the new keyring in their place: the keyring is the refused one or the new one at every
/// moment, the copy is always one this replace wrote (never an entry there taken for one: a link may show the keyring
/// itself), and every answer names what was set aside until the owner removes it (design 56's `fable-keeper-3.md`). The
/// key last opened is trusted while the file holds the bytes it came from, so an ask is one small read and a listing of
/// the folder, with no call to the system.</summary>
public sealed class Keeper(IFiles files, FilePath folder, ISystemSlot system) : IKeeper
{
    const int Hashed = 16, Names = 100;
    static readonly Regex SetAsideName = new(@"^keyring\.[0-9a-f]{32}(\.[1-9][0-9]*)?\.aside$", RegexOptions.CultureInvariant);

    Known? known;

    /// <summary>The key last opened, the keyring's bytes it came from, and the key's own bytes for a slot made again.</summary>
    sealed record Known(byte[] Held, byte[] Raw, SealKey Key);

    /// <summary>A keyring read: what it answers, and where it opened, the keyring and its key's bytes.</summary>
    sealed record Opened(Kept Answer, Keyring? Ring, byte[]? Raw);

    /// <summary>A new key, its keyring of both ways, and the recovery code given once.</summary>
    sealed record Made(byte[] Key, Keyring Ring, string Code);

    FilePath Ring => folder / "keyring";

    public async ValueTask<Kept> KeyAsync(CancellationToken ct = default)
    {
        try
        {
            if (await files.ReadAsync(Ring, ct) is { } held) return (await Open(held)).Answer;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{Ring}': {e.Message}"); }
        return await Changing(() => Current(ct), ct);   // none yet: it is made in its turn, so no change finds it half made
    }

    public async ValueTask<Kept> RecoverAsync(string code, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        return await Changing(async () =>
        {
            if (await files.ReadAsync(Ring, ct) is not { } held) return new Kept.Unavailable($"'{Ring}' is not there: there is no key to recover");
            var now = await Open(held);
            if (now.Answer is not Kept.Refused refused) return now.Answer;   // it opens, or is a later build's: nothing to recover
            if (now.Ring is not { } ring) return refused with { Why = $"'{Ring}' is not a whole keyring: no code opens it" };
            if (RecoveryCode.Read(code) is not { } secret) return refused with { Why = "the code given is no recovery code: a character is mistyped or left out" };
            var key = ring.Find(SlotKind.Recovery)?.OpenRecovery(ring.KeyId, secret);
            CryptographicOperations.ZeroMemory(secret);
            if (key is null) return refused with { Why = $"'{Ring}': the recovery code given does not open it" };
            try
            {
                // Where the system cannot make its way again now, the key opens for this keeper's life all the same.
                if (Protected(key, out _) is not { } blob) return await Keep(Of(held, key), ring, null);
                return await Write(ring.With(new KeySlot(SlotKind.System, blob)), key, null, ct);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }, ct);
    }

    public async ValueTask<Kept> NewRecoveryCodeAsync(CancellationToken ct = default) => await Changing(async () =>
    {
        if (await files.ReadAsync(Ring, ct) is not { } held) return await Current(ct);   // made now, with its code
        var now = await Open(held);
        if (now.Raw is not { } raw || now.Ring is not { } ring) return now.Answer;
        // The code in hand stays while the system's way does not open by itself to this very key (a key held only since a
        // recovery): a new code then would be the only way, and lost with this process if it never reached the owner.
        if (!SystemOpens(ring, raw))
            return new Kept.Unavailable($"'{Ring}': a new code waits until the system's way opens to the key again, the code in hand being the only way now");
        var code = RecoveryCode.New(out var secret);
        var slot = KeySlot.Recovery(raw, secret);
        CryptographicOperations.ZeroMemory(secret);
        return await Write(ring.With(slot), raw, code, ct);
    }, ct);

    public async ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default) => await Changing(async () =>
    {
        if (await files.ReadAsync(Ring, ct) is not { } held || Hash(held) != found) return await Current(ct);   // not the one shown
        var now = await Open(held);
        if (now.Answer is not Kept.Refused) return now.Answer;   // it opens again, or is a later build's: nothing changes
        if (Make(out var why) is not { } made) return why!;   // a new key that opens in this logon, before anything is copied
        try
        {
            await CopyAside(held, found, ct);
            return await Write(made.Ring, made.Key, made.Code, ct);
        }
        finally { CryptographicOperations.ZeroMemory(made.Key); }
    }, ct);

    /// <summary>A change of the keyring, holding its turn for the change's length.</summary>
    async ValueTask<Kept> Changing(Func<Task<Kept>> change, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await files.CreateFolderAsync(folder);
            using (await files.HoldAsync(folder / "keyring.lock", ct)) return await change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{Ring}': {e.Message}"); }
    }

    /// <summary>The keyring now, in a turn already held: what it answers, or, where none is, a new one with its code.</summary>
    async Task<Kept> Current(CancellationToken ct)
    {
        if (await files.ReadAsync(Ring, ct) is { } held) return (await Open(held)).Answer;
        if (Make(out var why) is not { } made) return why!;
        try
        {
            var bytes = made.Ring.ToBytes();
            if (await files.CreateWholeAsync(Ring, bytes, ct)) return await Keep(Of(bytes, made.Key), made.Ring, made.Code);
            return await files.ReadAsync(Ring, ct) is { } there ? (await Open(there)).Answer   // one put there by hand meanwhile
                : new Kept.Unavailable($"'{Ring}' came and went as it was made");
        }
        finally { CryptographicOperations.ZeroMemory(made.Key); }
    }

    /// <summary>What a keyring file answers: the key, by its system slot; a later build's keyring, unavailable; or refused,
    /// damaged where waiting will not help.</summary>
    async ValueTask<Opened> Open(byte[] held)
    {
        var shape = Keyring.Read(held, out var read);
        var ring = shape == KeyringShape.Whole ? read : null;
        if (known is { } k && k.Held.AsSpan().SequenceEqual(held)) return new(new Kept.Key(k.Key, await Aside()) { RecoveryCodeId = CodeId(ring) }, ring, k.Raw);
        if (shape == KeyringShape.Later) return new(new Kept.Unavailable($"'{Ring}' is a keyring of a later build, and is left as it is"), null, null);
        var (damaged, why) = (true, "it is not a whole keyring");
        if (ring?.Find(SlotKind.System) is { } slot)
        {
            if (system.Open(slot.Data, out damaged, out var refusal) is { } opened)
            {
                try
                {
                    if (opened.Length == Sealing.KeySize && new SealKey(opened).Id == ring.KeyId)
                    {
                        var now = Of(held, opened);   // its own, as another ask on this keeper may change what is known meanwhile
                        return new(await Keep(now, ring, null), ring, now.Raw);
                    }
                }
                finally { CryptographicOperations.ZeroMemory(opened); }
                (damaged, why) = (true, "its system slot opens to another key");
            }
            else why = $"the system will not open it ({refusal})";
        }
        else if (ring is not null) why = "it holds no way this system opens";
        return new(new Kept.Refused(damaged, Hash(held), $"'{Ring}': {why}", await Aside()), ring, null);
    }

    /// <summary>Whether the keyring's system slot opens, now, to this very key.</summary>
    bool SystemOpens(Keyring ring, byte[] raw)
    {
        if (ring.Find(SlotKind.System) is not { } slot || system.Open(slot.Data, out _, out _) is not { } opened) return false;
        var same = opened.AsSpan().SequenceEqual(raw);
        CryptographicOperations.ZeroMemory(opened);
        return same;
    }

    /// <summary>The refused bytes written whole beside the keyring, at the first name where nothing is: anything at a name,
    /// of any kind, is passed over, the create that lands only where nothing is deciding (a link pointing nowhere is no
    /// entry to a look, yet takes the name).</summary>
    async Task CopyAside(byte[] held, string found, CancellationToken ct)
    {
        for (var n = 0; n < Names; n++)
        {
            var name = folder / (n == 0 ? $"keyring.{found}.aside" : $"keyring.{found}.{n}.aside");
            if (await files.StatAsync(name) is null && await files.CreateWholeAsync(name, held, ct)) return;
        }
        throw new IOException($"'{folder}' holds no free name for a copy of '{Ring}' among {Names}");
    }

    /// <summary>The keyring changed, written whole in the old one's place, its key known from then on.</summary>
    async Task<Kept> Write(Keyring ring, byte[] raw, string? code, CancellationToken ct)
    {
        var bytes = ring.ToBytes();
        await files.WriteWholeAsync(Ring, bytes, ct);
        return await Keep(Of(bytes, raw), ring, code);
    }

    /// <summary>The key, its own copy of the raw bytes, and the keyring's bytes it came from.</summary>
    static Known Of(byte[] held, byte[] raw) => new(held, [.. raw], new SealKey(raw));

    /// <summary>The key known from now on, and the answer that gives it.</summary>
    async Task<Kept> Keep(Known now, Keyring ring, string? code)
    {
        known = now;
        return new Kept.Key(now.Key, await Aside()) { RecoveryCodeId = CodeId(ring), NewRecoveryCode = code };
    }

    /// <summary>A new key, its keyring of a system slot (opened again to the same key) and a recovery slot, and the code; or
    /// why there is none.</summary>
    Made? Make(out Kept.Unavailable? why)
    {
        var key = RandomNumberGenerator.GetBytes(Sealing.KeySize);
        if (Protected(key, out why) is not { } blob)
        {
            CryptographicOperations.ZeroMemory(key);
            return null;
        }
        var code = RecoveryCode.New(out var secret);
        var ring = new Keyring(new SealKey(key).Id, [new KeySlot(SlotKind.System, blob), KeySlot.Recovery(key, secret)]);
        CryptographicOperations.ZeroMemory(secret);
        return new(key, ring, code);
    }

    /// <summary>The key sealed by the system's slot, opened again to the same key; or why not.</summary>
    byte[]? Protected(byte[] key, out Kept.Unavailable? why)
    {
        var blob = system.Seal(key, out var refusal);
        var again = blob is null ? null : system.Open(blob, out _, out refusal);
        var same = again is not null && again.AsSpan().SequenceEqual(key);
        if (again is not null) CryptographicOperations.ZeroMemory(again);
        why = same ? null : new(blob is null ? $"the system will not seal a key now ({refusal})"
            : again is null ? $"the system will not open a key it has just sealed ({refusal})" : "the system opened a key it had just sealed to another");
        return same ? blob : null;
    }

    /// <summary>What the owner is shown of a keyring file, and what starting over takes: the first 16 bytes of its SHA-256.</summary>
    static string Hash(byte[] held) => Convert.ToHexStringLower(SHA256.HashData(held), 0, Hashed);

    /// <summary>The id of the recovery code a keyring holds: the first 16 bytes of its slot's SHA-256; none without one.</summary>
    static string? CodeId(Keyring? ring) => ring?.Find(SlotKind.Recovery) is { } slot ? Hash(slot.Data) : null;

    /// <summary>The keyrings set aside in the folder, by name; none where it may not be listed, which hides nothing of the key.</summary>
    async ValueTask<IReadOnlyList<string>> Aside()
    {
        var aside = new List<string>();
        try
        {
            await foreach (var entry in files.ListAsync(folder))
                if (entry.Kind == EntryKind.File && SetAsideName.IsMatch(entry.Path.Name)) aside.Add(entry.Path.Text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        aside.Sort(StringComparer.Ordinal);
        return aside;
    }
}
