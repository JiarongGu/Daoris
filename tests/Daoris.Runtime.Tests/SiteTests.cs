using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>An account that lives at a site beside this system: its runs are there, and everything Daoris keeps stays in its own spelling (note 102).</summary>
public sealed class SiteTests
{
    static readonly ImmutableSortedDictionary<string, string> Empty = ImmutableSortedDictionary<string, string>.Empty;
    static AccountAccess Signs(string? home = "~/.work") =>
        new("WORK_HOME", (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn))) { SiteHome = home };

    [Fact]
    public async Task A_session_runs_where_its_account_lives_and_its_record_keeps_the_names_of_this_system()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, probe: true) { Accounts = Signs() };
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["accounts"] = JsonNode.Parse($$"""{ "scripted": [{ "name": "day", "site": "{{FakeSites.Garden}}", "env": {} }] }""");
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        rig.Processes.Sites = new();
        var seen = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("probe", (io, _) =>
        {
            seen.TrySetResult(io);
            return Task.FromResult(0);
        });

        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);

        var io = await seen.Task.WaitAsync(Patience.Token);
        Assert.Equal((FakeSites.Garden, FakeSites.Mount + "/work/w", FakeSites.Home + "/.work"), (io.Site, io.WorkingFolder.Text, io.Environment["WORK_HOME"]));
        var record = rig.Record();
        Assert.Equal(FakeSites.Garden, Rig.Body(record.First(Rig.Written(RunOpened, id)))["site"]!.GetValue<string>());
        Assert.Contains("\"/work/w\"", record.First(Rig.Written(Requested, id)).Message.Body);
        Assert.DoesNotContain(record, m => m.Message.Subject == id && m.Message.Body.Contains(FakeSites.Mount, StringComparison.Ordinal));

        // A script typed in its terminal goes to that system's shell, in the same folder.
        var script = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("bash", (io, _) =>
        {
            script.TrySetResult(io);
            return Task.FromResult(0);
        });
        var ended = new TaskCompletionSource<CommandUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(await rig.Service.TerminalAsync(id, "one", "run", null, null, "tool a && tool b", new(),
            update => { if (update.Phase > CommandPhase.Running) ended.TrySetResult(update); }, default).WaitAsync(Patience.Token));
        Assert.Equal((CommandPhase.Exited, "bash -c \"tool a && tool b\""), ((await ended.Task.WaitAsync(Patience.Token)).Phase, (await ended.Task).Line));
        var ran = await script.Task;
        Assert.Equal((FakeSites.Garden, FakeSites.Mount + "/work/w", "tool a && tool b"), (ran.Site, ran.WorkingFolder.Text, ran.Arguments[^1]));
    }

    [Fact]
    public async Task A_server_started_in_the_terminal_runs_until_the_person_stops_it()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        rig.Processes.Register("serve", async (_, until) =>
        {
            await Task.Delay(Timeout.Infinite, until);
            return 0;
        });
        await rig.Files.CreateFolderAsync(FilePath.Parse("/served"));
        var (id, _) = await rig.Start("build it", folder: "/served", until: SessionState.WaitingOnPerson);
        var (running, ended) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource<CommandUpdate>(TaskCreationOptions.RunContinuationsAsynchronously));
        Task<bool> Press(string key, string verb) => rig.Service.TerminalAsync(id, key, verb, verb == "run" ? ["serve"] : null, "one", null, new(), update =>
        {
            if (update.Phase == CommandPhase.Running) running.TrySetResult();
            if (update.Phase > CommandPhase.Running) ended.TrySetResult(update);
        }, default).WaitAsync(Patience.Token);
        Assert.True(await Press("one", "run"));
        await running.Task.WaitAsync(Patience.Token);

        for (var half = 0; half < 6; half++)
        {
            rig.Clock.Now += FakeClock.Lease / 2;
            await rig.Call(Context, id);
        }
        Assert.False(ended.Task.IsCompleted);

        Assert.True(await Press("two", "cancel"));
        Assert.Equal(CommandPhase.Stopped, (await ended.Task.WaitAsync(Patience.Token)).Phase);
    }

    [Theory]
    [InlineData(FakeSites.Garden)]
    [InlineData(null)]
    public async Task A_door_is_told_the_system_its_caller_is_on(string? site)
    {
        var driver = new Scripted(Rig.Provider) { Accounts = Signs() };
        var settings = JsonNode.Parse(Rig.Machine())!;
        var account = JsonNode.Parse("""{ "name": "day", "env": { "WORK_HOME": "/day" } }""")!;
        if (site is not null) account["site"] = site;
        settings["accounts"] = new JsonObject { ["scripted"] = new JsonArray(account) };
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        rig.Processes.Sites = new();
        var (id, _) = await rig.Start("build it");
        var act = (await rig.Until(m => m.Message.Kind == Act(Session.HandBack) && m.Message.Subject == id))[^1].Message;
        Assert.Equal(site, (act.Attrs["site"] as Daoris.Kernel.Value.Text)?.V);
    }

    [Fact]
    public async Task What_the_person_installed_while_Daoris_is_open_is_found_by_the_next_command()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        await rig.Files.CreateFolderAsync(FilePath.Parse("/tools"));
        var (id, _) = await rig.Start("build it", folder: "/tools", until: SessionState.WaitingOnPerson);
        async Task<IReadOnlyDictionary<string, string>> Given(string key)
        {
            var seen = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
            rig.Processes.Register("tool", (io, _) => { seen.TrySetResult(io); return Task.FromResult(0); });
            var finished = new TaskCompletionSource<CommandUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.True(await rig.Service.TerminalAsync(id, key, "run", ["tool"], null, null, new(),
                update => { if (update.Phase > CommandPhase.Running) finished.TrySetResult(update); }, default).WaitAsync(Patience.Token));
            Assert.Equal(CommandPhase.Exited, (await finished.Task.WaitAsync(Patience.Token)).Phase);
            return (await seen.Task.WaitAsync(Patience.Token)).Environment;
        }
        rig.Person = new Dictionary<string, string> { ["PATH"] = "/before", ["USERPROFILE"] = "/people/me" };
        Assert.Equal("/before", (await Given("one"))["PATH"]);
        rig.Person = new Dictionary<string, string> { ["PATH"] = "/after", ["USERPROFILE"] = "/people/me" };
        var next = await Given("two");
        Assert.Equal(("/after", "/people/me"), (next["PATH"], next["USERPROFILE"]));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("hill:1", "hill:1", true)]
    [InlineData(null, "hill:1", false)]
    [InlineData("hill:1", null, false)]
    [InlineData("hill:1", "hill:2", false)]
    public void The_providers_own_session_is_taken_up_again_only_where_it_is_kept(string? before, string? now, bool warm)
    {
        var cast = new Cast(Rig.Provider, "asked");
        var given = new Given(1, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, Empty, cast, Empty, "", "") { Site = now };
        var card = new Scripted(Rig.Provider, resumes: true).Describe();
        var session = new Session("s")
        {
            Entries = [new(1, Entry.Instructions, ""), new(2, Entry.Brief, "go"), new(3, Entry.Message, "next", From: Person)],
            Delivered = [1, 2], Waiting = [3],
        };
        session = Session.Fold(session, new SessionFact.RunOpened("s", 1, cast, "m", Opening.Cold, card.Seeding, [new(1, 2)], 32_000, 8) { Site = before, Seeded = true });

        var seed = Assert.IsType<RunPlan.Seed>(RunPlan.Decide(session, card, given, 0));

        Assert.Equal((warm ? Opening.Warm : Opening.Cold, warm ? "m" : null, now), (seed.Opened.How, seed.Start.Mark, seed.Opened.Site));
        Assert.Equal(warm ? 0 : 2, seed.Start.Window.Length);
    }

    [Fact]
    public async Task What_goes_to_a_run_at_a_site_is_named_as_it_is_there_and_what_comes_back_as_it_is_here()
    {
        await using var rig = await Rig.Open();
        var there = new SitePaths(FakeSites.Garden, FakeSites.Home, [new(FakeSites.Kept, ""), new("", FakeSites.Mount)]);
        var machine = new RunMachine(rig.Window, new(), default, new(rig.RuntimeHandle, rig.Clock, Rig.Ending, rig.Backoff), _ => { },
            (_, _) => Task.FromResult<GroupUsage?>(null), StringComparer.Ordinal, path => path, site: _ => Task.FromResult(
                new CallResult<ProgramEnvironment>(null, Value: new(new Dictionary<string, string>(), StringComparison.Ordinal) { Site = there })));
        var start = new RunStart("s", 1, new(Rig.Provider), OwnRules.Free, ImmutableSortedDictionary<string, RunDoor>.Empty, [], null, null, "/work", Empty.Add("WORK_HOME", "~/.work"));
        var picture = new Entry(1, Entry.Message, "look", From: Person) { Images = [new("a.png", "image/png", "/work/.daoris/a.png", default)] };

        start = await machine.ForSiteAsync(start, Patience.Token);

        Assert.Equal(("/mnt/here/work", "/people/me/.work"), (start.Folder, start.Env["WORK_HOME"]));
        Assert.Equal("/mnt/here/work/.daoris/a.png", Assert.Single(machine.ForSite(picture).Images!).Path);
        Assert.Equal(["/work/out.txt", "/hill/people/me/out.txt", "out.txt"],
            new[] { "/mnt/here/work/out.txt", "/people/me/out.txt", "out.txt" }.Select(machine.FromSite));
    }

    [Fact]
    public async Task A_run_at_a_site_starts_with_what_the_host_adds_for_its_folder_over_what_the_driver_built()
    {
        await using var rig = await Rig.Open();
        var there = new SitePaths(FakeSites.Garden, FakeSites.Home, [new(FakeSites.Kept, ""), new("", FakeSites.Mount)]);
        RunMachine.Registration request = null!;
        var asked = new List<(string? Site, string Folder, string? Set)>();
        var machine = new RunMachine(rig.Window, new(), default, new(rig.RuntimeHandle, rig.Clock, Rig.Ending, rig.Backoff),
            item => request = (RunMachine.Registration)item, (_, _) => Task.FromResult<GroupUsage?>(null), StringComparer.Ordinal, path => path, site: _ => Task.FromResult(
                new CallResult<ProgramEnvironment>(null, Value: new(new Dictionary<string, string>(), StringComparison.Ordinal) { Site = there })),
            forFolder: (_, system, folder, variables, _, _) =>
            {
                asked.Add((system.Site?.Id, folder, variables.GetValueOrDefault("SET")));
                return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(variables) { ["ADDED"] = "last" });
            });
        var start = machine.StartAsync("probe", [], "/mnt/here/work", new Dictionary<string, string> { ["SET"] = "driver" }, default, Patience.Token);
        await machine.RegisterAsync(request, new Session("s"), 1, _ => Task.CompletedTask);
        using var streams = (await start.WaitAsync(Patience.Token)).Value?.Streams;

        Assert.Equal([(FakeSites.Garden, "/work", "driver")], asked);
        var sent = rig.Store.Broadcasts(0, long.MaxValue).Last(m => m.Kind == HalProtocol.Start);
        Assert.Equal(Value.List(["ADDED=last", "SET=driver"]), rig.Store.Get(sent.Seq)!.Message.Attrs[HalProtocol.AttrNames.Env]);
    }

    [Theory]
    [InlineData(127, "probe is not installed at Hill: Garden")]
    [InlineData(126, "probe did not run at Hill: Garden: cannot open the folder")]
    [InlineData(-1, "probe did not run at Hill: Garden: cannot open the folder")]
    [InlineData(1, "end of stream")]
    public async Task A_program_that_never_ran_at_its_site_is_told_by_its_name_and_the_sites(int code, string why)
    {
        await using var rig = await Rig.Open();
        var there = new SitePaths(FakeSites.Garden, FakeSites.Home, [new("", FakeSites.Mount)]) { Name = "Hill: Garden" };
        RunOpening opening = null!;
        var machine = new RunMachine(rig.Window, new(), default, new(rig.RuntimeHandle, rig.Clock, Rig.Ending, rig.Backoff),
            _ => opening.Report(new Report.RunEnded("end of stream", code, ["cannot open the folder"])),
            (_, _) => Task.FromResult<GroupUsage?>(null), StringComparer.Ordinal, path => path, site: _ => Task.FromResult(
                new CallResult<ProgramEnvironment>(null, Value: new(new Dictionary<string, string>(), StringComparison.Ordinal) { Site = there })));
        var cast = new Cast(Rig.Provider);
        var start = new RunStart("s", 1, cast, OwnRules.Free, ImmutableSortedDictionary<string, RunDoor>.Empty, [], null, null, "/work", Empty);
        var sent = new List<object>();
        opening = new(new("s", 1, cast, null, Opening.Cold, Seeding.Native, [], 100, 0), sent.Add, machine);

        await opening.StartAsync(new(new Session("s").Assemble(), opening.Opened, start), new Scripted(Rig.Provider, probe: true), Patience.Token);

        Assert.Equal(why, Assert.IsType<Report.RunEnded>(Assert.Single(sent)).Reason);
        Assert.Contains("Hill: Garden does not reach '//far/x'", Assert.Throws<HalFault>(() =>
            new ProgramEnvironment(Empty, StringComparison.Ordinal) { Site = there with { Roots = [new("C:", "/c")] } }.Folder("//far/x")).Message);
    }
}
