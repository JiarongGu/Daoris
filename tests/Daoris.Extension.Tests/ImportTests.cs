using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Views;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Daoris.Extension.Tests;

/// <summary>A person's earlier home goes on in this build (note 227), over the built host, real files and real Git. The home is made by this build, and its record then put back to what
/// the build before note 226 kept. Where DAORIS_EARLIER_HOST names the host of such a build, that one makes the home instead.</summary>
public sealed class ImportTests : HostProcess
{
    const string Asked = "Plant 三棵 trees along the path.", Words = "What grows in the shade?", Rule = "Count the seedlings twice.";
    static readonly string? Earlier = Environment.GetEnvironmentVariable("DAORIS_EARLIER_HOST");
    string New { get; set; }
    public ImportTests() => New = Path.Combine(scratch, "new home");
    // What the person asked for of the earlier home is not asked for of the new one.
    string Clear => $"Clear out {Path.Combine(scratch, "home").Replace('\\', '/')}/drafts when they are planted.";

    [Fact]
    public async Task An_interrupted_import_is_not_itself_an_earlier_home()
    {
        await File.WriteAllTextAsync(Path.Combine(Home, "record.db"), "not yet a record");
        await File.WriteAllTextAsync(Path.Combine(Home, "import.unfinished"), "");
        var result = await Run("import", Home, New);
        Assert.Contains("import.unfinished", result.Error);
        Assert.False(Directory.Exists(New));
    }

