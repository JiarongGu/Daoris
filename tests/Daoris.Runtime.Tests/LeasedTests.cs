using Daoris.Hal;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class LeasedTests
{
    [Fact]
    public async Task A_junction_into_a_managed_checkout_needs_its_lease_even_when_home_is_an_alias()
    {
        var record = new Rig.Recorded { Folders = StringComparer.OrdinalIgnoreCase };
        await using var rig = await Rig.Open(record, Rig.Machine(), null, [WaitFixture.Held()]);
        const string root = "/agent-home/copies", alias = "/work/link";
        foreach (var path in new[] { root + "/one", alias, alias + "/src" })
            await rig.Files.CreateFolderAsync(FilePath.Parse(path));
        rig.Files.ResolveFolder = path => path.Text switch
        {
            root => FilePath.Parse("/work/real/copies"),
            root + "/one" or alias => FilePath.Parse("/work/REAL/copies/one"),
            alias + "/src" => FilePath.Parse("/work/REAL/copies/one/src"),
            _ => null,
        };
        foreach (var path in new[] { alias, alias + "/src" })
            Assert.Equal(Refused, (await rig.Window.CallAsync(rig.Starting("other", folder: path)).WaitAsync(Patience.Token)).Reply!.Message.Kind);
        var start = rig.Starting("writer", folder: root + "/one");
        var answer = await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "one") }).WaitAsync(Patience.Token);
        Assert.Equal(Started, answer.Reply!.Message.Kind);
    }

    [Fact]
    public async Task Only_Work_can_start_in_a_managed_folder_even_during_setup_and_pending_cleanup()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        var record = new Rig.Recorded { Folders = StringComparer.OrdinalIgnoreCase };
        await using var rig = await Rig.Open(record, Rig.Machine(), null, [driver]);
        var start = rig.Starting("build", folder: "/agent-home/copies/one");
        var leased = start with { Attrs = start.Attrs.With("lease", "one") };
        async Task Refuse(Handle caller, Message request) =>
            Assert.Equal(Refused, (await caller.CallAsync(request).WaitAsync(Patience.Token)).Reply!.Message.Kind);

        await Refuse(rig.Window, start);
        await Refuse(rig.Window, leased);
        await Refuse(rig.Work, start with { Attrs = start.Attrs.With("lease", "two") });
        await Refuse(rig.Window, rig.Starting("nested", folder: "/agent-home//COPIES/one/src/"));
        var writer = (await rig.Work.CallAsync(leased).WaitAsync(Patience.Token)).Reply!.Message;
        Assert.Equal(Started, writer.Kind);
        await rig.Until(Rig.Became(writer.Subject, SessionState.WaitingOnPerson));
        Assert.Equal(CarriedOut, (await rig.Call(Stop, writer.Subject)).Reply!.Message.Kind);
        await Refuse(rig.Window, start);
        await rig.Start("sibling", folder: "/agent-home/copies-extra");
    }

    // Records answers a reader without what the writers of the work it checks kept, so the mark is Work's to give and never the reader's to lose.
    [Fact]
    public async Task What_a_reader_checks_is_marked_on_it_by_Work_alone_and_stays_when_another_cast_takes_the_reading_on()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        var settings = System.Text.Json.Nodes.JsonNode.Parse(Rig.Machine())!;
        settings["accounts"] = System.Text.Json.Nodes.JsonNode.Parse(Rig.Accounts);
        await using var rig = await Rig.Open(settings.ToJsonString(), policy: null, drivers: driver);
        Value? Reads(string id) => rig.Store.Load().Consumers.Single(c => c.Attrs["session"] == Value.Of(id)).Attrs["reads"];
        var start = rig.Starting("read it", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy").With("readOnly", "true").With("reads", "7") })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);
        Assert.Equal(Value.Of("7"), Reads(id));
        driver.Current.End("limited");
        await rig.Ran(id, 2);
        Assert.Equal("spare", driver.Starts.Last().Cast.Account);
        Assert.Equal(Value.Of("7"), Reads(id));

        var other = rig.Starting("mine");
        var own = (await rig.Window.CallAsync(other with { Attrs = other.Attrs.With("reads", "7") }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(own, 1);
        Assert.Null(Reads(own));
    }

    static Session Writer(bool leased = true) => Rig.Fold(null!, new SessionFact.Requested("w", "writer", new(), "/copies/c", "card", null) { Lease = leased ? "c" : null },
        new SessionFact.Entered("w", new(1, Entry.Brief, "card")),
        new SessionFact.RunOpened("w", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
        new SessionFact.TurnStarted("w", 1, 1, 1), new SessionFact.Became("w", SessionState.Working));

    // A turn that failed, one the person interrupted and one that asked a colleague all wait for somebody. Opening Daoris again is not what they wait for.
    [Theory]
    [InlineData("providerFailed")]
    [InlineData("overflow")]
    [InlineData("interrupted")]
    [InlineData("asking")]
    public void A_writer_that_waited_when_Daoris_closed_waits_for_the_same_afterwards(string cause)
    {
        var s = Rig.Fold(Writer(), new SessionFact.TurnEnded("w", 1, 1, new(1, "p", null, null, null), cause == "asking" ? "yielded" : cause)
            { InterruptedBy = cause == "interrupted" ? InterruptSource.Person : null }, new SessionFact.Became("w", SessionState.WaitingOnPerson));
        if (cause == "asking") s = s with { Questions = s.Questions.Add(7, new("which name?", DateTimeOffset.MaxValue, "editor", null)) };

        var recovered = Machine.Recover(s, new Dictionary<string, Session>(), boot: 1);

        Assert.IsType<SessionFact.RunClosed>(Assert.Single(recovered.Written));
        Assert.Equal(cause == "asking", recovered.After(s).Questions.ContainsKey(7));
    }

    // Nobody can tell whether the program had them. In a conversation the person sees that and can say them again. On a task the agent is told once.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Words_a_cut_left_unconfirmed_go_on_with_a_task_once_with_their_files(bool leased, bool result)
    {
        KeptFile list = new("list.csv", "files/list.csv", 9);
        var s = Rig.Fold(Writer(leased), new SessionFact.Entered("w", new(2, Entry.Message, "half an hour later", From: Person) { Files = [list] }, 1));

        if (result) s = s with { Result = "first" };
        var first = Machine.Recover(s, new Dictionary<string, Session>(), boot: 1);
        var next = first.After(s).NextInput!;
        Assert.False(first.After(s).Ended);
        Assert.Equal(Entry.Continue, next.Kind);
        Assert.Equal(leased ? $"continue\n\n{Machine.Unheard}\n\nhalf an hour later" : "continue", next.Text);
        Assert.Equal(leased ? [list] : null, next.Files);
        // Daoris closes again before the turn began.
        Assert.Empty(Machine.Recover(first.After(s), new Dictionary<string, Session>(), boot: 2).Written);
    }

    [Fact]
    public async Task A_folder_lease_ends_at_stop_even_for_an_idle_writer()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(policy: null, drivers: driver);
        var start = rig.Starting("leased", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy") }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply!.Message.Kind);
        Assert.Equal(Refused, (await rig.Call(Resume, id)).Reply!.Message.Kind);
    }

    // Work's task keeps its copy and its claim over a new kernel; only the run ends. A writer goes on where it was: it waits, or finishes the turn that
    // was cut. An interrupted reading proves nothing, so a reader ends with the lease.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task At_kernel_restart_a_writer_keeps_its_folder_and_a_reader_does_not(bool readOnly, bool cut)
    {
        var driver = new Scripted(Rig.Provider, cut ? new TaskCompletionSource().Task : null, handsBack: false);
        await using var rig = await Rig.Open(policy: null, drivers: driver);
        var start = rig.Starting("leased", folder: "/agent-home/copies/copy");
        var attrs = start.Attrs.With("lease", "copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = readOnly ? attrs.With("readOnly", "true") : attrs })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        if (cut) await rig.Ran(id, 1);
        else await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        driver.BeforeTurn = null;
        await using var next = await rig.Restart(quit: true);
        if (readOnly)
        {
            Assert.Contains(next.Record(), m => Rig.Written(Closed, id)(m) && Rig.Body(m)["failed"]?.GetValue<string>() == LeaseEnded);
            Assert.Equal(Refused, (await next.Call(Say, id, "continue")).Reply!.Message.Kind);
            return;
        }
        if (cut) await next.Ran(id, 2);
        Assert.Equal(cut ? 2 : 1, driver.Turns.Count);
        Assert.DoesNotContain(next.Record(), Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Equal(Queued, (await next.Call(Say, id, "the signature is 枝头听雨")).Reply!.Message.Kind);
        await next.Ran(id, cut ? 3 : 2);
        Assert.All(driver.Starts, s => Assert.Equal("/agent-home/copies/copy", s.Folder));
        Assert.Contains("枝头听雨", driver.Turns.Last().Input.Text);
    }
}
