using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Configuration.Tests;

public sealed class StartTests
{
    [Theory]
    [InlineData(Services.Hal, HalProtocol.LeaseEnded)]
    [InlineData(Services.Config, HalProtocol.OpenLease)]
    public void A_message_from_either_member_passes_by_the_charter_alone(string service, string kind)
    {
        var charter = Services.Charter;
        ImmutableArray<Consumer> chain = [new(1, null, charter.Members.Single(m => m[Services.Attr] == Value.Of(service)), default)];

        var decision = Gate.Decide(new Request(chain, kind, "subject", Attrs.None, default), new Authority(new Conditions(charter.Rules), Conditions.None, _ => chain));

        Assert.Equal(Judged.Allowed, decision.Judged);
    }

    [Fact]
    public async Task Another_consumers_act_no_rule_allows_is_asked_once_and_answered_no_with_the_sentence_and_its_maker_reads_it_refused()
    {
        await using var rig = await Rig.Open();
        var opened = await rig.Config.SendAsync(new Message(Kinds.ConsumerOpen, "kernel") { Body = """{ "attrs": { "kind": "agent" } }""" });
        await using var agent = rig.Kernel.Attach(opened.Made!.Value);

        var held = await agent.SendAsync(new Message("tool.run@1", "work"));

        Assert.Equal(Verdict.Held, held.Verdict);
        var refused = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.Refused, (long?)held.Seq), (refused.Kind, refused.Re));
        var record = rig.Record();
        var ask = Assert.Single(record, m => m.Message.Kind == Kinds.Ask);
        var answer = Assert.Single(record, m => m.Message.Re == ask.Seq);
        Assert.Equal(((long?)held.Seq, (long?)rig.Config.Consumer, "refuse", ConfigurationService.Later),
            (ask.Message.Re, answer.From, (answer.Message.Attrs["answer"] as Value.Text)?.V, answer.Message.Text));
    }

    [Theory]
    [InlineData(null, "", "")]
    [InlineData("", "", "")]
    [InlineData("machine.json machine.grants.json workspaces/w.json repositories/r.grants.json rooms/m.json notes.txt",
        "machine.json machine.grants.json repositories/r.grants.json rooms/m.json workspaces/w.json", "")]
    [InlineData("machine.json workspaces/w.json:bad", "machine.json", "workspaces/w.json")]
    public async Task A_start_makes_its_folder_on_a_first_run_and_tells_each_file_it_loaded_by_its_hash_the_revision_over_them_and_each_file_refused(
        string? there, string loaded, string rejected)
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse(Rig.Home) / Scope.Folder;
        var written = new Dictionary<string, byte[]>();
        if (there is not null) await files.CreateFolderAsync(folder);
        foreach (var file in Split(there ?? ""))
        {
            var (path, bad) = (file.Split(':')[0], file.EndsWith(":bad", StringComparison.Ordinal));
            var content = Encoding.UTF8.GetBytes(bad ? """{ "version": 2 }""" : $$"""{ "version": 1, "roles": { "{{path}}": {} } }""");
            await files.CreateFolderAsync((folder / path).Parent!.Value);
            await files.WriteWholeAsync(folder / path, content);
            written[$"{Scope.Folder}/{path}"] = content;
        }

        await using var rig = await Rig.Open(files);

        var told = rig.Record().Where(m => m.From == rig.Config.Consumer).Select(m => m.Message).ToList();
        var load = JsonDocument.Parse(Assert.Single(told, m => m.Kind == ConfigurationService.Loaded).Body).RootElement;
        var hashes = load.GetProperty("files");
        Assert.Equal(Names(loaded).ToDictionary(name => name, name => Sha(written[name])), hashes.Deserialize<Dictionary<string, string>>());
        Assert.Equal(Sha(Encoding.UTF8.GetBytes(hashes.GetRawText())), load.GetProperty("revision").GetString());
        Assert.Equal(Names(rejected).Select(name => (name, $"{name} is refused: version is 2, where 1 is expected")),
            told.Where(m => m.Kind == ConfigurationService.Rejected).Select(m => (m.Subject, m.Text ?? "")));
        Assert.Equal(EntryKind.Folder, (await files.StatAsync(folder))?.Kind);
    }

    static string[] Split(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    static IEnumerable<string> Names(string paths) => Split(paths).Select(path => $"{Scope.Folder}/{path}");

    static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The kernel on an in-memory record with the fake clock, opened with the fixed charter, and its members attached by their ids in the charter's
    /// order, as the surface attaches them: the Hal service over the platform's stand-ins, then configuration over Daoris's home in them.</summary>
    sealed class Rig : IAsyncDisposable
    {
        public const string Home = "/daoris";

        readonly List<Task> runs = [];

        Rig(MemoryFiles files)
        {
            Files = files;
            Kernel = Microkernel.Open(Store, Clock, Services.Charter, FakeClock.Retry, FakeClock.Lease);
            (Hal, Config) = (Kernel.Attach(Kernel.Members[0]), Kernel.Attach(Kernel.Members[1]));
        }

        public FakeClock Clock { get; } = new();
        public SqliteStore Store { get; } = new(":memory:");
        public MemoryFiles Files { get; }
        public Microkernel Kernel { get; }
        public Handle Hal { get; }
        public Handle Config { get; }

        public static async Task<Rig> Open(MemoryFiles? files = null)
        {
            var rig = new Rig(files ?? new MemoryFiles());
            rig.runs.Add((await HalService.OpenAsync(rig.Hal, rig.Files, new FakeProcesses(rig.Files), 1, FakeClock.Lease, rig.Clock)).RunAsync());
            rig.runs.Add((await ConfigurationService.OpenAsync(rig.Config, Home, FakeClock.Lease, rig.Clock)).RunAsync());
            return rig;
        }

        /// <summary>Every message the record holds, in its order.</summary>
        public List<Stored> Record() => [.. Enumerable.Range(1, (int)Store.Load().LastSeq).Select(seq => Store.Get(seq)!)];

        public async ValueTask DisposeAsync()
        {
            await Config.DisposeAsync();
            await Hal.DisposeAsync();
            await Task.WhenAll(runs).WaitAsync(Patience.Token);
            await Kernel.DisposeAsync();
            Store.Dispose();
        }
    }
}
