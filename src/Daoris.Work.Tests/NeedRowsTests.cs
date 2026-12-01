using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What an ask's page reads from Work: each requirement with the proof each quest gives it in the order the quests were published, the repository of a quest, and when an ask was asked.</summary>
public class NeedRowsTests
{
    static readonly DateTimeOffset T = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    static readonly AskState Ask = new("a1", "export it and say so", [new Requirement("it exports a file", "the file opens"), new Requirement("the docs say so", null)], 1, T);

    // q1 was published first and moved last: the order of the proofs is the order of publication, not of the last move.
    static QuestState Quest(string id, string repo, Phase phase, string? witness = null) =>
        new(id, "a1", repo, "quest " + id, "brief", phase, null, witness, phase == Phase.Declined ? "not wanted" : null, 1, T.AddMinutes(id == "q1" ? 9 : 5));

    [Fact]
    public void A_requirement_is_met_when_every_quest_landed_and_each_quest_stands_under_it_as_a_proof_in_the_order_published_with_how_and_when_it_is_known_and_an_ask_and_a_quest_say_when_and_where()
    {
        var open = WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Open)], T);
        var first = Assert.Single(open, r => r.Id == "need/a1/0");
        Assert.Equal((RowState.Working, "the file opens", "proof/a1/0/q1,proof/a1/0/q2"), (first.State, first.Detail!.Authored, string.Join(",", first.Children)));
        var landed = Assert.Single(open, r => r.Id == "proof/a1/0/q1");
        Assert.Equal(("q1", "api", RowState.Done, "work.proof.landed", "abcdef0", "measured", T.AddMinutes(9)), (landed.Subject, landed.Class, landed.State, landed.Detail!.Words!.Key, landed.Detail.Words.Args!["commit"], landed.Evidence.How, landed.Evidence.AsOf));
        var waiting = open.Single(r => r.Id == "proof/a1/1/q2");
        Assert.Equal(("read", RowState.Waiting), (waiting.Evidence.How, waiting.State));

        // Every quest landed: the requirement reads that its quests landed, as read; nothing has checked what it should show.
        var done = WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Done, "main@1234567890")], T).Where(r => r.Kind == "need").ToList();
        Assert.All(done, r => Assert.Equal((RowState.Done, "read"), (r.State, r.Evidence.How)));
        Assert.Equal(("work.need.landed", "the file opens", "work.need.landed.bare"), (done[0].Detail!.Words!.Key, done[0].Detail!.Words!.Args!["shows"], done[1].Detail!.Words!.Key));
        Assert.All(WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Declined)], T).Where(r => r.Kind == "need"), r => Assert.Equal(RowState.Failed, r.State));

        Assert.Equal((T, "api"), (WorkRows.AskRows([Ask], [], T).Single().Since, WorkRows.QuestRows([Quest("q1", "api", Phase.Open)], T).Single().Class));
    }
}
