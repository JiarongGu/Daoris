using System.Diagnostics;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Map.Windows.Tests;

/// <summary>Map with the services it stands on, over this machine's real files, watches and Git. Settings are kept in a folder of the test's own.</summary>
sealed class MapRig(string home, SystemProcesses processes, TimeSpan span, CancellationToken ct) : IAsyncDisposable
{
    readonly Services services = new(HalService.Member, ConfigurationService.Member, MapService.Member, WindowAsks.Member);
    readonly SqliteStore record = new(":memory:");
    readonly List<Task> running = [];
    readonly TimeProvider clock = TimeProvider.System;
    Microkernel bus = null!;
    IReadOnlyDictionary<string, Handle> members = null!;

    string Setting(string name) => $"{home}/settings/repositories/{name}.json";

    public async Task Register(string name, FilePath folder, string workspace)
    {
        Directory.CreateDirectory($"{home}/settings/repositories");
        await File.WriteAllTextAsync(Setting(name), JsonSerializer.Serialize(new { version = 1, repositoryFolder = new WindowsPaths().ToSystem(folder), workspace }), ct);
    }

    public void Unregister(string name) => File.Delete(Setting(name));

    /// <summary>How many Git programs the first look at every registered repository took, and how long.</summary>
    public async Task<(TimeSpan Took, int Git)> OpenAsync(Func<IReadOnlyDictionary<string, string>> person, params string[] names)
    {
        bus = Microkernel.Open(record, clock, services.Charter, TimeSpan.FromSeconds(1), span);
        members = services.Attach(bus);
        // Whatever these tests wait for is told as one of these.
        await members["window"].DeclareAndJoinAsync("window.facts", [MapProtocol.Scanned, ConfigurationService.Changed, ConfigurationService.Rejected], fromStart: true, ct);
        running.Add((await HalService.OpenAsync(members["hal"], new SystemFiles(clock), processes, null, 2, span, clock, ct,
            new GitRepositories(new WindowsPaths()), person)).RunAsync());
        running.Add((await ConfigurationService.OpenAsync(members["config"], services, home, span, clock,
            new WindowsPaths().FolderComparer, StringComparer.FromComparison(processes.VariableNames), ct, portable: new WindowsPaths().Portable)).RunAsync());
        var first = Stopwatch.StartNew();
        running.Add((await MapService.OpenAsync(members["map"], span, clock, ct)).RunAsync());
        foreach (var name in names) await Coverage(name, refresh: true);
        return (first.Elapsed, Told(HalProtocol.Start));
    }

    /// <summary>What the Map says of a repository, none for one it does not have.</summary>
    public async Task<JsonElement?> Coverage(string name, bool refresh = false)
    {
        var reply = (await members["window"].CallAsync(new(Act(refresh ? "refresh_dependencies" : "read_dependencies"), "window")
            { Request = true, Deadline = clock.GetUtcNow() + span, Body = $$"""{"repository":"{{name}}"}""" }, cancel: ct)).Reply!.Message;
        if (reply.Kind != Done) return null;
        var said = JsonElement.Parse(reply.Text!);
        return refresh ? said : said.GetProperty("coverage");
    }

    public IEnumerable<Message> Broadcasts(string kind) =>
        record.Broadcasts(0, long.MaxValue).Where(row => row.Kind == kind).Select(row => record.Get(row.Seq)!.Message);

    public int Told(string kind) => record.Broadcasts(0, long.MaxValue).Count(row => row.Kind == kind);

    /// <summary>How long until something is so by itself, looked at after each fact told, none where it never is.</summary>
    public async Task<TimeSpan?> Until(Func<Task<bool>> so, int seconds = 20)
    {
        var since = Stopwatch.StartNew();
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(ct);
        enough.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            while (!await so())
                if (await members["window"].ReadAsync(enough.Token) is null) return null;
            return since.Elapsed;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }

    /// <summary>How long until the Map has a commit without being asked to look.</summary>
    public Task<TimeSpan?> Seen(string name, string commit, int seconds = 20) => Until(async () =>
        await Coverage(name) is { } now && now.GetProperty("commit").GetString() == commit && now.GetProperty("failure").ValueKind == JsonValueKind.Null, seconds);

    public async ValueTask DisposeAsync()
    {
        foreach (var name in new[] { "map", "config", "hal" }) await members[name].DisposeAsync();
        await Task.WhenAll(running).WaitAsync(ct);
        await bus.DisposeAsync();
        record.Dispose();
    }
}
