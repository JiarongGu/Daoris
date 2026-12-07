using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>What a stored sign-in holds, by its shape alone: whether each token is there and when the access token expires. No token's value is
/// ever made into a string, kept, logged or shown. Both tokens empty is what the agent writes when a refresh of a single-use token is refused,
/// though the sign-in was good: the file reads as cleared.</summary>
internal readonly record struct SignInShape(bool Access, bool Refresh, DateTimeOffset? Expires, DateTimeOffset? RefreshExpires = null)
{
    /// <summary>A login that cannot be renewed, by Claude Code's own test: the access token has lapsed and there is no refresh token, or its own expiry has passed. (A file with both tokens empty is
    /// not this: it is what a refused single-use refresh leaves, and the sign-in may be good.)</summary>
    public bool Dead(DateTimeOffset now) => !Cleared && Expires is { } at && at <= now && (!Refresh || RefreshExpires <= now);

    public bool Cleared => !Access && !Refresh;
    public bool Expiring(DateTimeOffset now, TimeSpan margin) => Expires is { } at && at - margin <= now;
}

/// <summary>An account's stored sign-in file (Claude's `.credentials.json`: `claudeAiOauth` with `accessToken`, `refreshToken` and `expiresAt` in
/// milliseconds), read for its shape and put back byte for byte, and only over a file that still reads cleared.</summary>
internal static class StoredSignIn
{
    // The temporary copy of a put, beside the file: a start sweeps what a killed put left (the bytes in it are a credential).
    const string Kept = ".daoris-kept.";

    // One put or sweep at a time in this process, so a sweep never removes the copy a put is about to move.
    static readonly object Writing = new();

