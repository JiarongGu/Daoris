using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Host;
using Daoris.Plugins.Tests;
using Daoris.Views;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Secrets.Tests;

/// <summary>The slice's proof (S): a known secret set through the window's press channel, a plugin granted it that echoes it everywhere it can, and a stub
/// agent's line beside it that lands through that plugin's route, so the plugin's words reach an agent's prompt (the supervisor's, asked about a pull
/// request the route says was abandoned). The value is then in no file under the scratch folder (the store keeps it encrypted), no row, no log, no journal
/// line and no agent's environment or prompt; a secret the plugin was not granted is refused it with why, and is nowhere either.</summary>
[Trait("Category", "Process")]
public class SweepTests
{
    const string Marker = "[secret github-token]";

    [Fact]
    public async Task A_secret_reaches_only_the_plugin_granted_it_and_no_file_row_log_journal_or_agent_beside_it()
    {
        await using var rig = new HostRig();
        var (known, other) = ("s3cret-" + Guid.NewGuid().ToString("N"), "0ther-" + Guid.NewGuid().ToString("N"));
        await rig.OpenShowingAsync("studio", "the secret's form", r => (string?)r["id"] == "composer/secret");
        foreach (var (name, value) in new[] { ("github-token", known), ("other-token", other) })
            Assert.Null((await rig.CallAsync("PRESS", new { row = "composer/secret", verb = "set", payload = new { name, value } }))["refusal"]);
        string[][] steps = [["account", "add", "claude-code", "a"], ["account", "sign-in", "a"], ["plugin", "add", rig.Plugin()], ["repo", "add", "r", rig.Repo()]];
        foreach (var step in steps) await rig.Owner(step);
        await rig.Owner("plugin", "on", "stub", Daoris.Plugins.Manifest.Read(rig.Plugin()).Digest);
        await rig.OpenShowingAsync("studio", "the secret granted to the plugin switched on", r => (string?)r["id"] == "secret/github-token" && $"{r["detail"]?["words"]?["args"]?["granted"]}" == "stub (opening pull requests)");

        var studio = (await rig.OpenShowingAsync("studio", "the plugin's row", r => $"{r["title"]?["authored"]}".Contains(Marker))).ToJsonString();
        await rig.Owner("ask", "r", "Add b.txt\nstub:build b.txt feature");
        await rig.OpenAsync("home");
        await rig.UntilAsync("the route's words in the supervisor's prompt", () => rig.Prompts().Contains(Marker));

        Assert.Contains($"token {Marker}; in its environment: no; other-token: ", studio);   // handed to it alone, by a frame
        Assert.Contains("was not granted the secret other-token", studio);
        Assert.Contains(Marker, rig.Read("host.log"));   // its error stream, scrubbed
        Assert.Contains(Marker, rig.Read(Path.Combine("bus", "journal.jsonl")));   // the fact it emitted
        Assert.NotEmpty(Directory.GetFiles(rig.Record, "env-*.txt"));   // each agent beside it said its environment
        Assert.True(File.Exists(Path.Combine(rig.Home, "secrets", "secrets.bin")));
        var rows = await rig.Owner("rows");
        foreach (var value in new[] { known, other })
        {
            Assert.DoesNotContain(value, rows);
            Assert.DoesNotContain(value, studio);
            Assert.Empty(Leaks.In(rig.Root, value));   // in any form: the store, logs, journal, facts, the repository, and the agents' prompts and environments
        }
    }
}

/// <summary>A home under scratch with the stand-in agent as Claude's program and the supervisor cast to it, the host's runtime over it in this process,
/// and Views' module over that, whose pushed changes (and each file the stand-in agents record) wake a wait.</summary>
sealed class HostRig : IAsyncDisposable
{
    static readonly string Dotnet = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..",
        OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
    static readonly string StubExe = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    public readonly string Root = Scratch.Folder("secrets-sweep");
    readonly List<JsonNode> changes = [];
    readonly IDisposable subscription;
    readonly ViewsModule module;
    readonly FileSystemWatcher recorded;
    TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int n;

    public HostRig()
    {
        Directory.CreateDirectory(Path.Combine(Home, "work"));
        Directory.CreateDirectory(Record);
        File.WriteAllText(Path.Combine(Home, "toolchain.json"), JsonSerializer.Serialize(new Dictionary<string, object> { ["claude-code"] = new { package = "stub", version = "stub", path = StubExe, cli = StubExe } }));
        File.WriteAllText(Path.Combine(Home, "work", "casting.json"), """{"roles":[{"role":"supervisor","place":"machine","agent":"claude-code","account":"any"}]}""");
        Environment.SetEnvironmentVariable("STUB_RECORD", Record);   // the stand-in agents write their environment and append their prompts here
        recorded = new FileSystemWatcher(Record) { EnableRaisingEvents = true };
        recorded.Changed += (_, _) => Wake();
        recorded.Created += (_, _) => Wake();
        Runtime = HostRuntime.Start(Home, Path.Combine(Root, "profile"));
        var bus = new EventBus();
        subscription = bus.SubscribeToModule(ViewsModule.Name, message =>
        {
            lock (changes) changes.Add(JsonSerializer.SerializeToNode((JsonElement)message.Payload!)!);
            Wake();
            return Task.CompletedTask;
        });
        module = new ViewsModule(Runtime.Seat, bus);
    }

