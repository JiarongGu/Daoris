using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
static class WorkWords
{
    public const string AskProgress = "work.ask.progress", WaitsTaker = "work.waits.taker";
    public const string RefusedEmpty = "work.refused.empty", RefusedAsk = "work.refused.ask", RefusedQuest = "work.refused.quest",
        RefusedTitle = "work.refused.title", RefusedState = "work.refused.state", RefusedClosed = "work.refused.closed",
        RefusedWord = "work.refused.word", RefusedReason = "work.refused.reason", RefusedChannel = "work.refused.channel",
        RefusedProposal = "work.refused.proposal", RefusedDigest = "work.refused.digest", RefusedStale = "work.refused.stale",
        RefusedFixed = "work.refused.fixed", RefusedRow = "work.refused.row", RefusedVerb = "work.refused.verb";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    public static WorkRefusedException Refuse(string message, string key, params (string Name, string Value)[] args) =>
        new(Say(key, args), message);
}
