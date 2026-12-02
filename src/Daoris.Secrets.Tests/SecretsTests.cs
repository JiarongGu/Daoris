using System.Text;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Kernel.Tests;
using Xunit;

namespace Daoris.Secrets.Tests;

public class SecretsTests
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;

    sealed class Rig : IDisposable
    {
        public readonly string Root = Scratch.Folder("secrets-tests");
        public readonly FakeClock Clock = new();
        public readonly Actors Actors;
        public Secrets Secrets;

        public Rig()
        {
            Actors = new Actors(Path.Combine(Root, "actors"), Clock);
            Secrets = Open();
        }

        /// <summary>The store over the rig's folder, as a start of the host opens it; the stub plugin is granted github-token.</summary>
        public Secrets Open() => new(new SecretOptions(Path.Combine(Root, "secrets"), Clock) { GrantedTo = name => name == "github-token" ? ["stub, for opening pull requests"] : [] });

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
        Assert.Equal("stub, for opening pull requests", row.Detail!.Words!.Args!["granted"]);
        Assert.Equal(rig.Clock.Now, row.Since);
        Assert.DoesNotContain("a-known-value", JsonSerializer.Serialize(row));
        Assert.True(row.Form!.Secret is "value" && row.Acts.Single(a => a.Verb == "forget").Confirm);   // replaced through a masked field; forgotten by a held press
        Assert.Empty(Scratch.Holding(rig.Root, "a-known-value"));   // encrypted at rest
        Assert.Equal("a-known-value", rig.Open().Read("github-token"));   // and kept across a start
    }

    [Fact]
    public async Task Replace_and_forget_are_the_owners_alone_and_forget_takes_it_from_the_store()
    {
        using var rig = new Rig();
        await rig.Press("composer/secret", "set", new { name = "api-key", value = "first" }, rig.Actors.Owner);
        var agent = rig.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));

        Assert.NotNull((await rig.Press("secret/api-key", "replace", new { value = "an-agents" }, agent)).Refusal);
        Assert.NotNull((await rig.Press("secret/api-key", "forget", null, agent)).Refusal);
        Assert.Null((await rig.Press("secret/api-key", "replace", new { value = "second" }, rig.Actors.Owner)).Refusal);
        Assert.Equal("second", rig.Secrets.Read("api-key"));

        Assert.Null((await rig.Press("secret/api-key", "forget", null, rig.Actors.Owner)).Refusal);
        Assert.Null(rig.Open().Read("api-key"));
        Assert.DoesNotContain(Scratch.Snapshot(rig.Secrets.Rows), r => r.Id == "secret/api-key");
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

    /// <summary>Every file under the folder whose bytes hold the value, as UTF-8 or as UTF-16; a file another process holds is read through its share.</summary>
    public static List<string> Holding(string folder, string value) =>
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(file =>
        {
            byte[] bytes;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }
            catch (IOException) { return false; }   // a file gone between the listing and the read
            return bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(value)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(value)) >= 0;
        }),
    ];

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