    public HostRuntime Runtime { get; }
    public string Home => Path.Combine(Root, "home");
    public string Record => Path.Combine(Root, "record");
    /// <summary>Every prompt the stand-in agents were given, as far as they have written them.</summary>
    public string Prompts() => string.Concat(Directory.GetFiles(Record, "prompts-*.txt").Select(file =>
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }));

    void Wake()
    {
        TaskCompletionSource done;
        lock (changes) (done, arrived) = (arrived, new(TaskCreationOptions.RunContinuationsAsynchronously));
        done.SetResult();
    }

    /// <summary>A press at the owner's seat, in the command line's words; what it came to.</summary>
    public Task<string> Owner(params string[] words) => Runtime.PressAsync(words, Runtime.Seat.Owner, CancellationToken.None);

    public async Task<JsonNode> CallAsync(string type, object payload)
    {
        var response = await module.HandleMessageAsync(new IpcRequest { Id = (++n).ToString(), Module = ViewsModule.Name, Type = type, Payload = JsonSerializer.SerializeToElement(payload) });
        Assert.True(response.Success, response.Error?.Code);
        return JsonSerializer.SerializeToNode((JsonElement)response.Data!)!;
    }

    public Task<JsonNode> OpenAsync(string place) => CallAsync("OPEN", new { place });

    /// <summary>The place once a row of it shows what the test wants.</summary>
    public async Task<JsonNode> OpenShowingAsync(string place, string what, Func<JsonNode, bool> shows)
    {
        JsonNode? snapshot = null;
        await UntilAsync(what, () => false, async () => (snapshot = await OpenAsync(place))["rows"]!.AsArray().Any(r => shows(r!)));
        return snapshot!;
    }

    /// <summary>Waits, looking again at each change the page is pushed and each file an agent records, until the test's condition holds; a wait that never
    /// ends fails with what it waited for.</summary>
    public async Task UntilAsync(string what, Func<bool> done, Func<Task<bool>>? look = null)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        while (true)
        {
            Task next;
            lock (changes) next = arrived.Task;   // taken before the look, so a change during it is not missed
            if (done() || look is not null && await look()) return;
            try { await next.WaitAsync(stop.Token); }
            catch (OperationCanceledException) { throw new TimeoutException($"never saw {what}; the log holds: {Read("host.log")}"); }
        }
    }

    /// <summary>A file of the home as it is now, read through its share ("" before it exists).</summary>
    public string Read(string name)
    {
        var path = Path.Combine(Home, name);
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>The stub plugin's folder: granted github-token for opening pull requests, a route `land` and a row entry `status`.</summary>
    public string Plugin()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Root, "plugin")).FullName;
        var command = JsonSerializer.Serialize(new[] { Dotnet, Path.Combine(AppContext.BaseDirectory, "Daoris.Secrets.Tests.dll"), "stub", "echo" });
        File.WriteAllText(Path.Combine(folder, "plugin.json"), $$"""{ "id": "stub", "version": "1.0.0", "wire": 1, "command": {{command}}, "routes": [ { "name": "land" } ], "rows": [ { "name": "status" } ], "secrets": [ { "name": "github-token", "for": "opening pull requests" } ] }""");
        return folder;
    }

    /// <summary>A repository on `main` that lands through the stub's route, fetching from a bare origin here and naming a host's address as where it pushes.</summary>
    public string Repo()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Root, "work", "r")).FullName;
        Git(folder, "init", "-q", "-b", "main");
        File.WriteAllText(Path.Combine(folder, "a.txt"), "one\n");
        File.WriteAllText(Path.Combine(folder, "daoris.json"), """{ "delivery": { "route": "stub/land" } }""");
        Git(folder, "add", "-A");
        Git(folder, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");
        Git(Root, "clone", "-q", "--bare", folder, Path.Combine(Root, "origin.git"));
        Git(folder, "remote", "add", "origin", Path.Combine(Root, "origin.git"));
        Git(folder, "remote", "set-url", "--push", "origin", "https://example.test/r.git");
        return folder;
    }

    static void Git(string folder, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
    }

    public async ValueTask DisposeAsync()
    {
        module.Dispose();
        subscription.Dispose();
        recorded.Dispose();
        await Runtime.DisposeAsync();
        Environment.SetEnvironmentVariable("STUB_RECORD", null);
        Scratch.Remove(Root);
    }
}
