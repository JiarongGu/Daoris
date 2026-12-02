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
    public async Task A_read_of_an_expiring_sign_in_asks_nothing_so_the_agent_cannot_refresh_it()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Store(h.Home("a"), "old-access", "old-refresh", Past);

        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        Assert.Equal(0, Count(h.Home("a"), "usage-reads"));
        Assert.Equal(0, Count(h.Home("a"), "refreshes"));
    }

    [Fact]
    public async Task A_refused_key_is_refused_at_sign_in_before_any_agent_starts_and_its_words_never_carry_the_key()
    {
        using var api = new FakeApi(HttpStatusCode.Unauthorized);
        using var keyed = new Harness(endpointOf: _ => new ApiEndpoint(api.Url, "m", "sk-wrong-key"));
        var account = keyed.Accounts.Add(AgentId.OpenAiCompatible, "k", keyed.Home("k"));

        var phases = new List<SignInPhase>();
        Assert.False(await keyed.Fleet.SignInAsync(account, CancellationToken.None, phases.Add));

        Assert.Equal([SignInPhase.Starting, SignInPhase.Checking], phases);   // the refusal is reported at a step, so the window's list shows where it stopped
        Assert.Equal(["GET /models Bearer sk-wrong-key"], api.Seen);
        var view = keyed.Accounts.List().Single();
        Assert.Equal(AccountState.SignedOut, view.State);
        Assert.DoesNotContain("sk-wrong-key", view.Note);
    }

    [Fact]
    public async Task A_forbidden_answer_is_no_reading_of_the_key()
    {
        using var api = new FakeApi(HttpStatusCode.Forbidden);
        using var keyed = new Harness(endpointOf: _ => new ApiEndpoint(api.Url, "m", "sk-any"));
        var account = keyed.Accounts.Add(AgentId.OpenAiCompatible, "k", keyed.Home("k"));

        await Assert.ThrowsAsync<AgentUnstarted>(() => keyed.Fleet.SignInAsync(account, CancellationToken.None));   // no reading: the agent is asked, and here it is on no path
        Assert.Null(keyed.Accounts.List().Single().Note);
    }

    [Fact]
    public async Task A_redirect_is_no_reading_and_the_key_is_never_sent_to_its_target()
    {
        using var target = new FakeApi(HttpStatusCode.OK);
        using var api = new FakeApi(HttpStatusCode.Redirect, target.Url + "/models");
        using var keyed = new Harness(endpointOf: _ => new ApiEndpoint(api.Url, "m", "sk-redirected"));
        var account = keyed.Accounts.Add(AgentId.OpenAiCompatible, "k", keyed.Home("k"));

        await Assert.ThrowsAsync<AgentUnstarted>(() => keyed.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Empty(target.Seen);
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

    [Fact]
    public async Task A_key_the_endpoint_could_not_judge_is_no_refusal()
    {
        using var api = new FakeApi(HttpStatusCode.InternalServerError);
        using var keyed = new Harness(endpointOf: _ => new ApiEndpoint(api.Url, "m", "sk-any"));
        var account = keyed.Accounts.Add(AgentId.OpenAiCompatible, "k", keyed.Home("k"));

        Assert.Equal(UnstartedKind.NotStarted, (await Assert.ThrowsAsync<AgentUnstarted>(() => keyed.Fleet.SignInAsync(account, CancellationToken.None))).Kind);   // nothing said the key is wrong
        Assert.Null(keyed.Accounts.List().Single().Note);   // no words of a refusal were recorded
    }
}

/// <summary>An HTTP endpoint on this machine that answers every request with one status and records the method, path and authorization.</summary>
sealed class FakeApi : IDisposable
{
    readonly HttpListener listener = new();
    public List<string> Seen { get; } = [];
    public string Url { get; }

    public FakeApi(HttpStatusCode status, string? location = null)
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
                    lock (Seen) Seen.Add($"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath} {context.Request.Headers["Authorization"]}");
                    context.Response.StatusCode = (int)status;
                    if (location is not null) context.Response.RedirectLocation = location;
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            }
        });
    }

    public void Dispose() => listener.Close();
}
