using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class RemoteTests
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    [Theory]
    [InlineData("https://someone:a-token@example.test/org/r.git", "https://example.test/org/r.git", null)]
    [InlineData("ssh://git@example.test:22/org/r.git", "ssh://example.test:22/org/r.git", null)]
    [InlineData("git@example.test:org/r.git", "example.test:org/r.git", null)]
    [InlineData("https://u:pa#ss@example.test/org/r.git", "https://example.test/org/r.git", null)]   // a password that holds what ends a host
    [InlineData("https://example.test/org/r.git?access_token=t0k#top", "https://example.test/org/r.git", null)]
    [InlineData("https://u:p/w@example.test/org/r.git", null, "an '@'")]   // user-info that cannot be told apart from the path: refused, never passed
    [InlineData("pushed apart", "https://example.test/org/pushed.git", null)]
    [InlineData(null, null, "has no push remote")]
    [InlineData("a folder here", null, "a path on this machine")]
    public async Task The_push_remote_is_named_without_its_user_info_and_one_that_is_no_hosts_address_is_refused_with_why(string? url, string? named, string? refused)
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        var origin = url switch { "pushed apart" => "https://example.test/org/r.git", "a folder here" => scratch.Sub("elsewhere"), _ => url };
        if (origin is not null) repo.Git("remote", "add", "origin", origin);
        if (url == "pushed apart") repo.Git("remote", "set-url", "--push", "origin", "https://someone:a-token@example.test/org/pushed.git");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")));

        var read = copies.RemoteAsync(new RepoId("r"), CancellationToken.None);

        if (refused is null) Assert.Equal(named, await read);
        else Assert.Contains(refused, (await Assert.ThrowsAsync<CopyRefusedException>(() => read)).Message);
    }

    [Fact]
    public async Task A_git_failure_whose_words_quote_an_address_with_user_info_is_refused_without_it()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        var host = scratch.Sub("host.git");
        Repo.GitIn(scratch.Path, true, "clone", "-q", "--bare", repo.Folder, host);
        File.WriteAllText(Path.Combine(host, "hooks", "pre-receive"), "#!/bin/sh\necho 'refused for https://someone:a-token@example.test/org/r.git' >&2\nexit 1\n");   // a host's words
        repo.Git("remote", "add", "origin", host);
        repo.Commit("b.txt", "two\n", "next");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")));

        var refused = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.PushAsync(new RepoId("r"), "main", Bound));

        Assert.Contains("https://example.test/org/r.git", refused.Message);
        Assert.DoesNotContain("a-token", refused.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fetching_the_line_fast_forwards_it_and_its_checkout_to_origins_and_never_moves_one_that_diverged(bool diverged)
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        var here = repo.Commit("a.txt", "one\n", "base");
        var host = scratch.Sub("host.git");
        Repo.GitIn(scratch.Path, true, "clone", "-q", "--bare", repo.Folder, host);
        repo.Git("remote", "add", "origin", host);
        repo.Git("switch", "-q", "-c", "elsewhere");
        var merged = repo.Commit("b.txt", "merged on the host\n", "the pull request merged");
        repo.Git("push", "-q", "origin", "elsewhere:main");
        repo.Git("switch", "-q", "main");
        if (diverged) here = repo.Commit("c.txt", "only here\n", "a commit of the line's own");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")));

        var fetch = copies.FetchLineAsync(new RepoId("r"), "main", Bound);

        if (diverged) Assert.Contains("diverged", (await Assert.ThrowsAsync<CopyRefusedException>(() => fetch)).Message);
        else await fetch;
        Assert.Equal(diverged ? here : merged, repo.Git("rev-parse", "main").Trim());
        Assert.Equal(!diverged, File.Exists(Path.Combine(repo.Folder, "b.txt")));   // the line's checkout follows it
    }
}
