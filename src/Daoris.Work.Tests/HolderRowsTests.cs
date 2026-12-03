using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>Work's rows as pure folds: the holder of a role asked about a line, a question's card with its requests, and what an ask's page reads (each requirement with
/// the proof each quest gives it in the order the quests were published, the repository of a quest, and when an ask was asked).</summary>
public class HolderRowsTests
{
    static readonly DateTimeOffset T = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    static readonly AskState Ask = new("a1", "export it and say so", [new Requirement("it exports a file", "the file opens"), new Requirement("the docs say so", null)], 1, T);

    // q1 was published first and moved last: the order of the proofs is the order of publication, not of the last move.
    static QuestState Quest(string id, string repo, Phase phase, string? witness = null) =>
        new(id, "a1", repo, "quest " + id, "brief", phase, null, witness, phase == Phase.Declined ? "not wanted" : null, 1, T.AddMinutes(id == "q1" ? 9 : 5));

    [Fact]
    public void A_requirement_is_met_when_every_quest_landed_and_each_quest_stands_under_it_as_a_proof_in_the_order_published_with_how_and_when_it_is_known_and_an_ask_and_a_quest_say_when_and_where()
    {
        var open = WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Open)]);
        var first = Assert.Single(open, r => r.Id == "need/a1/0");
        Assert.Equal((RowState.Working, "the file opens", "proof/a1/0/q1,proof/a1/0/q2"), (first.State, first.Detail!.Authored, string.Join(",", first.Children)));
        var landed = Assert.Single(open, r => r.Id == "proof/a1/0/q1");
        Assert.Equal(("q1", "api", RowState.Done, "work.proof.landed", "abcdef0", "measured", T.AddMinutes(9)), (landed.Subject, landed.Class, landed.State, landed.Detail!.Words!.Key, landed.Detail.Words.Args!["commit"], landed.Evidence.How, landed.Evidence.AsOf));
        var waiting = open.Single(r => r.Id == "proof/a1/1/q2");
        Assert.Equal(("read", RowState.Waiting), (waiting.Evidence.How, waiting.State));

        // Every quest landed: the requirement reads that its quests landed, as read; nothing has checked what it should show.
        var done = WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Done, "main@1234567890")]).Where(r => r.Kind == "need").ToList();
        Assert.All(done, r => Assert.Equal((RowState.Done, "read", T.AddMinutes(9)), (r.State, r.Evidence.How, r.Evidence.AsOf)));   // as of its newest quest, never the moment it was read
        Assert.Equal(("work.need.landed", "the file opens", "work.need.landed.bare"), (done[0].Detail!.Words!.Key, done[0].Detail!.Words!.Args!["shows"], done[1].Detail!.Words!.Key));
        Assert.All(WorkRows.NeedRows([Ask], [Quest("q1", "api", Phase.Done, "main@abcdef0123"), Quest("q2", "docs", Phase.Declined)]).Where(r => r.Kind == "need"), r => Assert.Equal(RowState.Failed, r.State));

        Assert.Equal((T, T, "api"), (WorkRows.AskRows([Ask], []).Single().Since, WorkRows.NeedRows([Ask], []).First().Evidence.AsOf, WorkRows.QuestRows([Quest("q1", "api", Phase.Open)]).Single().Class));
    }

    [Fact]
    public void A_holder_asked_about_a_line_is_an_actor_of_that_line_while_the_question_stands_and_none_once_it_is_answered()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var question = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        var holder = new Seat("reviewer", "m/w/r", "stub", "any", "stub-large");
        var owner = new Question("asker", "m", null, true, "may I?", "a", "b", "c", "d", t.AddHours(1), "line-1");
        QuestionState Open(string id, Question asked, string held, Seat? by) => new(id, id, asked, held, by, [], null, 1, t, null);
        var states = new[]
        {
            Open("q1", question, "role", holder), Open("q2", owner, "owner", null),
            Open("q3", question, "role", holder) with { Answer = new QuestionAnswer(new QuestionId("q3"), Outcome.Pass, "yes", "s", "stub-large") },
        };
        var rows = WorkRows.HolderRows(states);
        var row = Assert.Single(rows);
        Assert.Equal(("holder", Shape.Agent, "line-1", "reviewer", RowState.Working), (row.Kind, row.Shape, row.Subject, row.Title.Authored, row.State));
        Assert.Equal(("work.holder.on", "stub", "any"), (row.Detail!.Words!.Key, row.Detail.Words.Args!["agent"], row.Detail.Words.Args["account"]));
        Assert.Equal(t, row.Since);
    }

    [Fact]
    public void A_holders_wait_is_its_open_requests_who_answers_who_is_next_and_until_when_the_question_holds_its_requests_and_an_agents_ask_folds_until_its_exit()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var asked = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1") { AskerActor = "builder" };
        var q = new QuestionState("q1", "q1", asked, "role", new Seat("reviewer", "m", "stub", "any"), [], null, 1, t, null, Request: "rq-2", Requests: ["rq-1", "rq-2"]);
        var requests = new Dictionary<string, RequestState>
        {
            ["rq-1"] = new("rq-1", new Daoris.Kernel.Request("role:reviewer@m", t.AddMinutes(30), "q1"), new Reply(Outcome.TimedOut, "no answer", "bus", null, t.AddMinutes(30)), t),
            ["rq-2"] = new("rq-2", new Daoris.Kernel.Request("role:reviewer@m", t.AddMinutes(45), "q1"), null, t.AddMinutes(30)),
        };
        Words Who(string? id) => new("actor." + id);
        bool Own(string? id) => id is "holder" or "builder";   // the agents; the bus is a job

        var card = WorkRows.QuestionRows([q], Who, Own, _ => false).Single();
        var answered = q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Pass, "yes", "holder", "stub-large") };
        var talk = WorkRows.QuestionRows([answered], Who, Own, id => id == "builder");
        var exits = WorkRows.QuestionRows([q with { Held = "exit", Tried = [new Tried("reviewer", "m", "turn"), new Tried("supervisor", "m", "unset")] }], Who, Own, _ => true);
        var exit = exits.Single(r => r.Kind == "question");
        var rows = WorkRows.RequestRows([q], requests.GetValueOrDefault, Who, Own, id => id == "builder").OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        requests["rq-2"] = requests["rq-2"] with { End = new Reply(Outcome.Pass, "yes", "holder", "stub-large", t.AddMinutes(40)) };
        var settled = WorkRows.RequestRows([answered], requests.GetValueOrDefault, Who, Own, id => id == "builder").Single(r => r.Id == "request/rq-2");
        var unread = WorkRows.QuestionRows([q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Broken, "the holder's last words began with neither YES nor NO: hm", "holder", "x", Reason: "unreadable") }], Who, Own, _ => false).Single();
        var job = WorkRows.QuestionRows([q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Refused, "Daoris's own English", "work", "none") }], Who, Own, id => id == "builder").Single(r => r.Kind == "answer");

        Assert.Null(card.WaitsOn);   // the wait at a holder is its open request's to say, and the requests stand under the question
        Assert.Equal(["request/rq-1", "request/rq-2"], card.Children);
        var open = rows.Single(r => r.State == RowState.Waiting);
        Assert.Equal(("work.waits.request", "actor.holder", "actor.owner", t.AddMinutes(45)), (open.WaitsOn!.Words!.Key, open.WaitsOn.Words.Parts!["who"].Key, open.WaitsOn.Words.Parts["next"].Key, open.Deadline));
        Assert.Equal([("request/rq-1", RowState.Failed, t), ("request/rq-2", RowState.Waiting, t.AddMinutes(30))], rows.Select(r => (r.Id, r.State, r.Since!.Value)));
        Assert.All(rows, r => Assert.Equal(("request", "line-1", null), (r.Kind, r.Subject, r.Class)));   // no call holds a request while its question waits
        Assert.Equal(("work.request.ended.bare", "actor.bus", "outcome.timedout", null), (rows[0].Detail!.Words!.Key, rows[0].Detail!.Words!.Parts!["by"].Key, rows[0].Detail!.Words!.Parts!["outcome"].Key, rows[0].Deadline));   // the outcome is the catalogue's word, a job's own English is not shown, and an ended request waits on nothing
        Assert.Equal((Shape.Fold, "work.talk.ask", "actor.builder", "outcome.pass", "stub-large"), (talk[0].Shape, talk[0].Title.Words!.Key, talk[0].Title.Words!.Parts!["asker"].Key, talk[0].Title.Words!.Parts!["outcome"].Key, talk[0].Evidence.Tier));
        Assert.Equal(("work.request.ended.bare", "call", "yes", "work.answer.detail.bare"), (settled.Detail!.Words!.Key, settled.Class, talk.Single(r => r.Kind == "answer").Title.Authored, talk.Single(r => r.Kind == "answer").Detail!.Words!.Key));   // ended by the answer, a request says its outcome alone (the words stand once, in the answer) and its call holds it
        Assert.Equal(("work.answer.unreadable", "actor.holder", "outcome.broken", "work.answer.detail.bare"), (unread.Detail!.Words!.Key, unread.Detail.Words.Parts!["by"].Key, unread.Detail.Words.Parts["outcome"].Key, job.Title.Words?.Key));   // Daoris's reading of an answer, or a job's English, is never an answer's own words
        Assert.Equal((Shape.Card, RowState.NeedsYou), (exit.Shape, exit.State));   // an agent's ask nobody could answer is the owner's decision card
        var untold = WorkRows.QuestionRows([q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Pass, "YES", "holder", null) }], Who, Own, _ => false).Single(r => r.Kind == "question");
        Assert.Equal(("work.answer.detail.untold", null), (untold.Detail!.Words!.Key, untold.Evidence.Tier));   // an agent that told no tier: said in words, no stored word
        Assert.Equal([("work.tried.turn", "reviewer"), ("work.tried.unset", "role.supervisor")], exit.Children.Take(2).Select(c => exits.Single(r => r.Id == c).Title.Words!).Select(w => (w.Key, w.Parts!["role"].Args?["role"] ?? w.Parts["role"].Key)));   // what was tried, first under the detail that names it, each in the catalogue's words
    }

    [Fact]
    public void A_subjects_open_questions_and_its_twenty_newest_ended_stand_as_rows_the_rest_counted_on_its_row_their_requests_follow_them_and_a_left_runs_leave_with_it()
    {
        var asked = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", T.AddHours(1), "a1");
        QuestionState State(int n, string subject = "a1", string? by = null) => new($"q{n}", $"q{n}", asked with { Subject = subject, Asker = by ?? "asker" }, "role", null, [], n == 1 ? null : new(new QuestionId($"q{n}"), Outcome.Pass, "yes", "h", "m"), n, T, null, Last: n, Requests: [$"r{n}"]);
        var (shown, earlier) = WorkRows.Bounded([.. Enumerable.Range(1, 25).Select(n => State(n, n % 2 == 0 ? "a1/piece" : "a1")), State(26, "a2"), State(27, "run-1/c1", "delivery:run-1"), State(28, "run-1/c2", "delivery:run-1"), State(29, "run-1", "line:run-1")], run => run == "run-1");
        var kept = new[] { 1 }.Concat(Enumerable.Range(6, 21)).Append(29).ToList();   // the open one, the newest twenty of a1 (what it was asked about among them) and a2's one; the reviews of run-1 left with its row, a question of the session's line (the same first segment) stays while the line's row stands
        Assert.Equal(kept.Select(n => $"question/q{n}").ToHashSet(), WorkRows.QuestionRows(shown, id => new Words("actor." + id), _ => false, _ => false).Select(r => r.Id).ToHashSet());
        Assert.Equal(kept.Select(n => $"request/r{n}").ToHashSet(), WorkRows.RequestRows(shown, id => new RequestState(id, new Daoris.Kernel.Request("role:reviewer@m", T, "q"), null, T), id => new Words("actor." + id), _ => false, _ => false).Select(r => r.Id).ToHashSet());
        Assert.Equal((4L, false), (WorkRows.AskRows([Ask], [], earlier).Single().Figures!["questions-earlier"], earlier.ContainsKey("run-1")));
    }

    [Fact]
    public void The_owners_card_for_a_permission_ask_says_what_it_is_its_places_and_what_yes_and_no_do_in_the_catalogues_words_what_it_asked_to_run_in_a_well_and_offers_a_rule_where_one_may_name_it()
    {
        static IReadOnlyList<Row> Card(Question q, string held = "owner") => WorkRows.QuestionRows([new QuestionState("q1", "q1", q, held, null, [], null, 1, T, null, held == "vacant" ? T.AddHours(1) : null)], id => new Words("actor." + id), _ => true, _ => true, _ => ["supervisor"]);
        var asked = new Question("line:l:ask-1", "m", null, true, "Line l's builder asks to use Bash. Answer YES to allow it or NO to refuse it.\nrm -rf build", "on", "off", "line/l", "door", T.AddHours(1), "l")
            { ActKind = Call.Run, Places = "build", Evidence = "rm -rf build", AskerActor = "builder" };
        var rows = Card(asked);
        var (card, well) = (rows.Single(r => r.Kind == "question"), rows.Single(r => r.Kind == "evidence"));
        Assert.Equal(("work.kind.run", "work.permission.detail", "build", "actor.builder", RowState.NeedsYou), (card.Title.Words!.Key, card.Detail!.Words!.Key, card.Detail.Words.Args!["places"], card.Detail.Words.Parts!["asker"].Key, card.State));
        Assert.Equal((Shape.Well, "rm -rf build", "work.evidence", "evidence/q1"), (well.Shape, well.Title.Authored, well.Detail!.Words!.Key, card.Children.Single()));
        Assert.DoesNotContain("YES", System.Text.Json.JsonSerializer.Serialize(card));   // the holder's instruction is the holder's alone
        Assert.Equal(("yes,no", null), (string.Join(",", card.Acts.Select(a => a.Verb)), card.Form));   // a compound command: once or no, no rule
        var named = Card(asked with { Place = "machine/ws/repo", Suggestion = new("builder", ["rm -rf build"]) })[0];
        Assert.Equal(["yes", "always-repository", "always-repository:supervisor", "always-group", "always-group:supervisor", "always-machine", "always-machine:supervisor", "no"], named.Acts.Select(a => a.Verb));
        var (item, group) = (named.Acts[4], named.Acts[4].Tip!.Parts!);   // always, reviewed by a role cast there, for the asking role in its group: said before the press, an item of one menu under its scope
        Assert.Equal(("work.act.always", "work.act.always.in.group", "ws", "work.act.always.review"), (item.Menu!.Key, item.Group!.Key, item.Group.Parts!["place"].Args!["name"], item.Label.Key));
        Assert.All(new[] { named.Acts[0], named.Acts[^1] }, act => Assert.True(act.Menu is null && act.Group is null));   // once and no stand as buttons of their own
        Assert.Equal(("work.rule.review", "role.supervisor", "role.builder", "work.rule.scope.group", "ws", true), (group["answer"].Key, group["answer"].Parts!["reviewer"].Key, group["role"].Key, group["scope"].Key, group["scope"].Parts!["place"].Args!["name"], named.Acts.All(a => a.Confirm)));
        Assert.Equal(("pattern", "rm -rf build", "always-repository"), (named.Form!.Field, named.Form.Initial, named.Form.Send.Verb));   // every always keeps the field's pattern, prefilled with the suggestion
        var exit = Card(asked with { Place = "machine/repo", Suggestion = new("builder", ["rm -rf build"]), Role = "permissions", ToOwner = false }, "exit")[0].Acts;
        Assert.Equal(["yes", "always-repository", "always-repository:supervisor", "always-machine", "always-machine:supervisor", "no"], exit.Select(a => a.Verb));   // no group where the place has none; the exit is the owner's
        var scope = exit[1].Tip!.Parts!["scope"];   // a repository under the machine is no group
        Assert.Equal(("work.rule.scope.place", "repo"), (scope.Key, scope.Parts!["place"].Args!["name"]));
        Assert.Equal([("work.kind.land", "work.land.detail", "", "work.evidence.land"), ("work.kind.ask.part", "work.publish.detail", "", "work.evidence.piece"), ("work.land.decide", "work.land.decide.detail", "", "work.evidence.land"), ("work.land.decide", "work.land.decide.exit", "since", "work.evidence.land"), ("work.land.decide", "work.land.decide.vacant", "until", "work.evidence.land"), ("work.kind.change.check", "work.check.exit", "since", "work.evidence.land")], new[] { ("land", (string?)null, "owner"), ("ask.part", null, "owner"), ("land", "supervisor", "role"), ("land", "supervisor", "exit"), ("land", "supervisor", "vacant"), ("change.check", "reader", "exit") }
            .Select(k => Card(asked with { ActKind = k.Item1, Role = k.Item2, ToOwner = k.Item2 is null }, k.Item3))
            .Select(r => r.Single(x => x.Kind == "question") is var c ? (c.Title.Words!.Key, c.Detail!.Words!.Key, string.Join(",", c.Detail.Words.Times?.Keys ?? []), r.Single(x => x.Kind == "evidence").Detail!.Words!.Key) : default));   // a landing, a publishing, Delivery's decision (at an exit or a vacancy leading with since or until) and a requirement passed up (a review, never a landing's decision) each say what yes and no do, over what is decided on
    }

    [Fact]
    public void An_evidence_well_past_its_bound_is_captioned_by_what_is_decided_on_and_says_how_long_it_was_a_commit_to_land_a_piece_or_what_was_asked_to_run()
    {
        var asked = new Question("asker", "m", null, true, "w", "y", "n", "there", "read", T.AddHours(1), "a1") { Evidence = new string('x', 100), EvidenceLength = 70_000, AskerActor = "builder" };
        string Caption(string? kind) => WorkRows.QuestionRows([new QuestionState("q1", "q1", asked with { ActKind = kind }, "owner", null, [], null, 1, T, null)], id => new Words("actor." + id), _ => true, _ => true, _ => ["supervisor"])
            .Single(r => r.Kind == "evidence").Detail!.Words!.Key;
        Assert.Equal(["work.evidence.cut", "work.evidence.land.cut", "work.evidence.piece.cut"], new[] { Call.Run, IReviews.Land, Call.Part }.Select(Caption));
    }
}
