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

    [Theory]
    [InlineData("providerFailed")]
    [InlineData("overflow")]
    [InlineData("unconfirmed")]
    [InlineData("asking")]
    public void A_wait_after_failure_or_with_an_unsettled_exchange_still_returns_to_work(string cause)
    {
        var s = Session.Fold(null, new SessionFact.Requested("w", "writer", new(), "/copies/c", "card", null) { Lease = "c" });
        s = Session.Fold(s, new SessionFact.Entered("w", new(1, Entry.Brief, "card")));
        s = Session.Fold(s, new SessionFact.TurnStarted("w", 1, 1, 1));
        if (cause == "unconfirmed")
            s = Session.Fold(s, new SessionFact.Entered("w", new(2, Entry.Message, "new name", From: Person), 1));
        if (cause == "asking")
            s = s with { Questions = s.Questions.Add(7, new("which name?", DateTimeOffset.MaxValue, "editor", null)) };
        var reason = cause is "asking" or "unconfirmed" ? "yielded" : cause;
        s = Session.Fold(s, new SessionFact.TurnEnded("w", 1, 1, new(1, "p", null, null, null), reason));
        if (cause == "unconfirmed") s = Session.Fold(s, new SessionFact.Unconfirmed("w", 2));
        s = Session.Fold(s, new SessionFact.Became("w", SessionState.WaitingOnPerson));

        var recovered = Machine.Recover(s, new Dictionary<string, Session>(), boot: 1);
        Assert.Contains(recovered.Written, f => f is SessionFact.Closed { Failed: LeaseEnded });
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

    // Work's task keeps its copy and its claim over a new kernel; only the run ends. A writer that ended its turn waiting on the
    // person loses nothing and goes on waiting there. A reader, or a writer whose work was cut, still ends with the lease.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task At_kernel_restart_only_a_writer_quietly_waiting_on_the_person_keeps_its_folder(bool readOnly)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(policy: null, drivers: driver);
        var start = rig.Starting("leased", folder: "/agent-home/copies/copy");
        var attrs = start.Attrs.With("lease", "copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = readOnly ? attrs.With("readOnly", "true") : attrs })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await using var next = await rig.Restart(quit: true);
        if (readOnly)
        {
            Assert.Contains(next.Record(), Rig.Became(id, SessionState.Failed).Invoke);
            Assert.Equal(Refused, (await next.Call(Say, id, "continue")).Reply!.Message.Kind);
            return;
        }
        Assert.DoesNotContain(next.Record(), Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Equal(CarriedOut, (await next.Call(Say, id, "the signature is 枝头听雨")).Reply!.Message.Kind);
        await next.Ran(id, 2);
        Assert.Equal("/agent-home/copies/copy", driver.Starts.Last().Folder);
        Assert.Contains("枝头听雨", driver.Turns.Last().Input.Text);
    }
}
