using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Configuration.Tests;

public sealed class StartTests
{
    [Fact]
    public void The_wiring_reserves_a_members_publications_but_leaves_its_requests_callable()
    {
        const string fact = "board.changed@1", request = "act.board@1";
        var services = new Services(new Service("board", [fact], [request], []), new Service("caller", [], [], []));
        var charter = services.Charter;
        var authority = new Authority(new(charter.Rules), Conditions.None, _ => []);
        Judged Send(int index, string kind) => Gate.Decide(new([new(index + 1, null, charter.Members[index], default)],
            kind, "task", Attrs.None, default), authority).Judged;
        Assert.Equal(Judged.Allowed, Send(0, fact));
        Assert.Equal(Judged.Denied, Send(1, fact));
        Assert.Equal(Judged.Allowed, Send(1, request));
        Assert.Equal(fact, services.Conflict("board.*"));
        Assert.Equal(request, services.Conflict("act.*"));
        Assert.Null(services.Conflict("session.*"));
    }

    [Theory]
    [InlineData("work", "board.changed@1", "work")]
    [InlineData("board", "act.cl?im@1", "work")]
    [InlineData("board", "session.*", "runtime")]
    [InlineData("board", "admission.ask@1", "admission")]
    [InlineData("board", "kernel.consumer.*", "the kernel")]
    [InlineData("board", "gate.ask", "the kernel")]
    public void A_further_service_cannot_take_the_name_or_a_kind_of_one_already_there(string name, string kind, string owner)
    {
        foreach (var service in new Service[] { new(name, [kind], [], []), new(name, [], [kind], []), new(name, [], [], [kind]) })
            Assert.EndsWith(owner + ".", Assert.Throws<ArgumentException>(() => Host.Wiring.Core.With(service)).Message);
        Assert.Equal("board.changed@1", Host.Wiring.Core.With(new("board", ["board.changed@1"], [], [])).Conflict("board.*"));
    }

    [Fact]
    public async Task The_window_can_publish_without_settings_and_the_wiring_reserves_admission()
    {
        Assert.Equal(["hal", "config", "runtime", "window", "admission", "copies", "work", "delivery", "records", "plugins", "map", "extensions"],
            Host.Wiring.Core.Charter.Members.Select(m => (m["service"] as Value.Text)?.V));
        Assert.Equal("act.read_dependencies@1", Host.Wiring.Core.Conflict("act.read_dependencies@1"));
        Assert.Equal("act.record@1", Host.Wiring.Core.Conflict("act.record@1"));
        Assert.Equal("act.retrospective@1", Host.Wiring.Core.Conflict("act.retrospective@1"));
        Assert.Equal("act.claim@1", Host.Wiring.Core.Conflict("act.claim@1"));
        Assert.Equal("delivery.prove@1", Host.Wiring.Core.Conflict("delivery.prove@1"));
        Assert.Equal("admission.ask@1", Host.Wiring.Core.Conflict("admission.*"));
        await using var rig = await Rig.Open();
        var sent = await rig.Window.SendAsync(new Message("session.say@1", "work")).WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Admitted, sent.Verdict);
    }

    [Theory]
    [InlineData(null, "", "")]
    [InlineData("machine.json machine.grants.json workspaces/w.json repositories/r.grants.json rooms/m.json notes.txt",
        "machine.json machine.grants.json repositories/r.grants.json rooms/m.json workspaces/w.json", "")]
    [InlineData("machine.json workspaces/w.json:bad", "machine.json", "workspaces/w.json")]
    [InlineData("machine.json:q=work.a@1 workspaces/w.json:q=work.b@1", "machine.json", "workspaces/w.json")]
    public async Task A_start_makes_its_folder_on_a_first_run_and_tells_each_file_it_loaded_by_its_hash_the_revision_over_them_and_each_file_refused(
        string? there, string loaded, string rejected)
    {
        var written = new Dictionary<string, string>();
        foreach (var file in Split(there ?? ""))
        {
            var (path, how) = (file.Split(':')[0], file.Split(':').ElementAtOrDefault(1));
            written[$"{Scope.Folder}/{path}"] = how switch
            {
                "bad" => """{ "version": 2 }""",
                ['q', '=', .. var kind] => $$"""{ "version": 1, "queues": { "q": "{{kind}}" } }""",
                _ => $$"""{ "version": 1, "roles": { "{{path}}": {} } }""",
            };
        }

        await using var rig = await Rig.Open(there is null ? null : await Rig.Holding(written.Select(w => (w.Key, Encoding.UTF8.GetBytes(w.Value)))));

        var told = rig.Record().Where(m => m.From == rig.Config.Consumer).Select(m => m.Message).ToList();
        var load = JsonDocument.Parse(Assert.Single(told, m => m.Kind == ConfigurationService.Loaded).Body).RootElement;
        var hashes = load.GetProperty("files");
        Assert.Equal(Names(loaded).ToDictionary(name => name, name => Rig.Sha(written[name])), hashes.Deserialize<Dictionary<string, string>>());
        Assert.Equal(Rig.Sha(hashes.GetRawText()), load.GetProperty("revision").GetString());
        var files = Names(loaded).Select(name => Read(name, written[name])).ToList();
        Assert.Equal(Names(rejected).Select(name => (name, Record.Exception(() => Read(name, written[name]))?.Message ?? Read(name, written[name]).Clash(files))),
            told.Where(m => m.Kind == ConfigurationService.Rejected).Select(m => (m.Subject, m.Text)));
        Assert.Equal(EntryKind.Folder, (await rig.Files.StatAsync(FilePath.Parse(Rig.Home) / Scope.Folder))?.Kind);
    }

    static string[] Split(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    static IEnumerable<string> Names(string paths) => Split(paths).Select(path => $"{Scope.Folder}/{path}");

    static SettingsFile Read(string name, string content)
    {
        var (scope, grants) = Scope.Of(name)!.Value;
        return SettingsFile.Read(Host.Wiring.Core, content, scope, grants);
    }
}
