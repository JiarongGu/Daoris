using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>What a stored sign-in holds, by its shape alone: whether each token is there and when the access token expires. No token's value is
/// ever made into a string, kept, logged or shown. Both tokens empty is what the agent writes when a refresh of a single-use token is refused,
/// though the sign-in was good: the file reads as cleared.</summary>
internal readonly record struct SignInShape(bool Access, bool Refresh, DateTimeOffset? Expires)
{
    public bool Cleared => !Access && !Refresh;
    public bool Expiring(DateTimeOffset now, TimeSpan margin) => Expires is { } at && at - margin <= now;
}

/// <summary>An account's stored sign-in file (Claude's `.credentials.json`: `claudeAiOauth` with `accessToken`, `refreshToken` and `expiresAt` in
/// milliseconds), read for its shape and put back byte for byte.</summary>
internal static class StoredSignIn
{
    /// <summary>The shape of the file, or null where there is none or it does not read: that says nothing, neither signed in nor cleared.</summary>
    public static SignInShape? Read(string folder, string file)
    {
        byte[]? bytes = null;
        try
        {
            bytes = Bytes(Path.Combine(folder, file));
            using var document = JsonDocument.Parse(bytes.AsMemory());
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("claudeAiOauth", out var oauth)
                || oauth.ValueKind != JsonValueKind.Object) return new SignInShape(false, false, null);
            DateTimeOffset? expires = oauth.TryGetProperty("expiresAt", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var ms) && ms > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
            return new SignInShape(There(oauth, "accessToken"), There(oauth, "refreshToken"), expires);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentOutOfRangeException) { return null; }
        finally { if (bytes is not null) CryptographicOperations.ZeroMemory(bytes); }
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

    /// <summary>The file's bytes where it holds tokens, to put back; the caller clears them after (<see cref="Put"/> does not).</summary>
    public static byte[]? Held(string folder, string file)
    {
        try { return Read(folder, file) is { Cleared: false } ? Bytes(Path.Combine(folder, file)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Puts the bytes back through a temp file renamed over the file, trying again where a scanner holds it a moment.</summary>
    public static bool Put(string folder, string file, byte[] bytes)
    {
        var path = Path.Combine(folder, file);
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var temp = path + ".daoris-kept." + Guid.NewGuid().ToString("N")[..8];
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(temp, options)) stream.Write(bytes);
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(temp); } catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
                Thread.Sleep(40);
            }
        }
        return false;
    }
}

/// <summary>Keeps sessions from spending one single-use refresh token twice. Sessions started together on one account each find the access token
/// expired and each refresh it with the token they read: the first wins, the others are refused, and the agent empties the stored sign-in (a silent
/// sign-out). So a start on an account whose access token is near expiry first waits its turn under the account's lock and renews it once, by the
/// agent's own usage question; and where that did not renew it, starts go one at a time, a stagger apart. A read never refreshes.</summary>
internal sealed class SignInGuard(IClock clock, TimeSpan stagger)
{
    /// <summary>How close to expiry an access token is renewed first: wider than an agent's own margin, so no session renews it itself.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromMinutes(10);
    static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);

    readonly object gate = new();
    readonly Dictionary<string, SemaphoreSlim> locks = [];
    readonly Dictionary<string, long> next = [];

    public bool Expiring(AgentAdapter adapter, AccountFact account) =>
        adapter.CredentialFile is { } file && StoredSignIn.Read(account.Folder, file) is { Cleared: false } shape && shape.Expiring(clock.Now, Margin);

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

    /// <summary>Puts back the file a read emptied, from the bytes held before it: only bytes seen a moment ago, and only where the file now reads
    /// cleared (a sign-in made meanwhile has tokens and is left). False where nothing was put back. The held bytes are cleared.</summary>
    public static bool Restore(AgentAdapter adapter, AccountFact account, byte[]? before)
    {
        if (before is null) return false;
        try { return adapter.CredentialFile is { } file && StoredSignIn.Read(account.Folder, file) is { Cleared: true } && StoredSignIn.Put(account.Folder, file, before); }
        finally { CryptographicOperations.ZeroMemory(before); }
    }
}
