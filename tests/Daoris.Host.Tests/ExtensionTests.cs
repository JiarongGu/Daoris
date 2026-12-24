using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Extension;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

/// <summary>Drivers that join a start the way every build's and plugin's do.</summary>
sealed class Drives(params IDriver[] drivers) : IExtension<IReadOnlyList<IDriver>>
{
    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => drivers.Aggregate(current, (all, one) => all.With(one));
}

/// <summary>One extension whose turn the test writes.</summary>
sealed class Turn<T>(Func<T, Start, T> extend) : IExtension<T>
{
    public Turn(Func<T, T> extend) : this((current, _) => extend(current)) { }
    public T Extend(T current, Start start) => extend(current, start);
}

/// <summary>A service that opens as the test writes. Unless told otherwise it reads its own requests and nothing else.</summary>
sealed class Attached(Service member, Func<Handle, Task<Task>>? open = null) : IExtension<IReadOnlyList<IService>>, IService
{
    public readonly ConcurrentQueue<Handle> Handles = new();
    public Service Member => member;
    public IReadOnlyList<IService> Extend(IReadOnlyList<IService> current, Start start) => [.. current, this];

    public async Task<Task> OpenAsync(Handle handle, CancellationToken until)
    {
        Handles.Enqueue(handle);
        if (open is not null) return await open(handle);
        await handle.DeclareAndJoinAsync(member.Name, member.Served, 1, FakeClock.Lease, until: until);
        return Serve();
        async Task Serve()
        {
            while (await handle.ReadAsync() is { } read) await handle.Acknowledge(read.Receipt, new(Done, read.Message.Message.Subject) { Text = member.Name });
        }
    }
}

public sealed class ExtensionTests : PluginFixture
{
    [Fact]
    public async Task Extensions_take_their_turns_in_a_held_home_by_contract_and_before_its_record_opens()
    {
        List<string> order = [];
        List<Task<IDisposable>> holds = [];
        T Note<T>(string name, T current)
        {
            holds.Add(home.HoldAsync());
            Assert.False(File.Exists(Path.Combine(home.Folder, "record.db")));
            order.Add(name);
            return current;
        }
        IExtension[] Parts(string name) => [
            new Turn<IReadOnlyList<IService>>((current, _) => Note(name + " services", current)),
            new Turn<IReadOnlyList<Plugins.IPluginDriver>>((current, _) => Note(name + " formats", current)),
            new Turn<IReadOnlyList<IDriver>>((current, _) => Note($"{name} drivers after {string.Join(' ', current.Select(d => d.Describe().Provider))}", current)),
            new Turn<IPlatform>((current, start) => Note($"{name} platform", start == new Start(home.Path.Text, clock) ? current : throw new InvalidOperationException())),
        ];
        await Install("first", Parts("first"));
        await Install("second", Parts("second"));
        await Open();
        foreach (var attempt in holds) await Assert.ThrowsAsync<IOException>(() => attempt);
        Assert.Equal(["first platform", "second platform", "first drivers after scripted", "second drivers after scripted",
            "first formats", "second formats", "first services", "second services"], order);
    }

    // The system a test's plugin puts in place of the build's.
    sealed class OtherPlatform(IPlatform system, ILoad load) : IPlatform, IPaths
    {
        public IPaths Paths => this;
        public ILoad Load => load;
        public IFiles Files => system.Files;
        public IProcesses Processes => system.Processes;
        public IReadOnlyDictionary<string, string> ProgramEnvironment => new Dictionary<string, string> { ["PATH"] = "/other" };
        public FilePath ResolveHome(string? folder) => throw new InvalidOperationException("The home is found before any plugin.");
        public int? Enter(IReadOnlyList<string> arguments) => throw new InvalidOperationException("The entry has already run.");
        public string Folder(string text) => text == "here" ? "/work" : system.Paths.Folder(text);
        public StringComparer FolderComparer => system.Paths.FolderComparer;
        public FilePath FromSystem(string text) => system.Paths.FromSystem(text);
        public string ToSystem(FilePath path) => system.Paths.ToSystem(path);
    }

