using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class QueueTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Work = "work.review@1";

    /// <summary>The machine's settings: the queue `reviews` on the work kind, which the reviewer serves.</summary>
    const string Reviews = $$"""{ "version": 1, "queues": { "reviews": "{{Work}}" }, "roles": { "reviewer": { "queues": { "reviews": true } } } }""";

    static async Task<Rig> Running(string pattern = Work) =>
        await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Reviews.Replace(Work, pattern)))));

    [Fact]
    public void A_missing_charter_cannot_silently_allow_a_reserved_queue() =>
        Assert.Throws<ArgumentNullException>(() => SettingsFile.Read(null!, Reviews.Replace(Work, Ask), Scope.Machine));

    [Fact]
    public void A_glob_names_the_same_conflict_in_either_request_order()
    {
        string? Conflict(params string[] kinds) => Host.Wiring.Compose(new Service("board", [], [.. kinds], [])).Conflict("board.*");
        Assert.Equal(Conflict("board.wait", "board.read"), Conflict("board.read", "board.wait"));
    }

    [Theory]
    [InlineData(Ask)]
    [InlineData("config.?sk@*")]
    [InlineData("gate.ask")]
    [InlineData("proc.ended@1")]
    [InlineData("session.*")]
    [InlineData(RuntimeProtocol.WorkReady)]
    [InlineData(RuntimeProtocol.Reset)]
    [InlineData(RuntimeProtocol.Park)]
    public void A_role_queue_cannot_take_a_services_kind(string kind)
    {
        var why = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Reviews.Replace(Work, kind), Scope.Machine));
        Assert.Contains("queues.reviews", why.Message);
    }

    static async Task<Handle> Session(Rig rig, string session) =>
        rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, $"session={session} attempt=1 role=reviewer")).Body)!["consumer"]!.GetValue<long>());

    [Theory]
    [InlineData(Work)]
    [InlineData("work.*")]
    [InlineData("config.session.review@1")]
    public async Task Work_put_in_a_queue_before_any_session_serves_it_waits_and_is_read_by_the_first_session_joined_to_it(string pattern)
    {
        await using var rig = await Running(pattern);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Rejected);
        var kind = pattern.Contains('*') ? Work : pattern;
        var work = await rig.Runtime.SendAdmittedAsync(new Message(kind, "work")
            { Request = true, Deadline = rig.Clock.Now.AddHours(1) });

        await using var session = await Session(rig, "a");

        Assert.Null(rig.Store.Ending(work.Seq));
        Assert.Equal(work.Seq, (await session.ReadAsync().WaitAsync(Patience.Token))!.Message.Seq);
    }

    [Fact]
    public async Task Cancellation_during_a_refused_declaration_prevents_a_rejection_commit()
    {
        await using var rig = await Running();
        var sessions = new Sessions(rig.Config, FakeClock.Lease);
        using var until = new CancellationTokenSource();
        var declaring = rig.Store.Hold(c => c.Messages.Any(m => m.Message.Kind == Kinds.GroupCreate));
        var changed = SettingsFile.Read(Host.Wiring.Core, Reviews.Replace(Work, "work.other@1"), Scope.Machine);
        var opening = sessions.DeclareAsync([changed], until.Token);
        try
        {
            await declaring;
            until.Cancel();
        }
        finally { rig.Store.Go(); }
        var failure = await Record.ExceptionAsync(() => opening.WaitAsync(Patience.Token));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Rejected);
        Assert.IsAssignableFrom<OperationCanceledException>(failure);
    }

    [Fact]
    public async Task A_queue_whose_kind_changed_under_its_name_is_told_rejected_and_a_prepare_serving_it_is_refused_with_the_kernels_sentence_ending_its_consumer_and_retiring_its_set()
    {
        await using var rig = await Running();
        await rig.Edit(Machine, Reviews.Replace(Work, "work.other@1"));
        var rejected = await rig.Told();
        Assert.Equal((Rejected, "queue/reviews"), (rejected.Kind, rejected.Subject));   // its group, apart from any service's
        Assert.Equal(Changed, (await rig.Told()).Kind);

        var reply = await rig.Served(Prepare, "session=b attempt=1 role=reviewer");

        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("reads other kinds", reply.Text);
        Assert.Equal((false, 0), (Assert.Single(rig.Opened()).Ended is null, rig.Sets()));
    }
}
