using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class QueueTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Work = "work.review@1";

    /// <summary>The machine's settings: the queue `reviews` on the work kind, which the reviewer serves.</summary>
    const string Reviews = $$"""{ "version": 1, "queues": { "reviews": "{{Work}}" }, "roles": { "reviewer": { "queues": { "reviews": true } } } }""";

    static async Task<Rig> Running() => await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Reviews))));

    static async Task<Handle> Session(Rig rig, string session) =>
        rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, $"session={session} attempt=1 role=reviewer")).Body)!["consumer"]!.GetValue<long>());

    [Fact]
    public async Task Work_put_in_a_queue_before_any_session_serves_it_waits_and_is_read_by_the_first_session_joined_to_it()
    {
        await using var rig = await Running();
        var work = await rig.Runtime.SendAdmittedAsync(new Message(Work, "work"));

        await using var session = await Session(rig, "a");

        Assert.Equal(work.Seq, (await session.ReadAsync().WaitAsync(Patience.Token))!.Message.Seq);
    }

    [Theory]
    [InlineData(false, "ended", 0)]
    [InlineData(true, "live ended", 1)]
    public async Task A_queue_whose_kind_changed_under_its_name_is_told_rejected_and_a_prepare_serving_it_is_refused_with_the_kernels_sentence_ending_its_consumer_and_retiring_its_set_where_no_live_session_carries_it(
        bool live, string consumers, int sets)
    {
        await using var rig = await Running();
        if (live) await rig.Served(Prepare, "session=a attempt=1 role=reviewer");   // it carries the profile, so the refused prepare registers no set of its own
        await rig.Edit(Machine, Reviews.Replace(Work, "work.other@1"));
        var rejected = await rig.Told();
        Assert.Equal((Rejected, "queue/reviews"), (rejected.Kind, rejected.Subject));   // its group, apart from any service's
        Assert.Equal(Changed, (await rig.Told()).Kind);

        var reply = await rig.Served(Prepare, "session=b attempt=1 role=reviewer");

        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("reads other kinds", reply.Text);
        Assert.Equal((consumers, sets), (string.Join(" ", rig.Opened().Select(c => c.Ended is null ? "live" : "ended")), rig.Sets()));
    }

    [Fact]
    public async Task A_change_to_a_roles_queues_is_told_its_session_as_a_given_change_and_leaves_it_in_the_queues_it_joined()
    {
        await using var rig = await Running();
        await using var session = await Session(rig, "a");

        await rig.Edit(Machine, Reviews.Replace("true", "false"));

        Assert.Equal(Changed, (await rig.Told()).Kind);
        var told = (await session.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((GivenChanged, 0), (told.Kind, JsonNode.Parse(told.Body)!["queues"]!.AsObject().Count));
        var work = await rig.Runtime.SendAdmittedAsync(new Message(Work, "work"));
        Assert.Equal(work.Seq, (await session.ReadAsync().WaitAsync(Patience.Token))!.Message.Seq);
    }
}
