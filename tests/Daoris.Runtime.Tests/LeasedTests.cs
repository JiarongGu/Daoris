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
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_folder_lease_ends_at_stop_or_kernel_restart_even_for_an_idle_writer(bool stop)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(policy: null, drivers: driver);
        var start = rig.Starting("leased", folder: "/agent-home/copies/copy");
        var started = await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy") }).WaitAsync(Patience.Token);
        var id = started.Reply!.Message.Subject;
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        if (stop)
        {
            Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply!.Message.Kind);
            Assert.Equal(Refused, (await rig.Call(Resume, id)).Reply!.Message.Kind);
            return;
        }
        await using var next = await rig.Restart(quit: true);
        Assert.Contains(next.Record(), Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Equal(Refused, (await next.Call(Say, id, "continue")).Reply!.Message.Kind);
    }
}
