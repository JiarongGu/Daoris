using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What an ask's page reads from Work: each requirement with the proof each quest gives it, the repository of a quest, and when an ask was asked.</summary>
public class NeedRowsTests
{
    static readonly DateTimeOffset T = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    static readonly AskState Ask = new("a1", "export it and say so", [new Requirement("it exports a file", "the file opens"), new Requirement("the docs say so", null)], 1, T);

    static QuestState Quest(string id, string repo, Phase phase, string? witness = null) =>
        new(id, "a1", repo, "quest " + id, "brief", phase, null, witness, phase == Phase.Declined ? "not wanted" : null, 1, T.AddMinutes(id == "q1" ? 5 : 9));

    [Fact]
    public void A_requirement_is_met_when_every_quest_landed_and_each_quest_stands_under_it_as_a_proof_with_how_and_when_it_is_known()
    {
        var open = WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Open)], T);
        var first = Assert.Single(open, r => r.Id == "need/a1/0");
        Assert.Equal((RowState.Working, "the file opens", "proof/a1/0/q1,proof/a1/0/q2"), (first.State, first.Detail!.Authored, string.Join(",", first.Children)));
        var landed = Assert.Single(open, r => r.Id == "proof/a1/0/q1");
        Assert.Equal(("q1", "api", RowState.Done, "work.proof.landed", "abcdef0", "measured", T.AddMinutes(5)), (landed.Subject, landed.Class, landed.State, landed.Detail!.Words!.Key, landed.Detail.Words.Args!["commit"], landed.Evidence.How, landed.Evidence.AsOf));
        var waiting = open.Single(r => r.Id == "proof/a1/1/q2");
        Assert.Equal(("read", RowState.Waiting), (waiting.Evidence.How, waiting.State));

        Assert.All(WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Done, "main@1234567890")], T).Where(r => r.Kind == "need"), r => Assert.Equal(RowState.Done, r.State));
        Assert.All(WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Declined)], T).Where(r => r.Kind == "need"), r => Assert.Equal(RowState.Failed, r.State));
    }

    [Fact]
    public void An_ask_says_when_it_was_asked_and_a_quest_says_which_repository_it_works_in()
    {
        Assert.Equal(T, WorkRows.AskRows([Ask], [], T).Single().Since);
        Assert.Equal("api", WorkRows.QuestRows([Quest("q1", "api", Phase.Open)], T).Single().Class);
    }
}
