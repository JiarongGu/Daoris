using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Kernel.Tests;
using Daoris.Plugins;
using Daoris.Plugins.Tests;
using Xunit;
using PluginsUnit = Daoris.Plugins.Plugins;

namespace Daoris.Secrets.Tests;

public class SecretsTests
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;

    sealed class Rig : IDisposable
    {
        public readonly string Root = Scratch.Folder("secrets-tests");
        public readonly FakeClock Clock = new();
        public readonly Actors Actors;
        public readonly List<string> Changed = [];
        public Secrets Secrets;

        public Rig()
        {
            Actors = new Actors(Path.Combine(Root, "actors"), Clock);
            Secrets = Open();
        }

        /// <summary>The store over the rig's folder, as a start of the host opens it, telling the rig each secret it changes.</summary>
        public Secrets Open() => new(new SecretOptions(Path.Combine(Root, "secrets"), Clock) { Changed = Changed.Add });

        public Task<Answer> Press(string row, string verb, object? payload, Actor by) =>
            Secrets.Rows.PressAsync(new Press(row, verb, payload is null ? null : JsonSerializer.SerializeToElement(payload), By: by), Bound);

        public void Dispose() => Scratch.Remove(Root);
    }

    [Fact]
    public async Task A_secret_set_through_its_masked_form_is_kept_encrypted_and_its_row_says_only_its_name_when_and_what_it_is_granted_to()
    {
        using var rig = new Rig();
        var composer = Scratch.Snapshot(rig.Secrets.Rows).Single(r => r.Id == "composer/secret");
        Assert.Equal(("name", "value"), (composer.Form!.Field, composer.Form.Secret));   // the value's field is masked

        Assert.Null((await rig.Press("composer/secret", "set", new { name = "github-token", value = "a-known-value" }, rig.Actors.Owner)).Refusal);

        var row = Scratch.Snapshot(rig.Secrets.Rows).Single(r => r.Id == "secret/github-token");
        Assert.Equal("github-token", row.Title.Authored);
        Assert.Equal((new Words("secrets.row.alone"), rig.Clock.Now), (row.Detail!.Words, row.Since));   // when, as a time the reader's window draws; granted to: the sweep's
        Assert.DoesNotContain("a-known-value", JsonSerializer.Serialize(row));
        Assert.True(row.Form!.Secret is "value" && row.Acts.Single(a => a.Verb == "forget").Confirm);   // replaced through a masked field; forgotten by a held press
        Assert.Empty(Leaks.In(rig.Root, "a-known-value"));   // encrypted at rest
        Assert.Equal("a-known-value", rig.Open().Read("github-token"));   // and kept across a start
    }

    [Theory]
    [InlineData("a token", "v", "secrets.refused.name")]
    [InlineData("api-key", " ", "secrets.refused.value")]
    [InlineData(" api-key ", " a value with its spaces ", null)]   // the name is trimmed, never the value
    public async Task A_secret_is_kept_under_a_plain_name_with_a_value_as_it_was_given(string name, string value, string? refused)
    {
        using var rig = new Rig();

        Assert.Equal(refused, (await rig.Press("composer/secret", "set", new { name, value }, rig.Actors.Owner)).Refusal?.Key);
        Assert.Equal(refused is null ? value : null, rig.Secrets.Read(name.Trim()));
    }

    [Fact]
    public async Task Replace_and_forget_are_the_owners_alone_on_a_secrets_own_row_and_each_change_reaches_the_plugins()
    {
        using var rig = new Rig();
        await rig.Press("composer/secret", "set", new { name = "api-key", value = "first" }, rig.Actors.Owner);
        var agent = rig.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));

        Assert.NotNull((await rig.Press("secret/api-key", "replace", new { value = "an-agents" }, agent)).Refusal);
        Assert.NotNull((await rig.Press("secret/api-key", "forget", null, agent)).Refusal);
        Assert.Equal("secrets.refused.verb", (await rig.Press("composer/secret", "replace", new { name = "api-key", value = "by-the-form" }, rig.Actors.Owner)).Refusal?.Key);
        Assert.Equal("secrets.refused.verb", (await rig.Press("secret/api-key", "set", new { value = "set-on-its-row" }, rig.Actors.Owner)).Refusal?.Key);
        Assert.Null((await rig.Press("secret/api-key", "replace", new { value = "second" }, rig.Actors.Owner)).Refusal);
        Assert.Equal("second", rig.Secrets.Read("api-key"));

        Assert.Null((await rig.Press("secret/api-key", "forget", null, rig.Actors.Owner)).Refusal);
        Assert.Null(rig.Open().Read("api-key"));
        Assert.DoesNotContain(Scratch.Snapshot(rig.Secrets.Rows), r => r.Id == "secret/api-key");
        Assert.Equal(["api-key", "api-key", "api-key"], rig.Changed);   // kept, replaced, forgotten: a plugin that names it is ended and asks again
    }

    [Fact]
    public async Task A_store_that_will_not_read_is_one_row_whose_held_start_over_sets_it_aside_and_the_plugins_built_over_it_still_start()
    {
        using var rig = new Rig();
        var bus = new Bus(Path.Combine(rig.Root, "bus"), rig.Clock, rig.Actors.Mint(ActorKind.Job, null, false, new ActorScope("bus")));
        PluginOptions Wired() => new(Path.Combine(rig.Root, "plugins"), bus, rig.Actors, rig.Clock) { Secrets = rig.Secrets, Granted = rig.Secrets.Refresh };   // as the host's units build them
        var source = Directory.CreateDirectory(Path.Combine(rig.Root, "quiet")).FullName;
        File.WriteAllText(Path.Combine(source, "plugin.json"), """{ "id": "quiet", "version": "1.0.0", "wire": 1 }""");
        await using (var first = new PluginsUnit(Wired())) first.Add(source, rig.Actors.Owner);
        File.WriteAllBytes(Path.Combine(rig.Root, "secrets", "secrets.bin"), [1, 2, 3]);
        rig.Secrets = rig.Open();

        await using var plugins = new PluginsUnit(Wired());   // attaching its plugin tells the secrets' rows again
        var row = Assert.Single(Scratch.Snapshot(rig.Secrets.Rows));
        var agent = rig.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));

        Assert.Equal(("secrets.store.unread", true), (row.Title.Words?.Key, row.Acts.Single(a => a.Verb == "start-over").Confirm));
        Assert.Null(rig.Secrets.Read("github-token"));   // a plugin that asks is refused, saying why
        Assert.Equal("secrets.refused.unread", (await rig.Press("composer/secret", "set", new { name = "a", value = "b" }, rig.Actors.Owner)).Refusal?.Key);
        Assert.NotNull((await rig.Press(row.Id, "start-over", null, agent)).Refusal);
        Assert.Null((await rig.Press(row.Id, "start-over", null, rig.Actors.Owner)).Refusal);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Assert.Single(Directory.GetFiles(Path.Combine(rig.Root, "secrets"), "*.unread"))));   // set aside, never deleted
        Assert.Equal(["composer/secret"], Scratch.Snapshot(rig.Secrets.Rows).Select(r => r.Id));   // and an empty store
    }
}

/// <summary>Folders under the worktree's ignored `_fixtures/`, never OS temp, and what the tests read of them.</summary>
static class Scratch
{
    public static string Folder(string name)
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        return Directory.CreateDirectory(Path.Combine(at, "_fixtures", name, Guid.NewGuid().ToString("N")[..10])).FullName;
    }

    public static void Remove(string folder)
    {
        try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The rows a source holds now: its watch's snapshot, read until the watch would wait for a change.</summary>
    public static List<Row> Snapshot(IRowSource source)
    {
        using var stop = new CancellationTokenSource();
        var rows = new List<Row>();
        var watched = source.Watch(stop.Token).GetAsyncEnumerator();
        for (var next = watched.MoveNextAsync(); next.IsCompleted && next.Result; next = watched.MoveNextAsync()) rows.Add(((Upserted)watched.Current).Row);
        stop.Cancel();
        return rows;
    }
}