    [Fact]
    public async Task The_services_and_a_seat_stand_on_an_installed_platform_and_the_home_on_the_builds()
    {
        await Install("machine", new Turn<IPlatform>(current => new OtherPlatform(current, new FakeLoad(clock) { Processors = 3 })));
        var client = Connect();
        JsonElement machine = default;
        // The first reading is taken once a window looks at the machine.
        while (machine.ValueKind != JsonValueKind.Object)
            foreach (var row in (await client.Ask(new("open", "home", Machine: true))).GetProperty("snapshot").GetProperty("rows").EnumerateArray())
                if (row.GetProperty("id").GetString() == "machine" && row.TryGetProperty("machine", out var read)) machine = read;
        Assert.Equal(3, machine.GetProperty("processors").GetInt32());
        Assert.Equal("/work", (await client.Press("home", "folder", new { path = "here" })).GetProperty("folder").GetString());
        await Disconnect(client);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_platform_ends_the_start_with_the_record_closed_and_leaves_it_removable(bool altered)
    {
        await Install("machine", new Turn<IPlatform>((_, _) => throw new InvalidOperationException("no such device")));
        if (altered)
            await files.WriteWholeAsync(home.Path / "extensions/machine" / (await host.Extensions.ListAsync())[0].Content / "it.dll", "other"u8.ToArray());
        var refused = await Assert.ThrowsAsync<ExtensionException>(() => host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token).WaitAsync(bound.Token));
        Assert.Contains(altered ? "not the ones installed" : "no such device", refused.InnerException!.Message);
        Assert.False(File.Exists(Path.Combine(home.Folder, "record.db")));
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var told = new Catalogue(language).Describe(refused);
            Assert.Contains(refused.InnerException.Message, told);
            Assert.EndsWith("daoris-host extension remove machine", told);
        }
        await host.Extensions.RemoveAsync("machine");
        await Open();
    }

    async Task<string?> AskGarden(HostWindow window) =>
        (await window.CallAsync(Request("act.garden@1", "bed")).WaitAsync(bound.Token)).Reply?.Message.Text;

    [Fact]
    public async Task A_driver_or_service_that_cannot_take_its_place_is_left_out_and_named_and_the_rest_starts()
    {
        await Install("throws", new Turn<IReadOnlyList<IDriver>>((_, _) => throw new InvalidOperationException("no licence")));
        await Install("doubles", new Turn<IReadOnlyList<IDriver>>(current => [.. current, new Scripted("scripted")]));
        await Install("takes", new Attached(new("clerk", [], [Act("claim")], [])));
        await Install("hides", new Attached(new("config", [], ["act.hide@1"], [])));
        await Install("forgets", new Turn<IReadOnlyList<IService>>((_, _) => null!));
        await Install("works", new Drives(new Scripted("second")), new Attached(Garden));
        var window = await Open();
        var listed = await Listed();
        Assert.Equal(["throws Failed", "doubles Failed", "takes Failed", "hides Failed", "forgets Failed", "works Running drivers/second services/garden"],
            listed.Select(Shape));
        foreach (var (entry, why) in listed.Zip(["no licence", "scripted", Act("claim"), "config", "nothing"])) Assert.Contains(why, entry.Problem);
        Assert.Null(listed[^1].Problem);
        await Joined("garden");
        Assert.Equal("garden", await AskGarden(window));
        await StartSession(window);
        await Written(TurnRan);
    }

    [Fact]
    public async Task An_extension_that_fails_in_one_part_leaves_none_of_its_others_in_the_system()
    {
        await Install("half", new Drives(new Scripted("half")), new Attached(Garden),
            new Turn<IReadOnlyList<Daoris.Views.DisplaySource>>((_, _) => throw new InvalidOperationException("no licence")));
        // One that builds on what came before it finds the system without the one that failed.
        string[] seen = [];
        await Install("after", new Turn<IReadOnlyList<IDriver>>(current => { seen = [.. current.Select(d => d.Describe().Provider)]; return [.. current, new Scripted("second")]; }));
        var composed = await Composition.ComposeAsync(home, host.Extensions, [new Drives(new Scripted("scripted"))], clock, bound.Token);
        Assert.Equal(["scripted", "second"], composed.Drivers.Select(d => d.Describe().Provider));
        Assert.Empty(composed.Services);
        Assert.Equal(["scripted"], seen);
        Assert.Equal(["half Failed", "after Running drivers/second"], composed.Extensions.Select(Shape));
        Assert.Equal("no licence", composed.Extensions[0].Problem);
    }

    [Fact]
    public async Task An_extension_that_brings_the_platform_and_fails_in_another_part_ends_the_start()
    {
        await Install("machine", new Turn<IPlatform>(current => new OtherPlatform(current, new FakeLoad(clock))),
            new Turn<IReadOnlyList<IDriver>>((_, _) => throw new InvalidOperationException("no licence")));
        var refused = await Assert.ThrowsAsync<ExtensionException>(() => Composition.ComposeAsync(home, host.Extensions, [], clock, bound.Token));
        Assert.Equal(("machine", "no licence"), (refused.Extension, refused.InnerException!.Message));
    }

    [Theory]
    [InlineData("opening", "out of seed")]
    [InlineData("reading", "out of seed")]
    [InlineData("ending", "ended before Daoris")]
    public async Task A_service_that_fails_is_detached_and_named_and_takes_nothing_else_with_it(string when, string why)
    {
        var fall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Attached(Garden, async _ =>
        {
            if (when != "opening") return fall.Task;
            await fall.Task;
            throw new InvalidOperationException("not reached");
        });
        await Install("falls", service);
        var window = await Open();
        Assert.Equal("falls Running services/garden", Shape(Assert.Single(await Listed())));
        if (when == "ending") fall.SetResult(); else fall.SetException(new InvalidOperationException("out of seed"));
        var fallen = Assert.Single(await Listed());
        Assert.Equal(ExtensionState.Failed, fallen.State);
        Assert.Contains(why, fallen.Problem);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => Assert.Single(service.Handles).SendAsync(new("note@1", "bed")));
        await StartSession(window);
        await Written(TurnRan);
        Assert.False(running.IsCompleted);
    }

    [Fact]
    public async Task A_fallen_service_is_opened_again_and_whoever_asked_meanwhile_is_served_or_told_it_is_not_there()
    {
        var broken = false;
        await Install("works", new Attached(Garden, async handle =>
        {
            await handle.DeclareAndJoinAsync("garden", Garden.Served, 1, FakeClock.Lease);
            if (broken) throw new InvalidOperationException("out of seed");
            return Serve();
            async Task Serve()
            {
                while (await handle.ReadAsync() is { } read)
                {
                    if (read.Message.Message.Subject == "frost") throw new InvalidOperationException("frozen");
                    await handle.Acknowledge(read.Receipt, new(Done, read.Message.Message.Subject) { Text = "garden" });
                }
            }
        }));
        var window = await Open();
        async Task<(ExtensionState, string?)> State()
        {
            var now = Assert.Single(await Listed());
            return (now.State, now.Problem);
        }
        Task<Answer> Ask(string subject) => window.CallAsync(Request("act.garden@1", subject)).WaitAsync(bound.Token);
        async Task Pause(int failures)
        {
            var span = policy.Backoff * (1 << failures - 1);
            await clock.UntilWaiting(clock.Now + span, bound.Token);
            clock.Now += span;
        }
        Assert.Equal((ExtensionState.Running, null), await State());
        await Joined("garden");

        // What it had begun is told as interrupted and never done again. What came while it was gone waits for it.
        Assert.Equal(Kinds.Interrupted, (await Ask("frost")).Word);
        Assert.Equal((ExtensionState.Failed, "frozen"), await State());
        var meanwhile = Ask("bed");
        await Pause(1);
        Assert.Equal("garden", (await meanwhile).Reply?.Message.Text);
        await Pause(1);   // it is back once it has read for as long as it was gone
        Assert.Equal((ExtensionState.Running, null), await State());

        // It falls again and again, and nobody is left to wait for it, whatever deadline they gave.
        broken = true;
        Assert.Equal(Kinds.Interrupted, (await Ask("frost")).Word);
        var left = Ask("bed");
        for (var failures = 1; failures < ExtensionService.Unreliable; failures++) await Pause(failures);
        const string why = "no one reads act.garden@1 now: the service garden is not running. out of seed";
        foreach (var told in new[] { await left, await Ask("bed") }) Assert.Equal((Kinds.Refused, why), (told.Word, told.Reason));

        // Mended, it comes back by itself.
        broken = false;
        await Pause(ExtensionService.Unreliable);
        Answer served;
        while ((served = await Ask("bed")).Reply is null) await Task.Yield();
        Assert.Equal("garden", served.Reply.Message.Text);
    }

    [Fact]
    public async Task A_press_an_interceptor_changed_is_still_the_same_press_when_it_is_tried_again()
    {
        await Install("edits", new Attached(new("edits", [], [], []), async handle =>
        {
            await handle.InterceptAsync("edits.gate", [Runtime.Protocol.RuntimeProtocol.Start], 1, FakeClock.Lease);
            return Edit();
            async Task Edit()
            {
                while (await handle.ReadAsync() is { } read)
                    await handle.Change(read.Receipt, read.Message.Message with { Body = "build it gently" });
            }
        }));
        var window = await Open();
        await Joined("edits.gate");
        Task<Views.PressReply> Begin(string text) => Press(window, "home", "start", new { role = "builder", folder = "/work", text }, "once");
        var first = await Begin("build");
        Assert.NotNull(first.Session);
        Assert.Equal(first, await Begin("build"));
        Assert.Equal("views.operationConflict", (await Begin("build it gently")).Refusal?.Words.Key);   // the changed words are not what was pressed
        await Written(TurnRan);
        Assert.Contains("build it gently", Assert.Single(driver.Turns).Input.Text);
    }

    [Fact]
    public async Task A_reopened_record_gives_each_service_a_fresh_handle_over_the_same_composition()
    {
        var turns = 0;
        var service = new Attached(Garden);
        await Install("works", service, new Turn<IReadOnlyList<IDriver>>(current => { turns++; return current; }));
        var first = await Open();
        await Joined("garden");
        failures = 2;
        await StartSession(first);
        var next = await windows.Reader.ReadAsync(bound.Token);
        await Joined("garden");
        Assert.Equal("garden", await AskGarden(next));
        Assert.Equal(1, turns);
        Assert.Equal(2, service.Handles.Select(h => h.Consumer).Distinct().Count());
    }

    [Fact]
    public async Task An_edit_while_Daoris_is_open_is_told_at_once_and_takes_part_from_the_next_start()
    {
        await Install("old", new Attached(Garden));
        var window = await Open();
        await Joined("garden");
        var bed = new Attached(new("bed", [], ["act.bed@1"], []));
        var folder = await Place("new", bed);
        var installed = await Press(window, "extensions", "install", new { path = folder });
        Assert.Equal(("extensions.done.install", "new"), (installed.Outcome?.Key, installed.Outcome?.Args?["name"]));
        Assert.Equal(["old Running services/garden", "new Next services"], (await Listed()).Select(Shape));
        Assert.Equal("extensions.done.remove", (await Press(window, "extensions", "remove", new { name = "old" })).Outcome?.Key);
        Assert.Equal(["old Leaving services/garden", "new Next services"], (await Listed()).Select(Shape));
        Assert.Contains("There is new.", (await Press(window, "extensions", "remove", new { name = "old" })).Refusal?.Text);
        Assert.Equal("garden", await AskGarden(window));
        Assert.Empty(bed.Handles);
        await Quit();
        await Open();
        Assert.Equal("new Running services/bed", Shape(Assert.Single(await Listed())));
        await Joined("bed");
    }

    [Fact]
    public async Task An_extension_turned_off_runs_to_the_end_of_this_start_and_waits_on_the_list_for_the_person()
    {
        await Install("works", new Attached(Garden));
        var window = await Open();
        await Joined("garden");
        Assert.Equal("extensions.done.disable", (await Press(window, "extensions", "disable", new { name = "works" })).Outcome?.Key);
        Assert.Equal(["works Leaving services/garden", "works Off services"], (await Listed()).Select(Shape));
        Assert.Equal("garden", await AskGarden(window));
        await Quit();
        window = await Open();
        Assert.Equal("works Off services", Shape(Assert.Single(await Listed())));
        Assert.Equal("extensions.done.enable", (await Press(window, "extensions", "enable", new { name = "works" })).Outcome?.Key);
        Assert.Equal("works Next services", Shape(Assert.Single(await Listed())));
        await Quit();
        await Open();
        Assert.Equal("works Running services/garden", Shape(Assert.Single(await Listed())));
        await Joined("garden");
    }

    [Fact]
    public async Task A_service_that_outlives_its_handle_is_named_and_cannot_hold_the_quit()
    {
        await Install("lingers", new Attached(Garden, _ => Task.FromResult(new TaskCompletionSource().Task)));
        await Open();
        await Listed();
        quit.Cancel();
        await clock.UntilWaiting(clock.Now + ExtensionService.Grace, bound.Token);
        clock.Now += ExtensionService.Grace;
        var failure = await Assert.ThrowsAsync<TimeoutException>(() => running.WaitAsync(bound.Token));
        running = Task.CompletedTask;
        Assert.Contains("garden", failure.Message);
        using var held = await home.HoldAsync();   // the core drained all the same
    }

    // Configuration turns the cast down itself where the provider has accounts, and leaves it to the runtime where it has none.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_session_whose_driver_was_removed_says_so_and_goes_on_once_it_is_back(bool accounts)
    {
        if (accounts)
            await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
                {"version":1,"accounts":{"scripted":[{"name":"day","env":{}}]},"defaults":{"cast":{"provider":"scripted"}}}
                """u8.ToArray());
        var orchard = driver;
        driver = new("unused");
        await Install("orchard", new Drives(orchard));
        var window = await Open();
        var id = await StartSession(window);
        var row = $"session/{id}";
        await Written(TurnRan);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("send")));
        Assert.Null((await Press(window, row, "send", new { text = "then water it" })).Refusal);
        await Quit();
        await host.Extensions.RemoveAsync("orchard");

        window = await Open();
        var stopped = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Evidence.Why is not null));
        Assert.Equal(("views.stopped.driver", "scripted", "views.needDriver"),
            (stopped.Detail?.Key, stopped.Detail?.Args?["provider"], stopped.Evidence.Reason?.Key));
        Assert.Null(stopped.Evidence.Close);
        Assert.Equal(["resume", "move", "split"], stopped.Acts);
        Assert.Equal([("views.entry.continue", ""), ("views.entry.message", "then water it")], stopped.Queue?.Select(q => (q.Author.Key, q.Text)));   // the turn it was cut off in, then what the person added
        var preview = await Press(window, "home", "preview", new { role = "builder" });
        Assert.Equal(("views.needDriver", null), (preview.Preview?.Missing?.Key, preview.Refusal));
        if (accounts)   // where it has none, the resume is taken and the session stops again
        {
            var early = (await Press(window, row, "resume")).Refusal;
            Assert.Equal(("views.needDriver", null), (early?.Words.Key, early?.Text));
        }

        await Quit();
        await Install("orchard", new Drives(orchard));
        window = await Open();
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("resume")));
        Assert.Null((await Press(window, row, "resume")).Refusal);
        Assert.Equal(id, (await Written(TurnRan)).Message.Subject);
        Assert.Contains(orchard.Starts.Last().Window, e => e is { Kind: Runtime.Entry.Brief, Text: "build" });
        orchard.Current.End("yielded");
        Assert.Equal(id, (await Written(TurnRan)).Message.Subject);
        Assert.Equal(["build", "continue", "then water it"], orchard.Turns.Select(t => t.Input.Text));
        Assert.Empty(driver.Starts);   // the build's own driver was there all along, and was never given the work
    }

    [Fact]
    public async Task What_a_removed_service_answered_is_refused_and_not_left_waiting()
    {
        await Install("works", new Attached(Garden));
        var window = await Open();
        await Joined("garden");
        Assert.Equal("garden", await AskGarden(window));
        await Quit();
        await host.Extensions.RemoveAsync("works");
        window = await Open();
        var answer = await window.CallAsync(Request("act.garden@1", "bed")).WaitAsync(bound.Token);
        Assert.Equal((Kinds.Refused, "no taking group reads act.garden@1"), (answer.Word, answer.Reason));
    }

    [Fact]
    public void Whatever_keeps_a_cast_from_running_has_words_in_each_language()
    {
        Unfit[] all = [.. Enum.GetValues<Obstacle>().Where(o => o is not (Obstacle.Ask or Obstacle.Refuse)).Select(o => new Unfit(new("orchard"), o, "")),
            .. OwnRules.Classes.Select(act => new Unfit(new("orchard"), Obstacle.Refuse, "", act))];
        foreach (var language in new[] { "en", "zh-Hans" })
            Assert.All(all.Select(Views.Words.Needs), words => Assert.NotEqual(words.Key, new Catalogue(language).Say(words)));
    }

    [Fact]
    public async Task Settings_shows_what_a_plugin_with_no_display_does_now_beside_what_it_says_it_can()
    {
        const string garden = "act.garden@1", orchard = "act.orchard@1";
        var standing = new TaskCompletionSource<(Handle Service, Handle Gate)>(TaskCreationOptions.RunContinuationsAsynchronously);
        // It says it answers two kinds and takes one of them.
        var own = driver;
        driver = new("unused");
        await Install("warden", new Drives(own), new Attached(new("warden", [], [garden, orchard], []), async handle =>
        {
            await handle.DeclareAndJoinAsync("garden", [garden], 1, FakeClock.Lease);
            var gate = await handle.OpenAsync(Attrs.None, "*");
            await gate.InterceptAsync("warden.gate", [garden], 1, FakeClock.Lease);
            standing.SetResult((handle, gate));
            return Serve();
            async Task Serve()
            {
                while (await handle.ReadAsync() is { } read) await handle.Acknowledge(read.Receipt, new(Done, read.Message.Message.Subject));
            }
        }));
        var window = await Open();
        var (service, gate) = await standing.Task.WaitAsync(bound.Token);
        Views.ExtensionLayer[] Layers() => [.. Assert.Single(window.Open(new("settings")).Snapshot!.Rows.Single(r => r.Id == "extensions").Extensions!).Layers];
        async Task<Views.LayerNow> Look()
        {
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == "extensions" && r.Extensions!.Any(e => e.Layers.Count == 2)), "settings");
            await window.SampleAsync(bound.Token);
            return Layers().Single(l => l.Contract == "services").Now!;
        }
        static string[] Told(Views.LayerNow now) => [.. now.Stands.Select(s => $"{s.Does} {string.Join(' ', s.Kinds)} {s.InHand} {s.Waiting} {s.Had}")];

        var now = await Look();
        Assert.True(now.Attached);
        Assert.Equal([$"Intercepts {garden} 0 0 0", $"Takes {garden} 0 0 0"], Told(now));
        Assert.Equal([orchard], now.Untaken);
        int Turns() => Layers().Single(l => l.Contract == "drivers").Now!.Turns;
        Assert.Equal(0, Turns());
        await StartSession(window);
        await Written(TurnRan);
        do await Look(); while (Turns() != 1);
        own.Current.End("yielded");
        do await Look(); while (Turns() != 0);

        // One in its hand and one behind it. The service behind has had neither.
        var first = window.CallAsync(Request(garden, "bed"));
        var held = (await gate.ReadAsync(bound.Token))!;
        var second = window.CallAsync(Request(garden, "shed"));
        while (Told(now = await Look())[0] != $"Intercepts {garden} 1 1 1") await Task.Yield();
        Assert.Equal(($"Takes {garden} 0 0 0", (DateTimeOffset?)clock.Now), (Told(now)[1], now.Stands[0].LastAt));
        await gate.Acknowledge(held.Receipt);
        await first.WaitAsync(bound.Token);

        // The gate leaves and the service stays. What nobody looks at is not kept for the next to come.
        await gate.DisposeAsync();
        await second.WaitAsync(bound.Token);
        Assert.Equal([$"Takes {garden} 0 0 2"], Told(await Look()));
        window.Open(new("home"));
        Assert.All(Layers(), layer => Assert.Null(layer.Now));

        // Gone with its handle, though its group still stands in the record for the next to join.
        await service.DisposeAsync();
        now = await Look();
        Assert.False(now.Attached);
        Assert.Empty(now.Stands);
        Assert.Equal([garden, orchard], now.Untaken);
    }

    [Fact]
    public async Task A_plugin_with_no_display_drives_serves_follows_and_stands_before_other_services()
    {
        const string garden = "act.garden@1", start = Runtime.Protocol.RuntimeProtocol.Start;
        var second = new Scripted("second");
        var followed = Channel.CreateUnbounded<string>();
        var standing = new TaskCompletionSource<(Handle Gate, Handle Guest)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inHand = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Install("warden", new Drives(second), new Attached(new("warden", [], [garden], []), async handle =>
        {
            try
            {
                // Follows: it reads what was admitted and holds nobody up.
                await handle.DeclareAndJoinAsync("warden.follows", [garden], fromStart: false);
                // Registers further consumers of its own while it runs, each with its own reading.
                var gardener = await handle.OpenAsync(Attrs.None, "*");
                await gardener.DeclareAndJoinAsync("garden", [garden], 1, FakeClock.Lease);
                var gate = await handle.OpenAsync(Attrs.None, "*");
                await gate.InterceptAsync("warden.gate", [garden, start], 1, FakeClock.Lease);
                var guest = await handle.OpenAsync(Attrs.None, garden);
                var fenced = Rules.ToJson(new(0, Effect.Deny, new Match(garden,
                    [new Test("consumer.id", Op.Eq, Value.Of(guest.Consumer)), new Test("msg.subject", Op.Eq, Value.Of("meadow"))])));
                await handle.SendAdmittedAsync(new(Kinds.ConditionRegister, "warden") { Body = $$"""{"origin":"warden","conditions":[{{fenced}}]}""" });
                standing.SetResult((gate, guest));
                return Task.WhenAll(Follow(handle), Serve(gardener), Guard(gate));
            }
            catch (Exception e)
            {
                standing.TrySetException(e);
                throw;
            }
        }));

        async Task Follow(Handle by)
        {
            while (await by.ReadAsync(watches: true) is { } read) followed.Writer.TryWrite(read.Message.Message.Subject);
        }

        async Task Serve(Handle by)
        {
            while (await by.ReadAsync() is { } read)
            {
                var m = read.Message.Message;
                await by.Acknowledge(read.Receipt, new(Done, m.Subject) { Text = $"{m.Subject}: {m.Body}, for {Services.From(read.Sender!)}" });
            }
        }

        async Task Guard(Handle by)
        {
            while (await by.ReadAsync() is { } read)
            {
                Assert.True(read.Intercepted);
                var m = read.Message.Message;
                switch (m.Subject)
                {
                    case "work": await by.Change(read.Receipt, m with { Body = "build it gently", Attrs = m.Attrs.With("provider", "second") }); break;
                    case "seedlings": await by.Change(read.Receipt, m with { Subject = "bed", Body = "a little water" }); break;
                    case "later" when read.Attempt == 1: await by.GiveBack(read.Receipt, clock.Now); break;
                    case "shed": await by.Acknowledge(read.Receipt, new(Done, m.Subject) { Text = "it is dry in there" }); break;
                    case "cellar": await by.Refuse(read.Receipt, "the cellar is shut"); break;
                    case "edge":   // it can have a sender do nothing the sender may not, and still holds the message as it was
                        var moved = await by.Change(read.Receipt, m with { Subject = "meadow" });
                        await by.Refuse(read.Receipt, $"meadow {moved.Verdict}");
                        break;
                    case "lost": inHand.SetResult(); break;
                    default: await by.Acknowledge(read.Receipt); break;
                }
            }
        }

        var window = await Open();
        Assert.Equal("warden Running drivers/second services/warden", Shape(Assert.Single(await Listed())));
        var (gate, guest) = await standing.Task.WaitAsync(bound.Token);
        Task<Answer> Ask(string subject) => window.CallAsync(Request(garden, subject) with { Body = "water" }).WaitAsync(bound.Token);
        async Task<string?> Told(string subject) => (await Ask(subject)).Reply?.Message.Text;

        Assert.Equal($"bed: water, for {Person}", await Told("bed"));
        Assert.Equal($"bed: a little water, for {Person}", await Told("seedlings"));   // still the person's act, with what the gate made of it
        Assert.Equal($"later: water, for {Person}", await Told("later"));
        var inPlace = (await Ask("shed")).Reply;
        Assert.Equal((gate.Consumer, "it is dry in there"), (inPlace?.From, inPlace?.Message.Text));
        var refused = await Ask("cellar");
        Assert.Equal((Kinds.Refused, "the cellar is shut"), (refused.Word, refused.Reason));
        Assert.Equal("meadow Denied", (await guest.CallAsync(Request(garden, "edge")).WaitAsync(bound.Token)).Reason);

        // The runtime's own requests pass it too: a session the person started goes to the driver this plugin brought.
        await StartSession(window);
        await Written(TurnRan);
        Assert.Equal("second", Assert.Single(second.Starts).Cast.Provider);
        Assert.Contains("build it gently", second.Turns.First().Input.Text);
        Assert.Empty(driver.Starts);

        // Lost with one in hand, that one is refused. The rest goes on without it.
        var lost = Ask("lost");
        await inHand.Task.WaitAsync(bound.Token);
        await gate.DisposeAsync();
        Assert.Contains("warden.gate was lost", (await lost).Reason);
        Assert.Equal($"seedlings: water, for {Person}", await Told("seedlings"));

        List<string> seen = [];
        while (seen.Count < 4) seen.Add(await followed.Reader.ReadAsync(bound.Token));
        Assert.Equal(["bed", "bed", "later", "seedlings"], seen);   // what was admitted, as it was admitted, and nothing that never got that far
    }
}
