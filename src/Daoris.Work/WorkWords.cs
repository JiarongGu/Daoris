using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
static class WorkWords
{
    public const string RefusedEmpty = "work.refused.empty", RefusedAsk = "work.refused.ask", RefusedSession = "work.refused.session",
        RefusedClosed = "work.refused.closed",
        RefusedWord = "work.refused.word", RefusedReason = "work.refused.reason", RefusedPermission = "work.refused.permission",
        RefusedRow = "work.refused.row", RefusedRule = "work.refused.rule", RefusedNoRule = "work.refused.norule", RefusedVerb = "work.refused.verb", RefusedField = "work.refused.field",
        RefusedQuestion = "work.refused.question", RefusedAnswered = "work.refused.answered",
        RefusedOwnWork = "work.refused.own-work", RefusedUnbound = "work.refused.unbound",
        RefusedMoved = "work.refused.moved", RefusedVersion = "work.refused.version";
    public const string HolderOn = "work.holder.on";
    public const string WaitsRequest = "work.waits.request", RequestTitle = "work.request", RequestEnded = "work.request.ended", RequestEndedBare = "work.request.ended.bare", TalkAsk = "work.talk.ask", TalkAsking = "work.talk.asking",
        WaitsRoot = "work.waits.root", ActYes = "work.act.yes", ActNo = "work.act.no", ActOnce = "work.act.once", Unreadable = "work.setting.policy.unreadable", PolicySource = "work.setting.policy.source", PolicySourceNone = "work.setting.policy.source.none", RuleOf = "work.rule.of", RuleOfPaths = "work.rule.of.paths", RuleAnyRole = "work.rule.anyrole",
        Rule = "work.rule", RuleReview = "work.rule.review", RulePattern = "work.rule.pattern", RuleSeed = "work.rule.seed", RuleDetail = "work.rule.detail", RuleUnused = "work.rule.unused",
        RuleRemove = "work.rule.act.remove", RuleSet = "work.rule.act.set", RuleAnswerAct = "work.rule.act.answer", RuleAnswerMenu = "work.rule.act.answers",
        RuleWith = "work.rule.with", Always = "work.act.always", Never = "work.act.never", ToRole = "work.act.to-role", OnceTip = "work.act.once.tip", NoTip = "work.act.no.tip", Matches = "work.rule.matches",
        HeadlineRun = "work.headline.run", HeadlineEdit = "work.headline.edit", HeadlineUse = "work.headline.use", HeadlineIn = "work.headline.who.in", HeadlineHere = "work.headline.who.here", PermissionEnded = "work.permission.ended", RuleMany = "work.rule.refused.many", ActSession = "work.act.session", ActFor = "work.act.for.", PermissionBeneath = "work.permission.beneath", RuleUntil = "work.rule.detail.until", RuleSession = "work.rule.detail.session",
        WaitsVacant = "work.waits.vacant", VacantDetail = "work.vacant.detail", QuestionDetail = "work.question.detail", ExitDetail = "work.exit.detail", AnswerDetail = "work.answer.detail", AnswerUntold = "work.answer.detail.untold", AnswerUntoldBare = "work.answer.detail.bare.untold", AnswerDetailBare = "work.answer.detail.bare",
        WithdrawnDetail = "work.withdrawn.detail", PromptTitle = "work.prompt", Evidence = "work.evidence", EvidenceCut = "work.evidence.cut", PermissionDetail = "work.permission.detail",
        PermissionDetailBare = "work.permission.detail.bare", LandDetail = "work.land.detail", LandDetailNamed = "work.land.detail.paths", RefusedPaths = "work.refused.paths", PublishDetail = "work.publish.detail", ConfigureDetail = "work.configure.detail", RefusedWider = "work.refused.wider", LandDecideDetail = "work.land.decide.detail",
        EvidenceLand = "work.evidence.land", EvidencePiece = "work.evidence.piece", LandDecide = "work.land.decide", LandDecideExit = "work.land.decide.exit", LandDecideVacant = "work.land.decide.vacant",
        CheckDetail = "work.check.detail", CheckExit = "work.check.exit", CheckVacant = "work.check.vacant", SayExit = "work.say.exit", EvidenceSaid = "work.evidence.said", EvidenceLandCut ="work.evidence.land.cut", EvidencePieceCut = "work.evidence.piece.cut", EvidenceSaidCut = "work.evidence.said.cut";
    /// <summary>The families of keys a row names by a value: an act's kind (`work.kind.line.land`), why a holder was passed (`work.tried.turn`), why Daoris read
    /// or ended an answer as it did (`work.answer.unreadable`, `work.answer.deadline`, a panel holder's `work.answer.turn`, a root's allow broader than any suggestion,
    /// `work.answer.broad`), a rule's answer (`work.rule.allow`, `work.rule.root`), its scope (`work.rule.scope.group`) and the heading of its scope in the card's menu
    /// (`work.act.never.in.place`); each value is the closed list its type documents.</summary>
    public const string Kind = "work.kind.", Tried = "work.tried.", AnswerReason = "work.answer.", RuleAnswer = "work.rule.", RuleScope = "work.rule.scope.", AlwaysAt = "work.act.always.at.", NeverIn = "work.act.never.in.";

    public static Words Say(string key, params (string Name, string Value)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    /// <summary>A write that would loosen a role beyond what its writer may set: the role in the reader's language.</summary>
    public static Words WiderWords(string role) => new(RefusedWider, null, new Dictionary<string, Words> { ["role"] = role == "*" ? new Words(RuleAnyRole) : Wording.Role(role) });

    public static WorkRefusedException Wider(string role) => new(WiderWords(role), $"that would loosen {role} beyond what you may set");

    public static WorkRefusedException NoPermission(string act) => Refuse($"no permission for {act}", RefusedPermission, ("act", act));

    public static WorkRefusedException Refuse(string message, string key, params (string Name, string Value)[] args) =>
        new(Say(key, args), message);
}
