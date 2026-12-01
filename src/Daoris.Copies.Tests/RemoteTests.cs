using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class RemoteTests
{
    [Theory]
    [InlineData("https://someone:a-token@example.test/org/r.git", "https://example.test/org/r.git", null)]
    [InlineData("ssh://git@example.test:22/org/r.git", "ssh://example.test:22/org/r.git", null)]
    [InlineData("git@example.test:org/r.git", "example.test:org/r.git", null)]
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
}
