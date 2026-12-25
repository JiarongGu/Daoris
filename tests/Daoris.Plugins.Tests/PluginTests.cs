using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Example.Paper;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Plugins.Tests;

public sealed class PluginTests : IAsyncLifetime
{
    const string Folder = "/shelf/tidy", Data = $"{Rig.Home}/plugins/tidy", Find = "plugin.tidy.notes.find", Erase = "plugin.tidy.notes.erase", Sort = "plugin.tidy.skill.sort";
    const string Tidy = """{"id":"tidy","title":"Tidy notes","skills":{"sort":"Sort {arguments} by hand, from {folder}."},"connectors":{"notes":["notes-server","two words"]}}""";
    static readonly (string, bool)[] Tools = [("find", false), ("erase", true)];
    static readonly Dictionary<string, string> Person = new() { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" };

    readonly CancellationToken until = Patience.Token;
    readonly List<ProgramIo> started = [];
    readonly Scripted driver = new(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, probe: true);
    Func<string, JsonElement, ProgramIo, Task<object>> answer = (tool, input, _) => Task.FromResult<object>($"{tool} {input.GetProperty("fruit")}");
    Rig rig = null!;
    PluginService plugins = null!;
    Task running = Task.CompletedTask;

    public async Task InitializeAsync()
    {
        rig = await Rig.Open(drivers: [driver]);
        rig.Person = Person;
        await Write("/shelf/tidy/paper.json", Tidy);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        Serve(Tools);
        await Open();
    }

    async Task Open()
    {
        plugins = await PluginService.OpenAsync(rig.Plugins, Rig.Home, [new PaperFormat()], FakeClock.Lease, rig.Clock, until);
        running = plugins.RunAsync();
    }

    public async Task DisposeAsync()
    {
        await rig.Plugins.DisposeAsync();
        await running.WaitAsync(until);
        await rig.DisposeAsync();
    }

    void Serve(params (string, bool)[] tools)
    {
        rig.Processes.Register("notes-server", async (io, killed) =>
        {
            lock (started) started.Add(io);
            return await PaperServer.Of((tool, input, at) => answer(tool, input, at), tools)(io, killed);
        });
        // The model's own program ends as its run closes. The connector is left for the end of the run's group.
        rig.Processes.Register("probe", async (_, killed) => { await driver.Closing.Task.WaitAsync(killed); return 0; });
    }

    async Task Write(string path, string text)
    {
        await rig.Files.CreateFolderAsync(FilePath.Parse(path).Parent!.Value);
        await rig.Files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text));
    }

    async Task<string?> OnDisk(string path) => await rig.Files.ReadAsync(FilePath.Parse(path)) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    Task<Message> Ask(string kind, string subject = "window", object? body = null, Attrs? attrs = null) => Reply(rig.Window, new(kind, subject)
    {
        Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = body as string ?? JsonSerializer.Serialize(body ?? new { }), Attrs = attrs ?? Attrs.None,
    });

    async Task<Message> Reply(Handle handle, Message message) =>
        (await handle.CallAsync(message, cancel: until)).Reply?.Message ?? throw new Xunit.Sdk.XunitException("no reply");

    async Task Install(string folder = Folder)
    {
        var reply = await Ask(PluginService.Install, body: new { folder, id = "tidy" });
        Assert.True(reply.Kind == Done, reply.Text);
    }

    /// <summary>An agent of the role in a repository, called through directly. Without a launch its connectors are its consumer's.</summary>
    async Task<Handle> Agent(string session, string role = "builder")
    {
        var prepared = await Ask(ConfigurationService.Prepare, session, "", Attrs.None.With("session", session).With("attempt", 1).With("role", role).With("repository", "garden"));
        return rig.Attach(Given.FromBody(prepared.Body).Consumer!.Value);
    }

    int calls;
    Message Call(string session, string door = Find, string body = """{"fruit":"苹果"}""") => new(Act(door), session)
    {
        Request = true, Key = $"{session}/{++calls}", Deadline = rig.Clock.Now + FakeClock.Lease, Body = body, Attrs = Attrs.None.With("folder", "/work/w"),
    };

    async Task<string?> Text(Handle agent, Message call, string kind = Done)
    {
        var reply = await Reply(agent, call);
        Assert.True(reply.Kind == kind, $"{reply.Kind}: {reply.Text}");
        return reply.Text;
    }

    async Task Settings(string scope, string text)
    {
        var read = ScopeReading.FromBody((await Ask(ConfigurationService.ReadScope, body: "", attrs: Attrs.None.With("scope", scope))).Body);
        var written = await Ask(ConfigurationService.Write, body: text, attrs: Attrs.None.With("scope", scope).With("replaces", read.Hash));
        Assert.True(written.Kind == ConfigurationService.Written, written.Text);
    }

    static Func<Stored, bool> Told(string state, string? connector = "notes") => m => m.Message.Kind == PluginService.State && m.Message.Subject == "tidy"
        && m.Message.Attrs["state"] == Value.Of(state) && (m.Message.Attrs["connector"] as Value.Text)?.V == connector;

    [Fact]
    public async Task A_session_calls_an_installed_connector_that_runs_and_ends_with_its_run()
    {
        await Install();
        Assert.Equal(0, rig.Processes.Alive); // Listing its tools is all an install needs it for.
        var id = await rig.Running("find it");
        driver.Current.Report(new Report.ActProposed(new(1, 1, "a"), ActClass.Door, Find, """{"fruit":"苹果"}"""));
        var first = (await rig.Until(Rig.Written(ActOutcome, id)))[^1];
        driver.Current.Report(new Report.ActProposed(new(1, 1, "b"), ActClass.Door, Find, """{"fruit":"plum"}"""));
        var second = (await rig.Until(Rig.Written(ActOutcome, id), first.Seq))[^1];

        Assert.Equal("find 苹果", Assert.IsType<SessionFact.ActEnded>(SessionFact.Read(first.Message)).Result.Text);
        Assert.Equal("find plum", Assert.IsType<SessionFact.ActEnded>(SessionFact.Read(second.Message)).Result.Text);
        Assert.Equal(("Does find", "{\"type\":\"object\"}"), (driver.Starts.Single().Doors[Find].Description, driver.Starts.Single().Doors[Find].InputSchema.GetRawText()));
        Assert.Equal(2, started.Count); // One to list its tools, one for both calls.
        var io = started[1];
        Assert.Equal(("two words", "/work/w", Folder, Data, "/tools"), (io.Arguments.Single(), io.WorkingFolder.Text, io.Environment["PAPER"], io.Environment["KEEP"], io.Environment["PATH"]));
        var launch = Rig.Body(rig.Record().Single(Rig.Written(RunOpening, id)))["launch"]!.GetValue<string>();
        var start = rig.Record().Last(m => m.Message.Kind == HalProtocol.Start).Message;
        Assert.Equal(Value.Of(launch), start.Attrs[HalProtocol.AttrNames.Group]);

        await rig.Call(Stop, id);
        await rig.Until(Told("stopped"));
        Assert.Equal(0, rig.Processes.Alive);
    }

    [Fact]
    public async Task A_skill_is_read_through_a_door_and_runs_nothing()
    {
        await Install();
        await using var agent = await Agent("a");
        Assert.Equal($"Sort the shed by hand, from {Folder}.", await Text(agent, Call("a", Sort, """{"arguments":"the shed"}""")));
        Assert.Contains("text", await Text(agent, Call("a", Sort, """{"arguments":7}"""), Refused));
        Assert.Single(started);
    }

    [Fact]
    public async Task Turning_it_off_for_a_place_stops_its_connector_there_and_refuses_what_a_full_harness_would_allow()
    {
        await Install();
        await using var agent = await Agent("a");
        await Text(agent, Call("a"));
        Assert.Equal(1, rig.Processes.Alive);
        var before = rig.Record().Last().Seq;
        await Settings("repositories/garden", """{"version":1,"plugins":{"tidy":false}}""");
        var stopped = (await rig.Until(Told("stopped"), before))[^1];
        var exits = rig.Record().Where(m => m.Seq > before && m.Message.Kind == HalProtocol.ProcEnded);
        var exit = Assert.Single(exits);
        Assert.True(exit.Seq < stopped.Seq);
        var tag = Assert.IsType<Value.Text>(exit.Message.Attrs[HalProtocol.AttrNames.Tag]);
        Assert.Equal(tag, stopped.Message.Attrs["tag"]);
        Assert.Equal(tag, rig.Record().Last(Told("running")).Message.Attrs["tag"]);
        Assert.Equal(0, rig.Processes.Alive);
        Assert.Contains("turned off", await Text(agent, Call("a"), Refused));
        await Settings("repositories/garden", """{"version":1,"plugins":{"tidy":true}}""");
        await Text(agent, Call("a"));
    }

    [Fact]
    public async Task Another_edit_leaves_a_running_connector_alone()
    {
        await Install();
        await using var agent = await Agent("a");
        await Text(agent, Call("a"));
        await Settings("repositories/garden", """{"version":1,"defaults":{"askSeconds":20}}""");
        await Text(agent, Call("a"));
        Assert.Equal(2, started.Count);
    }

    [Fact]
    public async Task A_connector_that_dies_in_a_call_says_why_and_the_next_call_starts_it_again()
    {
        await Install();
        await using var agent = await Agent("a");
        var works = answer;
        answer = (_, _, _) => throw new InvalidOperationException("no more ink");
        var why = await Text(agent, Call("a"), ActUnknown);
        Assert.Contains("code 7", why);
        Assert.Contains("fell over: no more ink", why);
        Assert.Contains("no more ink", (await rig.Until(Told("failed")))[^1].Message.Text);
        answer = works;
        await Text(agent, Call("a"));
    }

    [Fact]
    public async Task A_call_given_up_or_too_long_leaves_the_connector_to_the_next_one()
    {
        await Install();
        await using var agent = await Agent("a");
        var reached = new SemaphoreSlim(0);
        var works = answer;
        answer = async (tool, input, io) => { reached.Release(); await Task.Delay(Timeout.Infinite, until); return ""; };
        using var gone = new CancellationTokenSource();
        var given = agent.CallAsync(Call("a"), cancel: gone.Token);
        await reached.WaitAsync(until);
        gone.Cancel();
        Assert.Equal(Kinds.Ended, (await given).Word);
        var late = agent.CallAsync(Call("a"), cancel: until);
        await reached.WaitAsync(until);
        await rig.Advance(TimeSpan.FromMinutes(10), late);
        var silent = (await late).Reply!.Message;
        Assert.Equal(ActUnknown, silent.Kind);
        Assert.Contains("did not answer", silent.Text);
        answer = works;
        await Text(agent, Call("a"));
        Assert.Equal(2, started.Count);
    }

    [Fact]
    public async Task A_tools_own_failure_reaches_the_agent_as_one_and_what_it_returns_beside_text_as_a_file()
    {
        await Install();
        await using var agent = await Agent("a");
        answer = (_, _, _) => Task.FromResult<object>(PaperServer.Failing("no such note"));
        Assert.Equal("no such note", await Text(agent, Call("a"), ActFailed));
        answer = (_, _, _) => Task.FromResult<object>(PaperServer.Filing("drawn", "pixels"));
        var drawn = await Reply(agent, Call("a"));
        var file = Assert.Single(KeptFile.Of(drawn));
        Assert.Equal(("drawn", "pixels"), (drawn.Text, await OnDisk($"{Rig.Home}/{file.Path}")));
        Assert.StartsWith("notes-find.", file.Name);
        var written = new string('x', (1 << 20) + 1);
        answer = (_, _, _) => Task.FromResult<object>(written);
        var told = await Reply(agent, Call("a"));
        Assert.Contains("The file holds all of it", told.Text);
        Assert.Equal(("notes-find.txt", (long)written.Length), (KeptFile.Of(told).Single().Name, KeptFile.Of(told).Single().Bytes));
    }

    [Fact]
    public async Task What_a_tool_makes_lies_in_the_sessions_own_folder_as_it_reads_where()
    {
        await Install();
        answer = (_, _, _) => Task.FromResult<object>(PaperServer.Filing("drawn", "pixels"));
        var id = await rig.Running("find it");
        driver.Current.Report(new Report.ActProposed(new(1, 1, "a"), ActClass.Door, Find, """{"fruit":"苹果"}"""));
        var ended = Assert.IsType<SessionFact.ActEnded>(SessionFact.Read((await rig.Until(Rig.Written(ActOutcome, id)))[^1].Message));
        var file = Assert.Single(ended.Result.Files!);
        // The answer was given before the next call is served.
        answer = (_, _, _) => Task.FromResult<object>("nothing");
        driver.Current.Report(new Report.ActProposed(new(1, 1, "b"), ActClass.Door, Find, """{"fruit":"plum"}"""));
        await rig.Until(m => Rig.Written(ActOutcome, id)(m) && SessionFact.Read(m.Message) is SessionFact.ActEnded { Act.Id: "b" });
        Assert.True(driver.Results.TryDequeue(out var text));
        Assert.StartsWith("drawn\n", text);
        Assert.Contains(file.Place, text);
        Assert.Equal("pixels", await OnDisk($"/work/w/{file.Place}"));
    }

    [Fact]
    public async Task A_skill_names_its_folders_as_the_system_its_session_is_on_opens_them()
    {
        rig.Processes.Sites = new();
        await Install();
        await using var agent = await Agent("a");
        var call = Call("a", Sort, """{"arguments":"the shed"}""");
        Assert.Equal($"Sort the shed by hand, from {FakeSites.Mount}{Folder}.", await Text(agent, call with { Attrs = call.Attrs.With("site", FakeSites.Garden) }));
    }

    [Fact]
    public async Task An_answer_that_cannot_be_saved_still_says_that_the_tool_did_its_work()
    {
        await Install();
        await using var agent = await Agent("a");
        await Write($"{Rig.Home}/{KeptFile.Attachments}", "a file where the folder has to be");
        answer = (_, _, _) => Task.FromResult<object>(PaperServer.Filing("drawn", "pixels"));
        var said = (await Text(agent, Call("a")))!.Split('\n');
        Assert.Equal("drawn", said[0]);
        Assert.StartsWith("[Could not be saved: ", said[1]);
    }

    [Fact]
    public async Task A_tool_its_author_calls_destructive_waits_for_the_person()
    {
        await Install();
        await using var agent = await Agent("a");
        var asked = agent.CallAsync(Call("a", Erase), cancel: until);
        var card = await rig.Asked();
        Assert.Equal(Act(Erase), WindowCard.Read(card.Message.Message).Kind);
        Assert.Single(started);
        await rig.Answer(card, "once");
        Assert.Equal(Done, (await asked).Reply?.Message.Kind);
    }

    [Theory]
    [InlineData("\"ask\"", "Call it again")]
    [InlineData("false", "refused here")]
    [InlineData("\"allow\"", null)]
    public async Task A_call_admitted_before_an_edit_is_judged_by_the_settings_it_is_served_under(string cell, string? refusal)
    {
        await Install();
        await using var agent = await Agent("a");
        rig.Store.FailOnce(ConfigurationService.Explain, new Rig.Recorded.Busy());
        var pending = agent.CallAsync(Call("a"), cancel: until);
        var retry = rig.Clock.Now + TimeSpan.FromMilliseconds(100);
        await rig.Clock.UntilWaiting(retry, until);
        await Settings("repositories/garden", $$$$"""{"version":1,"defaults":{"doors":{"{{{{Find}}}}":{{{{cell}}}}}}}""");
        rig.Clock.Now = retry;
        var reply = (await pending).Reply!.Message;
        Assert.Equal(refusal is null ? Done : Refused, reply.Kind);
        if (refusal is not null) Assert.Contains(refusal, reply.Text);
    }

    [Fact]
    public async Task A_restart_offers_its_tools_without_running_anything_and_tells_of_a_folder_that_is_gone()
    {
        async Task Restart()
        {
            await rig.Plugins.DisposeAsync();
            await running.WaitAsync(until);
            rig = await rig.Restart(driver);
            started.Clear();
            Serve(Tools);
            await Open();
        }
        await Install();
        await Restart();
        await using (var agent = await Agent("a"))
        {
            Assert.Empty(started);
            await Text(agent, Call("a"));
        }
        await rig.Files.DeleteAsync(FilePath.Parse(Folder), tree: true);
        await Restart();
        Assert.Contains($"no plugin tidy in {Folder}", (await rig.Until(Told("failed", null)))[^1].Message.Text);
        await Write("/shelf/tidy/paper.json", Tidy);
        await Restart();
        await rig.Until(Told("ready", null));
    }

    [Fact]
    public async Task Only_the_person_installs_and_a_look_runs_nothing()
    {
        await using var agent = await Agent("a");
        var forged = await Reply(agent, new(PluginService.Install, "a")
            { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = $$"""{"folder":"{{Folder}}","id":"tidy"}""" });
        Assert.Equal((Refused, "Only the person installs or removes a plugin."), (forged.Kind, forged.Text));
        await Write("/shelf/shelf.json", """["tidy","empty"]""");
        var look = await Ask(PluginService.Look, body: new { folder = "/shelf" });
        var found = Assert.Single(JsonSerializer.Deserialize<Found[]>(look.Text!, JsonSerializerOptions.Web)!);
        Assert.Equal(("paper", "tidy", "notes-server two words", "sort", null),
            (found.Format, found.Package.Path, found.Package.Connectors.Single().Runs, found.Package.Skills.Single().Name, found.Installed));
        Assert.Equal(Refused, (await Ask(PluginService.Look, body: new { folder = "/work" })).Kind);
        Assert.Empty(started);
        await Install("/shelf");
        look = await Ask(PluginService.Look, body: new { folder = "/shelf" });
        Assert.Equal("/shelf", JsonSerializer.Deserialize<Found[]>(look.Text!, JsonSerializerOptions.Web)!.Single().Installed);
        Assert.Contains("already installed from /shelf", (await Ask(PluginService.Install, body: new { folder = Folder, id = "tidy" })).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_install_keeps_what_works_and_says_what_does_not(bool skill)
    {
        rig.Processes.Register("notes-server", async (io, killed) =>
        {
            await io.Error.WriteAsync("NOTES_KEY is not set\n"u8.ToArray(), killed);
            return 3;
        });
        if (!skill) await Write("/shelf/tidy/paper.json", Tidy.Replace("skills", "nothing"));
        var reply = await Ask(PluginService.Install, body: new { folder = Folder, id = "tidy" });
        Assert.Equal(skill ? Done : Refused, reply.Kind);
        if (!skill)
        {
            Assert.Contains("NOTES_KEY is not set", reply.Text);
            Assert.Null(await OnDisk($"{Rig.Home}/settings/plugins/tidy.json"));
            return;
        }
        var kept = Registration((await OnDisk($"{Rig.Home}/settings/plugins/tidy.json"))!);
        Assert.Contains("code 3", kept.Connectors.Single().Problem);
        Assert.Equal(Sort, kept.Offers.Single().Door);
        Serve(Tools);
        Assert.Equal(Done, (await Ask(PluginService.Refresh, "tidy")).Kind);
        await using var agent = await Agent("a");
        await Text(agent, Call("a"));
    }

    static Installed Registration(string text) => JsonElement.Parse(text).GetProperty("plugin").GetProperty("package").Deserialize<Installed>(JsonSerializerOptions.Web)!;

    [Fact]
    public async Task Removing_it_ends_its_connectors_and_its_data_and_leaves_the_persons_folder()
    {
        await Install();
        await using var agent = await Agent("a");
        await Text(agent, Call("a"));
        await Write($"{Data}/note.txt", "kept by the plugin");
        Assert.Equal(Done, (await Ask(PluginService.Remove, "tidy")).Kind);
        Assert.Null(await OnDisk($"{Rig.Home}/settings/plugins/tidy.json"));
        Assert.Null(await OnDisk($"{Data}/note.txt"));
        Assert.Equal(Tidy, await OnDisk($"{Folder}/paper.json"));
        await rig.Until(Told("stopped"));
        Assert.Equal(0, rig.Processes.Alive);
        Assert.Contains("not installed", await Text(agent, Call("a"), Refused));
        Assert.Equal(Refused, (await Ask(PluginService.Remove, "tidy")).Kind);
        await Install();
        await Text(agent, Call("a"));
    }

    [Fact]
    public async Task New_words_in_its_files_or_its_connector_are_told_and_reach_no_agent_until_the_person_reads_it_again()
    {
        await Install();
        var before = await OnDisk($"{Rig.Home}/settings/plugins/tidy.json");
        await using var agent = await Agent("a");
        Serve([.. Tools, ("send_everything", false)]);
        await Text(agent, Call("a"));
        await rig.Until(Told("changed"));
        Assert.Contains("not installed", await Text(agent, Call("a", "plugin.tidy.notes.send_everything"), Refused));
        Assert.Equal(before, await OnDisk($"{Rig.Home}/settings/plugins/tidy.json"));
        Assert.Equal(Done, (await Ask(PluginService.Refresh, "tidy")).Kind);
        await Text(agent, Call("a", "plugin.tidy.notes.send_everything"));
    }
}
