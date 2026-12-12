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

    /// <summary>A reviewer's session prepared and released, so its queue is there with no member.</summary>
    static async Task Served(Rig rig)
    {
        await rig.Served(Prepare, "session=a attempt=1 role=reviewer");
        await rig.Served(Release, "session=a attempt=1");
    }

    [Fact]
    public async Task A_prepared_session_reads_its_queues_work_and_what_waited_there_while_the_queue_had_no_member()
    {
        await using var rig = await Running();
        await Served(rig);
        var work = await rig.Runtime.SendAdmittedAsync(new Message(Work, "work"));

        await using var session = await Session(rig, "b");

        Assert.Equal(work.Seq, (await session.ReadAsync().WaitAsync(Patience.Token))!.Message.Seq);
    }

    [Fact]
    public async Task A_queue_whose_kind_changed_under_its_name_is_refused_with_the_kernels_sentence_and_its_prepare_leaves_no_consumer_and_no_set()
    {
        await using var rig = await Running();
        await Served(rig);
        await rig.Edit(Machine, Reviews.Replace(Work, "work.other@1"));
        Assert.Equal(Changed, (await rig.Told()).Kind);

        var reply = await rig.Served(Prepare, "session=b attempt=1 role=reviewer");

        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("reviews reads other kinds", reply.Text);
        Assert.All(rig.Opened(), c => Assert.NotNull(c.Ended));
        Assert.Equal(0, rig.Sets());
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