    /// <summary>The shape of the file, or null where there is none or it does not read: that says nothing, neither signed in nor cleared.</summary>
    public static SignInShape? Read(string folder, string file)
    {
        byte[]? bytes = null;
        try
        {
            bytes = Bytes(Path.Combine(folder, file));
            return Shape(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        finally { if (bytes is not null) CryptographicOperations.ZeroMemory(bytes); }
    }

    // The shape of one buffer; null where it does not parse.
    static SignInShape? Shape(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes.AsMemory());
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("claudeAiOauth", out var oauth)
                || oauth.ValueKind != JsonValueKind.Object) return new SignInShape(false, false, null);
            DateTimeOffset? expires = oauth.TryGetProperty("expiresAt", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var ms) && ms > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
            // Milliseconds, but a value that would read as before 2001 in them is taken as seconds, so a seconds value never makes a live login dead.
            DateTimeOffset? refreshExpires = oauth.TryGetProperty("refreshTokenExpiresAt", out var rat) && rat.ValueKind == JsonValueKind.Number && rat.TryGetInt64(out var rms) && rms > 0
                ? (rms < 978307200000 ? DateTimeOffset.FromUnixTimeSeconds(rms) : DateTimeOffset.FromUnixTimeMilliseconds(rms)) : null;
            return new SignInShape(There(oauth, "accessToken"), There(oauth, "refreshToken"), expires, refreshExpires);
        }
        catch (Exception e) when (e is JsonException or ArgumentOutOfRangeException) { return null; }
    }

    // Presence judged against the JSON's own bytes: the value is never decoded.
    static bool There(JsonElement oauth, string name) => oauth.TryGetProperty(name, out var token) && token.ValueKind == JsonValueKind.String && !token.ValueEquals(""u8);

    // Opened sharing delete too, so a read never fails the agent's rename over the file.
    static byte[] Bytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The file's bytes where it holds tokens, to put back, parsed and kept from one read; the caller clears them after (<see cref="Put"/> does
    /// not). It is also the start of a read, where a copy a killed put left beside the file is removed.</summary>
    public static byte[]? Held(string folder, string file)
    {
        Sweep(folder, file);
        byte[]? bytes = null;
        try
        {
            bytes = Bytes(Path.Combine(folder, file));
            if (Shape(bytes) is { Cleared: false }) return bytes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
        return null;
    }

    static void Sweep(string folder, string file)
    {
        lock (Writing)
        {
            try
            {
                foreach (var left in Directory.GetFiles(folder, file + Kept + "*"))
                    try { File.Delete(left); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Puts the bytes back through a temp file in the file's folder, renamed over it, trying again where a scanner holds it a moment. The file
    /// is read again right before the rename, and nothing is moved where it no longer reads cleared (<see cref="PutResult.Kept"/>: a sign-in made
    /// meanwhile). A credential file that is a link is never replaced (<see cref="PutResult.Refused"/>).</summary>
    public static PutResult Put(string folder, string file, byte[] bytes)
    {
        var path = Path.Combine(folder, file);
        lock (Writing)
        {
            if (new FileInfo(path).LinkTarget is not null) return PutResult.Refused;
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                var temp = path + Kept + Guid.NewGuid().ToString("N")[..8];
                try
                {
                    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                    if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                    using (var stream = new FileStream(temp, options)) stream.Write(bytes);
                    var now = Bytes(path);
                    var cleared = Shape(now) is { Cleared: true };
                    CryptographicOperations.ZeroMemory(now);
                    if (!cleared)
                    {
                        File.Delete(temp);
                        return PutResult.Kept;
                    }
                    File.Move(temp, path, overwrite: true);
                    return PutResult.Put;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    try { File.Delete(temp); } catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
                    Thread.Sleep(40);
                }
            }
        }
        return PutResult.Failed;
    }
}

/// <summary>What a put did: put the bytes back, left a file that no longer reads cleared, refused a link, or could not.</summary>
internal enum PutResult { Put, Kept, Refused, Failed }

/// <summary>Keeps sessions from spending one single-use refresh token twice. Sessions started together on one account each find the access token
/// expired and each refresh it with the token they read: the first wins, the others are refused, and the agent empties the stored sign-in (a silent
/// sign-out). So a start on an account whose access token is near expiry first waits its turn under the account's lock and renews it once, by the
/// agent's own usage question; and where that did not renew it, starts go one at a time, a stagger apart. A read never refreshes.</summary>
internal sealed class SignInGuard(TimeProvider clock, TimeSpan stagger)
{
    /// <summary>How close to expiry an access token is renewed first: wider than an agent's own margin, so no session renews it itself.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromMinutes(10);
    static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);

    readonly object gate = new();
    readonly Dictionary<string, SemaphoreSlim> locks = [];
    readonly Dictionary<string, long> next = [];

    public bool Expiring(AgentAdapter adapter, AccountFact account) =>
        adapter.CredentialFile is { } file && StoredSignIn.Read(account.Folder, file) is { Cleared: false } shape && shape.Expiring(clock.GetUtcNow(), Margin);

    /// <summary>Whether the stored sign-in can no longer be renewed (<see cref="SignInShape.Dead"/>).</summary>
    public bool Dead(AgentAdapter adapter, AccountFact account) =>
        adapter.CredentialFile is { } file && StoredSignIn.Read(account.Folder, file) is { } shape && shape.Dead(clock.GetUtcNow());

    /// <summary>Waits this start's turn: returns once the sign-in is no longer near expiry, or once it is this start's slot.</summary>
    public async Task BeforeStartAsync(AgentAdapter adapter, AccountFact account, Func<Task> renew, CancellationToken ct)
    {
        if (!Expiring(adapter, account)) return;
        SemaphoreSlim turn;
        lock (gate) turn = locks.TryGetValue(account.Id, out var held) ? held : locks[account.Id] = new SemaphoreSlim(1);
        await turn.WaitAsync(ct);
        try
        {
            if (!Expiring(adapter, account)) return;
            await renew();
            if (!Expiring(adapter, account)) return;
            long slot;
            lock (gate)
            {
                slot = Math.Max(Environment.TickCount64, next.GetValueOrDefault(account.Id));
                next[account.Id] = slot + (long)stagger.TotalMilliseconds;
            }
            while (slot - Environment.TickCount64 is > 0 and var left && Expiring(adapter, account))
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(left, Poll.TotalMilliseconds)), ct);
        }
        finally { turn.Release(); }
    }

    /// <summary>Puts back the file a read emptied, from the bytes held before it: only bytes seen a moment ago, and only where the file still reads
    /// cleared when they are moved (a sign-in made meanwhile has tokens and is left). Null where there was nothing to put back. The held bytes are cleared.
    /// This guard's lock covers this product's starts only, not root's own Claude Code.</summary>
    public static PutResult? Restore(AgentAdapter adapter, AccountFact account, byte[]? before)
    {
        if (before is null) return null;
        try { return adapter.CredentialFile is { } file ? StoredSignIn.Put(account.Folder, file, before) : null; }
        finally { CryptographicOperations.ZeroMemory(before); }
    }
}
