using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Map.Windows.Tests;

public sealed class SeveralRepositoriesTest(ITestOutputHelper output)
{
    const int Manifests = 40;

    // A person with several repositories: one the library reads and one only Git can. They commit from a linked checkout, register another
    // repository and put a whole new .git in place of the old one, and never ask for a refresh.
    [Fact]
    public async Task Each_line_is_followed_by_itself_through_a_linked_checkout_a_new_neighbour_and_another_git_folder()
    {
        using var scratch = new Scratch("several ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var processes = new SystemProcesses();
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var git = new GitFixture(processes, ct);
        var rig = new MapRig(root.Text, processes, span, ct);

        async Task<string> Commit(string folder, string text)
        {
            await File.WriteAllTextAsync(scratch.Sub($"{folder}/package.json"), text, ct);
            await git.Run(root / folder, "add", ".");
            await git.Run(root / folder, "commit", "-q", "-m", "one");
            return await git.Run(root / folder, "rev-parse", "HEAD");
        }
        async Task Make(string name, params string[] init)
        {
            Directory.CreateDirectory(scratch.Sub(name));
            await git.Run(root / name, ["init", "-q", "-b", "main", .. init]);
            await git.Run(root / name, "config", "user.name", "Test");
            await git.Run(root / name, "config", "user.email", "test@example.invalid");
            await Commit(name, $$"""{"name":"{{name}}"}""");
        }
        Task Register(string name, string workspace) => rig.Register(name, root / name, workspace);

        await Make("app");
        await Make("lib", "--ref-format=reftable");
        for (var i = 0; i < Manifests; i++)
        {
            Directory.CreateDirectory(scratch.Sub($"lib/p{i}"));
            await File.WriteAllTextAsync(scratch.Sub($"lib/p{i}/package.json"), $$"""{"name":"part{{i}}"}""", ct);
        }
        await Commit("lib", """{"name":"lib","private":true}""");
        await Make("new");
        await git.Run(root / "app", "switch", "-q", "-c", "side");
        await git.Run(root / "app", "worktree", "add", "-q", (root / "desk").Text, "main");
        await Register("app", "garden");
        await Register("lib", "orchard");

        try
        {
            var scanned = await rig.OpenAsync(git.Person, "app");
            var lib = await rig.Coverage("lib");
            output.WriteLine($"first look: {scanned.Git} Git programs, {scanned.Took.TotalMilliseconds:0} ms");

            var linked = await rig.Seen("app", await Commit("desk", """{"name":"app","version":"2"}"""));
            output.WriteLine($"commit from a linked checkout: {linked?.TotalMilliseconds:0} ms");

            var before = (Watches: rig.Told(HalProtocol.OpenWatch), Git: rig.Told(HalProtocol.Start));
            await Register("new", "garden");
            var added = await rig.Seen("new", await git.Run(root / "new", "rev-parse", "HEAD"));
            await rig.Coverage("app", refresh: true);
            var cost = (Watches: rig.Told(HalProtocol.OpenWatch) - before.Watches, Git: rig.Told(HalProtocol.Start) - before.Git);
            output.WriteLine($"another repository registered: {added?.TotalMilliseconds:0} ms, {cost.Watches} watches opened, {cost.Git} Git programs");

            await git.Run(root, "clone", "-q", "-b", "main", (root / "app").Text, (root / "fresh").Text);
            Directory.Move(scratch.Sub("app/.git"), scratch.Sub("app/.git.bak"));
            Directory.Move(scratch.Sub("fresh/.git"), scratch.Sub("app/.git"));
            await git.Run(root / "app", "config", "user.name", "Test");
            await git.Run(root / "app", "config", "user.email", "test@example.invalid");
            var replaced = await rig.Seen("app", await Commit("app", """{"name":"app","version":"3"}"""));
            output.WriteLine($"commit in the .git put in its place: {(replaced is { } took ? $"{took.TotalMilliseconds:0} ms" : "never seen")}");

            Assert.Multiple(
                () => Assert.Equal(Manifests + 1, lib!.Value.GetProperty("readers").GetProperty("npm").GetInt32()),
                () => Assert.NotNull(linked),
                () => Assert.NotNull(added),
                () => Assert.InRange(scanned.Git, 1, 4),
                () => Assert.Equal((1, 0), cost),
                () => Assert.NotNull(replaced));
        }
        finally
        {
            await rig.DisposeAsync();
            // Git marks its objects read-only, and Windows deletes no such file.
            foreach (var file in new DirectoryInfo(scratch.Path).EnumerateFiles("*", SearchOption.AllDirectories)) file.Attributes = FileAttributes.Normal;
        }
    }
}
