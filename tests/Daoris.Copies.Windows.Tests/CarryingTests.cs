using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

/// <summary>A task's checkout goes on in another home (note 227) while the first stays as it was, over real files and Git.</summary>
public sealed class CarryingTests
{
    static async Task Served(Func<FilePath, GitFixture, CopyClient, CheckoutCarrier, Func<Message[]>, DateTimeOffset, CancellationToken, Task> test)
    {
        using var scratch = new Scratch("carrying ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var clock = TimeProvider.System;
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var fixture = new GitFixture(system, ct);
        var repo = root / "it's 活动";
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        await File.WriteAllTextAsync($"{repo}/note", "base\n", ct);
        await File.WriteAllTextAsync($"{repo}/gone", "base\n", ct);
        await fixture.Run(repo, "add", ".");
        await fixture.Run(repo, "commit", "-qm", "base");
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None, Attrs.None], [new(0, Effect.Allow, new("*", []))]),
            TimeSpan.FromMilliseconds(100), span);
        var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()), fixture.Person)).RunAsync();
        var handle = kernel.Attach(kernel.Members[1]);
        var serving = (await CopiesService.OpenAsync(handle, (root / "old").Text, 1 << 24, span, clock, ct, new WindowsPaths().Portable)).RunAsync();
        try { await test(root, fixture, new(kernel.Attach(kernel.Members[2])), new(kernel.Attach(kernel.Members[3]), clock, span, new WindowsPaths().Portable),
            () => [.. store.Broadcasts(0, long.MaxValue).Select(f => store.Get(f.Seq)!.Message)], clock.GetUtcNow() + span, ct); }
        finally
        {
            await handle.DisposeAsync();
            await serving.WaitAsync(span);
            await kernel.DisposeAsync();
            await running.WaitAsync(span);
        }
    }

    static CopyLease Second(CopyLease held, FilePath root) => Guid.NewGuid().ToString("N") is var id ? held with { Id = id, Path = $"{root}/new/copies/{id}" } : held;

    // What the caller does with the files.
    static void Bring(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from).Where(f => Path.GetFileName(f) != ".git")) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }

    [Fact]
    public Task Work_begun_in_one_home_goes_on_in_another_and_neither_moves_the_other() => Served(async (root, git, client, carrier, facts, by, ct) =>
    {
        var repo = root / "it's 活动";
        var held = await client.TakeAsync(new(repo.Text, "12", "main"), "build", by, ct);
        var first = FilePath.Parse(held.Path);
        await File.WriteAllTextAsync($"{first}/note", "one\n", ct);
        await git.Run(first, "commit", "-qam", "one");
        await File.WriteAllTextAsync($"{first}/note", "staged\n", ct);
        await git.Run(first, "add", "note");
        await File.WriteAllTextAsync($"{first}/note", "edited\n", ct);
        await File.WriteAllTextAsync($"{first}/new", "untracked\n", ct);
        File.Delete($"{first}/gone");
        var stood = (await git.Run(first, "status", "--porcelain"), await git.Run(first, "rev-parse", "HEAD"));

        var made = await carrier.RegisterAsync(held, CheckoutCarrier.RegistrationOf(held), Second(held, root), ct);
        Bring(held.Path, made.Path);
        var second = FilePath.Parse(made.Path);
        Assert.NotEqual(held.Branch, made.Branch);
        Assert.Equal(made.Branch, await git.Run(second, "branch", "--show-current"));
        Assert.Equal(stood, (await git.Run(second, "status", "--porcelain"), await git.Run(second, "rev-parse", "HEAD")));
        Assert.Equal("staged", await git.Run(second, "show", ":note"));

        await git.Run(second, "commit", "-qam", "two");
        Assert.Equal(stood, (await git.Run(first, "status", "--porcelain"), await git.Run(first, "rev-parse", "HEAD")));
        Assert.Equal(held.Branch, await git.Run(first, "branch", "--show-current"));
    });

    [Fact]
    public Task A_merge_left_in_the_middle_is_still_in_the_middle_and_what_was_made_for_nothing_goes_without_a_trace() => Served(async (root, git, client, carrier, facts, by, ct) =>
    {
        var repo = root / "it's 活动";
        var held = await client.TakeAsync(new(repo.Text, "12", "main"), "build", by, ct);
        var first = FilePath.Parse(held.Path);
        await File.WriteAllTextAsync($"{repo}/note", "theirs\n", ct);
        await git.Run(repo, "commit", "-qam", "theirs");
        await File.WriteAllTextAsync($"{first}/note", "ours\n", ct);
        await git.Run(first, "commit", "-qam", "ours");
        await Assert.ThrowsAnyAsync<Exception>(() => git.Run(first, "merge", "main"));
        var before = (await git.Run(repo, "for-each-ref"), await git.Run(repo, "worktree", "list"));

        var made = await carrier.RegisterAsync(held, CheckoutCarrier.RegistrationOf(held), Second(held, root), ct);
        Bring(held.Path, made.Path);
        var second = FilePath.Parse(made.Path);
        Assert.Equal("UU note", await git.Run(second, "status", "--porcelain"));
        Assert.Equal(await git.Run(repo, "rev-parse", "main"), await git.Run(second, "rev-parse", "MERGE_HEAD"));

        await carrier.ForgetAsync(made, ct);
        Assert.False(Directory.Exists(made.Path));
        Assert.Equal(before, (await git.Run(repo, "for-each-ref"), await git.Run(repo, "worktree", "list")));
        Assert.Equal("UU note", await git.Run(first, "status", "--porcelain"));

        // A checkout nobody's task holds does not go along, and is forgotten by one more word.
        Assert.Equal([(held.Id, false)], CopiesService.Left(facts()).Select(l => (l.Copy.Id, l.Goes)));
        Assert.Empty(CopiesService.Left([.. facts(), CopiesService.Forgotten(Assert.Single(CopiesService.Left(facts())))]));

        // One that is no longer ours by its lock is left alone, and nothing is made for it.
        await File.WriteAllTextAsync($"{CheckoutCarrier.RegistrationOf(held)}/locked", "somebody else", ct);
        await Assert.ThrowsAsync<IOException>(() => carrier.RegisterAsync(held, CheckoutCarrier.RegistrationOf(held), Second(held, root), ct));
        Assert.Equal(before.Item1, await git.Run(repo, "for-each-ref"));
    });

    // Delivery asks once more for a return it had not heard of when Daoris closed. That must not begin a clearing of what only the earlier home has.
    [Fact]
    public async Task A_return_asked_again_of_a_copy_this_home_was_never_given_is_over_already()
    {
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var clock = TimeProvider.System;
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None], [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        var handle = kernel.Attach(kernel.Members[0]);
        CopyLease Copy(string id) => new(id, "D:/repo", "12", $"D:/sample/copies/{id}", null, "main", "abc");
        // One was held, and the clearing of the other had failed when the earlier home closed.
        await handle.SendAdmittedAsync(CopiesService.Forgotten(new(Copy("held"), null, Goes: false, Held: true, Return: null)));
        await handle.SendAdmittedAsync(CopiesService.Forgotten(new(Copy("owed"), null, Goes: false, Held: false, new("owed", "refs/daoris/saves/owed/1", [], "a file is in use"))));
        var serving = (await CopiesService.OpenAsync(handle, "D:/home", 1 << 20, span, clock, bound.Token, text => text)).RunAsync();
        var client = new CopyClient(kernel.Attach(kernel.Members[1]));
        foreach (var (id, save) in new (string, string?)[] { ("held", null), ("owed", "refs/daoris/saves/owed/1") })
        {
            var back = await client.ReturnAsync(id, clock.GetUtcNow() + span, bound.Token);
            Assert.Equal((id, save, (string?)null), (back.Id, back.Save, back.Pending));
        }
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), f => f.Kind == "copies.returning@1");
        await handle.DisposeAsync();
        await serving.WaitAsync(span);
    }
}
