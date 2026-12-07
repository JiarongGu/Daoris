using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Agents.Tests;

// The credential files here are the tests' own, under the scratch folder; the machine's own .claude and .codex are never read.
[Trait("Category", "Process")]
public class SignInGuardTests : IDisposable
{
    const long Past = 946684800000, Far = 4102444800000;   // 2000 and 2100, in ms

    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    string Credentials(string home) => Path.Combine(home, ".credentials.json");

    void Store(string home, string access, string refresh, long expires) =>
        File.WriteAllText(Credentials(home), new JsonObject { ["claudeAiOauth"] = new JsonObject { ["accessToken"] = access, ["refreshToken"] = refresh, ["expiresAt"] = expires } }.ToJsonString());

    bool Cleared(string home) => JsonNode.Parse(File.ReadAllText(Credentials(home)))!["claudeAiOauth"]!["refreshToken"]!.GetValue<string>() == "";

    int Count(string home, string file) => File.Exists(Path.Combine(home, file)) ? File.ReadAllLines(Path.Combine(home, file)).Length : 0;

    [Fact]
    public async Task Two_starts_at_once_on_one_account_refresh_the_sign_in_once_and_neither_sees_it_cleared()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Store(h.Home("a"), "old-access", "old-refresh", Past);

        await Task.WhenAll(h.Start(h.Request("one", account: account)), h.Start(h.Request("two", account: account)));

        Assert.Equal(1, Count(h.Home("a"), "refreshes"));
        Assert.False(Cleared(h.Home("a")));
    }

    [Fact]
    public async Task A_read_that_empties_the_credential_file_has_the_file_put_back()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Store(h.Home("a"), "held-access", "held-refresh", Far);
        File.WriteAllText(Path.Combine(h.Home("a"), "usage-empties"), "");
        var before = File.ReadAllBytes(Credentials(h.Home("a")));

        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        Assert.Equal(before, File.ReadAllBytes(Credentials(h.Home("a"))));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task A_read_of_an_expiring_sign_in_renews_it_under_the_guard_and_reads_it_never_skipping_it()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Store(h.Home("a"), "old-access", "old-refresh", Past);

        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        Assert.True(Count(h.Home("a"), "usage-reads") >= 1);
        Assert.Null(h.Fleet.WhyNoUsage(account));
    }

    [Fact]
    public async Task A_file_with_no_stored_sign_in_that_held_none_before_is_no_sign_out()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Credentials(h.Home("a")), "{}");

        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public void A_put_never_replaces_a_credential_that_is_no_longer_cleared()
    {
        Directory.CreateDirectory(h.Home("a"));
        Store(h.Home("a"), "fresh-access", "fresh-refresh", Far);
        var fresh = File.ReadAllBytes(Credentials(h.Home("a")));

        Assert.Equal(PutResult.Kept, StoredSignIn.Put(h.Home("a"), ".credentials.json", "stale"u8.ToArray()));

        Assert.Equal(fresh, File.ReadAllBytes(Credentials(h.Home("a"))));
        Assert.Empty(Directory.GetFiles(h.Home("a"), "*.daoris-kept.*"));
    }

    [Fact]
    public void A_put_refuses_a_credential_file_that_is_a_link_and_leaves_its_target_alone()
    {
        Directory.CreateDirectory(h.Home("a"));
        var target = Path.Combine(h.Dir.Path, "elsewhere.json");
        File.WriteAllText(target, "{\"claudeAiOauth\":{\"accessToken\":\"\",\"refreshToken\":\"\"}}");
        try { File.CreateSymbolicLink(Credentials(h.Home("a")), target); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return; }   // no right to make a link here
        var before = File.ReadAllBytes(target);

        Assert.Equal(PutResult.Refused, StoredSignIn.Put(h.Home("a"), ".credentials.json", "held"u8.ToArray()));

        Assert.Equal(before, File.ReadAllBytes(target));
        Assert.NotNull(new FileInfo(Credentials(h.Home("a"))).LinkTarget);
    }

    [Fact]
    public void A_copy_left_by_a_killed_put_is_removed_at_the_next_start()
    {
        Directory.CreateDirectory(h.Home("a"));
        Store(h.Home("a"), "access", "refresh", Far);
        var left = Credentials(h.Home("a")) + ".daoris-kept.deadbeef";
        File.WriteAllText(left, "stale-credential-bytes");

        StoredSignIn.Held(h.Home("a"), ".credentials.json")?.AsSpan().Clear();

        Assert.False(File.Exists(left));
    }
}

/// <summary>An HTTP endpoint on this machine that answers every request with one status (and a body, where given) and records the method, path and authorization (a bearer's, else Google's `x-goog-api-key`).</summary>
sealed class FakeApi : IDisposable
{
    readonly HttpListener listener = new();
    public List<string> Seen { get; } = [];
    public string Url { get; }

    public FakeApi(HttpStatusCode status, string? location = null, string? body = null)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}";
        listener.Prefixes.Add(Url + "/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    lock (Seen) Seen.Add($"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath} {context.Request.Headers["Authorization"] ?? context.Request.Headers["x-goog-api-key"]}");
                    context.Response.StatusCode = (int)status;
                    if (location is not null) context.Response.RedirectLocation = location;
                    if (body is not null) await context.Response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(body));
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            }
        });
    }

    public void Dispose() => listener.Close();
}