    static string Git(string folder, params string[] args)
    {
        var start = new ProcessStartInfo("git", ["-c", "user.name=T", "-c", "user.email=t@example.invalid", .. args])
            { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var git = Process.Start(start)!;
        var said = Task.WhenAll(git.StandardOutput.ReadToEndAsync(Patience.Token), git.StandardError.ReadToEndAsync(Patience.Token)).GetAwaiter().GetResult();
        git.WaitForExit();
        Assert.True(git.ExitCode == 0, string.Concat(said));
        return said[0].TrimEnd();
    }

    // Every file of a folder and what is in it.
    static string[] Everything(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(folder, f)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}")];

    static List<(string Kind, string Subject, string Body)> Record(string home)
    {
        using var db = new SqliteConnection($"Data Source={Path.Combine(home, "record.db")};Mode=ReadOnly;Pooling=False");
        db.Open();
        using var ask = db.CreateCommand();
        ask.CommandText = "SELECT kind, subject, subject || attrs || COALESCE(text, '') || body || COALESCE(key, '') FROM messages ORDER BY seq";
        using var rows = ask.ExecuteReader();
        var all = new List<(string, string, string)>();
        while (rows.Read()) all.Add((rows.GetString(0), rows.GetString(1), rows.GetString(2)));
        return all;
    }

    void Settle()
    {
        var dotnet = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "x")))!;
        var folder = Directory.CreateDirectory(Path.Combine(scratch, "described")).FullName;
        var described = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "examples", "extensions", "opencode", "acp.json")))!;
        described["command"] = new JsonArray("dotnet", Path.Combine(Output("tests/Daoris.Testing"), "Daoris.Testing.dll"), "acp");
        File.WriteAllText(Path.Combine(folder, "acp.json"), described.ToJsonString());
        var ask = new { run = "ask" };
        File.WriteAllText(Path.Combine(Home, Scope.Machine.File(grants: false)), JsonSerializer.Serialize(new
        {
            version = 1, doors = new { run = new { kind = "act.own.run@1", @is = "own" } },
            // A sign-in kept in the home, named as a person's own tool would write it.
            accounts = new { opencode = new[] { new { name = "mine", env = new { OPENCODE_CONFIG_DIR = Path.Combine(Home, "accounts", "opencode") } } } },
            defaults = new
            {
                env = new { PATH = string.Join(Path.PathSeparator, dotnet, Environment.GetFolderPath(Environment.SpecialFolder.System)) },
                cast = new { provider = "opencode", model = "openai/gpt-6.3-astra" },
            },
            roles = new { builder = new { doors = ask }, host = new { doors = ask } },
        }));
        Directory.CreateDirectory(Path.Combine(Home, "accounts", "opencode"));
        File.WriteAllText(Path.Combine(Home, "accounts", "opencode", "plugins.json"), JsonSerializer.Serialize(new { installed = Path.Combine(Home, "accounts", "opencode", "plugins") }));
        var lib = Path.Combine(Home, Scope.Repository("lib").File(false));
        Directory.CreateDirectory(Path.GetDirectoryName(lib)!);
        File.WriteAllText(lib, JsonSerializer.Serialize(new { version = 1, repositoryFolder = Work, mainLine = "main" }));
    }

    static async Task<WindowAsk> Card(Seat seat, string session)
    {
        while (true)
        {
            var status = (await seat.Ask("status", new { })).Deserialize<WindowStatus>(Messages.Json)!;
            if (status.Asks.FirstOrDefault(a => a.Session is { } of && session.EndsWith(of, StringComparison.Ordinal)) is { } ask) return new(ask.Seq, ask.Version);
            await seat.Next();
        }
    }

    static async Task<JsonElement> Press(Seat seat, string row, string verb, object payload, long version = 0)
    {
        var reply = await seat.Press(row, verb, payload, version);
        Assert.False(reply.TryGetProperty("refusal", out var no) && no.ValueKind == JsonValueKind.Object, $"{verb}: {reply.GetRawText()}");
        return reply;
    }

    static async Task Yes(Seat seat, string session)
    {
        var card = await Card(seat, session);
        await Press(seat, $"ask/{card.Seq}", "answer", new { answer = "once" }, card.Version);
        await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == session && r.Evidence.Close is not null));
    }

    sealed record WindowAsk(long Seq, long Version);

    // The task is given up, and what it worked in goes: saved first where it is a checkout.
    static async Task GiveUp(Seat seat, string task, string folder)
    {
        foreach (var verb in new[] { "stop", "abandon" })
            while (true)
            {
                // It can have moved on since it was looked at, and is looked at again.
                var row = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == task && r.Acts.Contains(verb)));
                var reply = (await seat.Press(task, verb, new { }, row.Task!.Revision)).GetRawText();
                if (!reply.Contains("refusal")) break;
                Assert.Contains("tasks.changed", reply);
            }
        // Nothing on the page tells that its folder is cleared.
        while (Directory.Exists(folder)) await seat.Open("home");
    }

    // What an unfinished day leaves: a task whose writer waits for a yes with its changes in the checkout, one without a repository, a conversation that waits too, with a file in it,
    // and something learned.
    async Task<(string Task, string Writer, string Plain, string Conversation, string Checkout)> Day()
    {
        await Done("extension", "install", Path.Combine(scratch, "described"));
        var left = ("", "", "", "", "");
        await Serve(async seat =>
        {
            await seat.Press("accounts", "inspect");
            await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?.SingleOrDefault(p => p.Provider == "opencode")?.Accounts.SingleOrDefault(a => a is { Busy: false, Ready: true }));
            var task = "task/" + (await Press(seat, "home", "open", new { repository = "lib", branch = "main", title = "Trees", brief = $"{Asked}\n{Clear}", role = "builder" })).GetProperty("taskId").GetString();
            await Press(seat, task, "claim", new { }, (await seat.Open("home")).Single(r => r.Id == task).Task!.Revision);
            var writer = (await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == task && r.Task!.Holder is not null))).Task!.Holder!;
            await Card(seat, writer);
            var seen = (await seat.Open("home")).Single(r => r.Id == task);
            await Press(seat, task, "learn", new { audience = "project", text = Rule }, seen.Task!.Revision);

            var bytes = Encoding.UTF8.GetBytes("oak,3\nelm,1\n");
            var file = (await Press(seat, "attachments", "keep", new { upload = "u1", name = "名单.csv", offset = 0, total = bytes.Length, data = Convert.ToBase64String(bytes) })).GetProperty("kept");
            var conversation = "session/" + (await Press(seat, "home", "start", new { role = "host", text = $"{Words}\n{Clear}", materials = new[] { new { name = "名单.csv", text = "", file } } })).GetProperty("session").GetString();
            await Card(seat, conversation);
            var checkout = Assert.Single(Directory.GetDirectories(Path.Combine(Home, "copies")), d => File.Exists(Path.Combine(d, ".git")));
            File.WriteAllText(Path.Combine(checkout, "note"), "half done\n");
            File.WriteAllText(Path.Combine(checkout, "new"), "not added\n");
            var plain = "task/" + (await Press(seat, "home", "open", new { title = "Poem", brief = "Write four lines.", role = "host" })).GetProperty("taskId").GetString();
            await Card(seat, (await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == plain && r.Task!.Holder is not null))).Task!.Holder!);
            File.WriteAllText(Path.Combine(Assert.Single(Directory.GetDirectories(Path.Combine(Home, "copies")), d => d != checkout), "draft"), "two lines\n");
            left = (task, writer, plain, conversation, checkout);
        });
        if (Earlier is null)
        {
            using var db = new SqliteConnection($"Data Source={Path.Combine(Home, "record.db")};Pooling=False");
            db.Open();
            using var back = db.CreateCommand();
            back.CommandText = "UPDATE meta SET value='46' WHERE key='version'; UPDATE groups SET kinds=REPLACE(kinds, '\"act.reassign@1\",', '') WHERE name='work'";
            Assert.Equal(2, back.ExecuteNonQuery());
        }
        return left;
    }

    [Theory]
    [InlineData(false)]
    // The person tries it on a copy first. The record then names the folder the copy was made of.
    [InlineData(true)]
    public async Task An_unfinished_day_goes_on_in_a_new_home_and_the_earlier_one_stays_as_it_was(bool copied)
    {
        Plant();
        // Beside the earlier one, under the number of this build's record, it needs no setting to be found again.
        if (!copied) New = $"{Home}-{SqliteStore.Version}";
        var here = Host;
        if (Earlier is not null) Host = Earlier;
        var (task, writer, plain, conversation, checkout) = await Day();
        Host = here;
        var branch = Git(checkout, "branch", "--show-current");
        var (old, given) = (Home, Home);
        if (copied)
        {
            given = Home + " - Copy";
            foreach (var folder in Directory.GetDirectories(old, "*", SearchOption.AllDirectories).Prepend(old)) Directory.CreateDirectory(given + folder[old.Length..]);
            foreach (var file in Directory.GetFiles(old, "*", SearchOption.AllDirectories)) File.Copy(file, given + file[old.Length..]);
        }
        // The one it was copied of is open again by then.
        if (copied) File.WriteAllText(Path.Combine(old, "host.lock"), "");
        var before = Everything(old);
        var stood = Git(checkout, "status", "--porcelain");
        // Opened as it is, it is refused before anything in it changes.
        if (!copied) Assert.Contains("daoris-host import", (await Assert.ThrowsAsync<IOException>(() => Serve(seat => seat.Next()))).Message);

        var said = await Done("import", given, New);
        Assert.Equal(before, Everything(old));
        Assert.Equal((branch, stood), (Git(checkout, "branch", "--show-current"), Git(checkout, "status", "--porcelain")));
        var second = Assert.Single(Directory.GetDirectories(Path.Combine(New, "copies")), d => File.Exists(Path.Combine(d, ".git")));
        var room = Assert.Single(Directory.GetDirectories(Path.Combine(New, "copies")), d => d != second);
        Assert.Equal("two lines\n", File.ReadAllText(Path.Combine(room, "draft")));
        Assert.Contains(Path.GetFileName(second), said);
        Assert.Equal(copied, said.Contains("open"));
        Assert.Equal(said.TrimEnd().Split('\n')[^1].Trim(), (await File.ReadAllLinesAsync(Path.Combine(New, "imported.txt")))[^1]);
        Assert.NotEqual(branch, Git(second, "branch", "--show-current"));
        Assert.Equal(stood, Git(second, "status", "--porcelain"));
        // Nothing the new home goes by leads back.
        string[] spelled = [old, old.Replace('\\', '/'), JsonEncodedText.Encode(old).ToString(), Path.GetFileName(checkout)];
        var record = Record(New);
        Assert.Contains(record, m => m.Kind == "act.open@1" && m.Body.Contains(Clear));
        record = [.. record.Select(m => m with { Body = m.Body.Replace(Clear, "") })];
        foreach (var name in spelled)
        {
            Assert.DoesNotContain(record, m => m.Body.Contains(name + "/", StringComparison.OrdinalIgnoreCase) || m.Body.Contains(name + "\\", StringComparison.OrdinalIgnoreCase) || m.Body.Contains(name + "\"", StringComparison.OrdinalIgnoreCase));
            foreach (var folder in new[] { "settings", "accounts" })
                Assert.DoesNotContain(Directory.GetFiles(Path.Combine(New, folder), "*", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains(name + "\\\\", StringComparison.OrdinalIgnoreCase));
        }

        if (copied) Home = New;
        await Serve(async seat =>
        {
            // Both agents are back at their question.
            await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == task));
            await Card(seat, writer);
            await Card(seat, conversation);
        });
        // What was asked for, handed out and begun before is not once more.
        string[] once = ["act.open@1", "copies.take@1", "session.start@1", "session.requested@1", "act.learn@1"];
        Assert.Equal(record.Where(m => once.Contains(m.Kind)).Select(m => (m.Kind, m.Subject)), Record(New).Where(m => once.Contains(m.Kind)).Select(m => (m.Kind, m.Subject)));
        await Serve(async seat =>
        {
            var row = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == task && r.Task!.Holder == writer));
            Assert.Contains(row.Task!.Lessons, l => l.Text == Rule);
            // The writer reads where it was and stands at the same question. Its answer brings the work of both days to the reader.
            await Yes(seat, writer);
            await Yes(seat, conversation);
            Assert.Contains(await seat.Open(conversation), r => r.Text?.Contains(Words) == true && r.Text.Contains(Clear));
            Assert.Equal("half done\n", File.ReadAllText(Path.Combine(second, "note")));
            // They are this home's own by every mark it knows them by, or it would not let go of them.
            await GiveUp(seat, plain, room);
            await GiveUp(seat, task, second);
        });
        Assert.Equal("half done", Git(Work, "show", Git(Work, "for-each-ref", "--format=%(refname)", $"refs/daoris/saves/{Path.GetFileName(second)}").Split('\n')[^1] + ":note"));
        Assert.Equal("oak,3\nelm,1\n", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(New, "conversations"), "名单.csv", SearchOption.AllDirectories))));
        Assert.Equal(before, Everything(old));
        Assert.Equal((branch, stood), (Git(checkout, "branch", "--show-current"), Git(checkout, "status", "--porcelain")));
    }

    void Plant()
    {
        Git(Work, "init", "-qb", "main");
        File.WriteAllText(Path.Combine(Work, "note"), "base\n");
        File.WriteAllText(Path.Combine(Work, "daoris.json"), "{}");
        Git(Work, "add", ".");
        Git(Work, "commit", "-qm", "base");
        Settle();
    }

    [Fact]
    public async Task What_fails_on_the_way_is_taken_back_and_what_cannot_come_along_is_named()
    {
        Plant();
        var (_, _, _, conversation, checkout) = await Day();
        string Repository() => Git(Work, "for-each-ref") + Git(Work, "worktree", "list");
        var before = Repository();
        // An older build told a direction out of a conversation in another shape (note 179).
        var record = await File.ReadAllBytesAsync(Path.Combine(Home, "record.db"));
        using (var db = new SqliteConnection($"Data Source={Path.Combine(Home, "record.db")};Pooling=False"))
        {
            db.Open();
            using var tell = db.CreateCommand();
            tell.CommandText = """
                INSERT INTO messages(seq, at, kind, subject, request, attrs, body)
                  SELECT MAX(seq) + 1, 0, 'session.branched@1', $id, 0, '{}', '{"session":"' || $id || '","lines":[{"n":2,"source":2,"kind":"said","text":"whole"}]}' FROM messages;
                INSERT INTO decisions(seq, at, outcome, by, pos) SELECT (SELECT MAX(seq) FROM messages), 0, 'allowed', '[]', MAX(pos) + 1 FROM decisions;
                """;
            tell.Parameters.AddWithValue("$id", conversation["session/".Length..]);
            tell.ExecuteNonQuery();
        }
        var older = await Run("import", Home, New);
        Assert.True(older.Exit == 1 && older.Error.Contains("session.branched@1"), older.Error);
        Assert.Equal((false, before), (Directory.Exists(New), Repository()));
        await File.WriteAllBytesAsync(Path.Combine(Home, "record.db"), record);
        // Another program has a file of the checkout to itself.
        using (File.Open(Path.Combine(checkout, "new"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var (exit, _, error) = await Run("import", Home, New);
            Assert.True(exit == 1 && error.Contains("new"), error);
        }
        Assert.Equal((false, before), (Directory.Exists(New), Repository()));

        // Git has lost sight of the checkout. The task could not go on without it, so nothing is imported, the work beside it included.
        var listed = Path.Combine(Work, ".git", "worktrees", Path.GetFileName(checkout));
        Directory.Move(listed, Path.Combine(scratch, "gone"));
        var lost = await Run("import", Home, New);
        Assert.True(lost.Exit == 1 && lost.Error.Contains(checkout), lost.Error);
        Assert.False(Directory.Exists(New));
        Directory.Move(Path.Combine(scratch, "gone"), listed);
        Assert.Equal(before, Repository());
        // So are the files themselves.
        Directory.Move(checkout, checkout + "-away");
        lost = await Run("import", Home, New);
        Assert.True(lost.Exit == 1 && lost.Error.Contains(checkout), lost.Error);
        Assert.Equal((false, before), (Directory.Exists(New), Repository()));
        Directory.Move(checkout + "-away", checkout);

        // A folder in the home is nobody's, and a conversation has a link into the home and a checkout somebody made of a repository elsewhere.
        var files = new Daoris.Hal.Windows.SystemFiles();
        var paths = new Daoris.Hal.Windows.WindowsPaths();
        var talk = Path.Combine(Home, "conversations", conversation["session/".Length..]);
        await files.LinkFolderAsync(paths.FromSystem(Path.Combine(talk, "link")), paths.FromSystem(checkout));
        Git(Work, "worktree", "add", "-q", "--detach", Path.Combine(talk, "own"));
        Directory.CreateDirectory(Path.Combine(Home, "copies", "nobody"));
        var said = await Done("import", Home, New);
        var second = Assert.Single(Directory.GetDirectories(Path.Combine(New, "copies")), d => File.Exists(Path.Combine(d, "note")));
        Assert.Equal("half done\n", File.ReadAllText(Path.Combine(second, "note")));
        Assert.True(File.Exists(Path.Combine(second, ".git")));
        Assert.Equal(Path.GetFullPath(second), new DirectoryInfo(Path.Combine(New, talk[(Home.Length + 1)..], "link")).LinkTarget);
        foreach (var named in new[] { second, Path.Combine(Home, "copies", "nobody"), Path.Combine(New, talk[(Home.Length + 1)..], "own", ".git") })
            Assert.Contains(named, said);

        // A folder with something in it is never written into, and one whose import was cut off does not open as if it were empty.
        Assert.Equal(1, (await Run("import", Home, New)).Exit);
        await File.WriteAllTextAsync(Path.Combine(New, "import.unfinished"), "");
        Home = New;
        Assert.Contains("import.unfinished", (await Assert.ThrowsAsync<IOException>(() => Serve(seat => seat.Next()))).Message);
    }
}
