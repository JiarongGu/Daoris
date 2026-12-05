using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>Work's rows as pure folds: the holder of a role asked about a line, a question's card with its requests, and what a said row reads (how many of its sessions ended, the repository of a session, and when it was said).</summary>
public class HolderRowsTests
{
    static readonly DateTimeOffset T = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    static readonly SaidState Said = new("a1", "export it and say so", "root", 1, T);

    // s1 was opened first and moved last: the order of the rows is the order of opening, not of the last move.
    static SessionState Session(string id, string repo, bool exited = false, string? landed = null, string? reason = null) =>
        new(id, "a1", repo, "session " + id, "brief", null, exited, landed, reason, 1, T.AddMinutes(id == "s1" ? 9 : 5));

    [Fact]
    public void A_said_row_counts_its_ended_sessions_and_stands_waiting_with_none_working_with_one_open_and_done_with_all_ended_and_a_session_says_where_and_how_it_stands()
    {
        Row Of(params SessionState[] sessions) => WorkRows.AskRows([Said], sessions).Single();
        Assert.Equal((RowState.Idle, T), (Of().State, Of().Since));   // no session was opened for it: nothing waits
        var mixed = Of(Session("s1", "api", true, "main@abcdef0123"), Session("s2", "docs"));
        Assert.Equal((RowState.Working, 1L, 2L, "line/s1,line/s2", T.AddMinutes(9)), (mixed.State, mixed.Figures!["done"], mixed.Figures["total"], string.Join(",", mixed.Children), mixed.Evidence.AsOf));   // its sessions by the line each runs as; known as of its newest session, never the moment it was read
        Assert.Null(mixed.Detail);   // the thread says its own progress
        Assert.Equal(RowState.Done, Of(Session("s1", "api", true, "main@abcdef0123"), Session("s2", "docs", true)).State);
    }

    [Fact]
    public void A_holder_asked_about_a_line_is_an_actor_of_that_line_while_the_question_stands_and_none_once_it_is_answered()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var question = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        var holder = new Seat("reviewer", "m/w/r", "stub", "any", "stub-large");
        var root = new Question("asker", "m", null, true, "may I?", "a", "b", "c", "d", t.AddHours(1), "line-1");
        QuestionState Open(string id, Question asked, string held, Seat? by) => new(id, id, asked, held, by, [], null, 1, t, null);
        var states = new[]
        {
            Open("q1", question, "role", holder), Open("q2", root, "root", null),
            Open("q3", question, "role", holder) with { Answer = new QuestionAnswer(new QuestionId("q3"), Outcome.Pass, "yes", "s", "stub-large") },
        };
        var rows = WorkRows.HolderRows(states);
        var row = Assert.Single(rows);
        Assert.Equal(("holder", Shape.Agent, "line-1", "role.named", RowState.Working), (row.Kind, row.Shape, row.Subject, row.Title.Words!.Key, row.State));
        Assert.Equal(("work.holder.on", "stub", "any"), (row.Detail!.Words!.Key, row.Detail.Words.Args!["agent"], row.Detail.Words.Args["account"]));
        Assert.Equal(t, row.Since);
    }

    [Fact]
    public void A_holder_row_is_titled_by_its_roles_words_and_not_by_the_role_id()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var asked = new Question("asker", "m", "builder", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        var row = Assert.Single(WorkRows.HolderRows([new QuestionState("q1", "q1", asked, "role", new Seat("builder", "m/w/r", "stub", "any", "stub-large"), [], null, 1, t, null)]));
        Assert.Equal(("role.builder", null), (row.Title.Words!.Key, row.Title.Authored));
    }

    [Fact]
    public void An_exit_card_lists_what_was_tried_under_one_heading_and_none_where_nothing_could_run()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var asked = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        QuestionState Exit(params Tried[] tried) => new("q1", "q1", asked, "exit", null, [], null, 1, t, null) { Tried = tried };
        Words Who(string? id) => new("actor." + id);
        var some = WorkRows.QuestionRows([Exit(new Tried("reviewer", "m", "turn"), new Tried("supervisor", "m", "unset"))], Who, _ => false, _ => false);
        var none = WorkRows.QuestionRows([Exit()], Who, _ => false, _ => false);
        Assert.Equal("work.tried.head", some.Single(r => r.Kind == "question").Detail!.Words!.Parts!["tried"].Key);
        Assert.Equal(["tried/q1/0", "tried/q1/1"], some.Where(r => r.Kind == "tried").Select(r => r.Id));
        Assert.Equal(("", null), (none.Single(r => r.Kind == "question").Detail!.Words!.Args!["tried"], none.Single(r => r.Kind == "question").Detail!.Words!.Parts));   // a heading over nothing ends the card on a colon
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
        Assert.Equal(("work.waits.request", "actor.holder", "actor.root", t.AddMinutes(45)), (open.WaitsOn!.Words!.Key, open.WaitsOn.Words.Parts!["who"].Key, open.WaitsOn.Words.Parts["next"].Key, open.Deadline));
        Assert.Equal([("request/rq-1", RowState.Failed, t), ("request/rq-2", RowState.Waiting, t.AddMinutes(30))], rows.Select(r => (r.Id, r.State, r.Since!.Value)));
        Assert.All(rows, r => Assert.Equal(("request", "line-1", null), (r.Kind, r.Subject, r.Class)));   // no call holds a request while its question waits
        Assert.Equal(("work.request.ended.bare", "actor.bus", "outcome.timedout", null), (rows[0].Detail!.Words!.Key, rows[0].Detail!.Words!.Parts!["by"].Key, rows[0].Detail!.Words!.Parts!["outcome"].Key, rows[0].Deadline));   // the outcome is the catalogue's word, a job's own English is not shown, and an ended request waits on nothing
        Assert.Equal((Shape.Fold, "work.talk.ask", "actor.builder", "outcome.pass", "stub-large"), (talk[0].Shape, talk[0].Title.Words!.Key, talk[0].Title.Words!.Parts!["asker"].Key, talk[0].Title.Words!.Parts!["outcome"].Key, talk[0].Evidence.Tier));
        Assert.Equal(("work.request.ended.bare", "call", "yes", "work.answer.detail.bare"), (settled.Detail!.Words!.Key, settled.Class, talk.Single(r => r.Kind == "answer").Title.Authored, talk.Single(r => r.Kind == "answer").Detail!.Words!.Key));   // ended by the answer, a request says its outcome alone (the words stand once, in the answer) and its call holds it
        Assert.Equal(("work.answer.unreadable", "actor.holder", "outcome.broken", "work.answer.detail.bare"), (unread.Detail!.Words!.Key, unread.Detail.Words.Parts!["by"].Key, unread.Detail.Words.Parts["outcome"].Key, job.Title.Words?.Key));   // Daoris's reading of an answer, or a job's English, is never an answer's own words
        Assert.Equal((Shape.Card, RowState.NeedsYou), (exit.Shape, exit.State));   // an agent's ask nobody could answer is root's decision card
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
        Assert.Equal((4L, false), (WorkRows.AskRows([Said], [], earlier).Single().Figures!["questions-earlier"], earlier.ContainsKey("run-1")));
    }

    [Fact]
    public void The_roots_card_for_a_permission_ask_says_what_it_is_its_places_and_what_yes_and_no_do_in_the_catalogues_words_what_it_asked_to_run_in_a_well_and_offers_a_rule_where_one_may_name_it()
    {
        static IReadOnlyList<Row> Card(Question q, string held = "root") => WorkRows.QuestionRows([new QuestionState("q1", "q1", q, held, null, [], null, 1, T, null, held == "vacant" ? T.AddHours(1) : null)], id => new Words("actor." + id), _ => true, _ => true, _ => ["supervisor"]);
        var asked = new Question("line:l:ask-1", "m", null, true, "Line l's builder asks to use Bash. Answer YES to allow it or NO to refuse it.\nrm -rf build", "on", "off", "line/l", "door", T.AddHours(1), "l")
            { ActKind = Call.Run, Places = "build", Evidence = "rm -rf build", AskerActor = "builder" };
        var rows = Card(asked);
        var (card, well) = (rows.Single(r => r.Kind == "question"), rows.Single(r => r.Kind == "evidence"));
        Assert.Equal(("work.headline.run", null, RowState.NeedsYou), (card.Title.Words!.Key, card.Detail, card.State));   // a permission card says its headline and no sentence about its buttons
        Assert.Equal((Shape.Well, "rm -rf build", "work.evidence", "evidence/q1"), (well.Shape, well.Title.Authored, well.Detail!.Words!.Key, card.Children.Single()));
        Assert.DoesNotContain("YES", System.Text.Json.JsonSerializer.Serialize(card));   // the holder's instruction is the holder's alone
        Assert.Equal(("yes,no", null), (string.Join(",", card.Acts.Select(a => a.Verb)), card.Form));   // a compound command: once or no, no rule
        var named = Card(asked with { Place = "machine/ws/repo", Suggestion = new("builder", ["rm -rf build"]) })[0];
        Assert.Equal(["yes", "for-60", "for-1440", "always-repository", "always-machine", "to-role", "no", "never-repository", "never-machine"], named.Acts.Select(a => a.Verb));   // From now on's items in one list, then Never's two
        Assert.All(named.Acts, act => Assert.Null(act.Group));
        Assert.All(new[] { named.Acts[0], named.Acts.Single(a => a.Verb == "no") }, act => Assert.Null(act.Menu));   // once and no stand as buttons of their own
        var always = named.Acts.Single(a => a.Verb == "always-repository");
        Assert.Equal(("work.act.always", "work.act.always.at.place", "ws/repo"), (always.Menu!.Key, always.Label.Key, always.Label.Parts!["place"].Args!["name"]));
        Assert.Equal("work.act.always.at.machine", named.Acts.Single(a => a.Verb == "always-machine").Label.Key);
        var role = named.Acts.Single(a => a.Verb == "to-role");
        Assert.Equal(("work.act.to-role", "settings/risk", "work.act.always"), (role.Label.Key, role.Opens, role.Menu!.Key));   // a link to the rules in Settings
        var tip = always.Tip!.Parts!;   // the rule it makes, said before the press
        Assert.Equal(("role.builder", "work.rule.scope.place", "ws/repo"), (tip["role"].Key, tip["scope"].Key, tip["scope"].Parts!["place"].Args!["name"]));
        var never = named.Acts.Single(a => a.Verb == "never-repository");
        Assert.Equal(("work.act.never", "work.act.never.in.place", "work.act.never.in.machine"), (never.Menu!.Key, never.Label.Key, named.Acts.Single(a => a.Verb == "never-machine").Label.Key));
        Assert.Equal(("work.act.once.tip", "work.act.no.tip"), (named.Acts[0].Tip!.Key, named.Acts.Single(a => a.Verb == "no").Tip!.Key));
        Assert.Equal(("pattern", "rm -rf build", "always-repository", "work.rule.matches"), (named.Form!.Field, named.Form.Initial, named.Form.Send.Verb, named.Form.FieldLabel.Key));   // the field is labelled Matches, and every rule keeps its pattern
        var exit = Card(asked with { Place = "machine/repo", Suggestion = new("builder", ["rm -rf build"]), Role = "permissions", ToRoot = false }, "exit")[0].Acts;
        Assert.Equal(["yes", "for-60", "for-1440", "always-repository", "always-machine", "to-role", "no", "never-repository", "never-machine"], exit.Select(a => a.Verb));   // the exit is root's
        var scope = exit[3].Tip!.Parts!["scope"];   // a repository under the machine is no group
        Assert.Equal(("work.rule.scope.place", "repo"), (scope.Key, scope.Parts!["place"].Args!["name"]));
        Assert.Equal([("work.kind.land", "work.land.detail", "", "work.evidence.land"), ("work.kind.ask.part", "work.publish.detail", "", "work.evidence.piece"), ("work.land.decide", "work.land.decide.detail", "", "work.evidence.land"), ("work.land.decide", "work.land.decide.exit", "since", "work.evidence.land"), ("work.land.decide", "work.land.decide.vacant", "until", "work.evidence.land"), ("work.kind.change.check", "work.check.exit", "since", "work.evidence.land")], new[] { ("land", (string?)null, "root"), ("ask.part", null, "root"), ("land", "supervisor", "role"), ("land", "supervisor", "exit"), ("land", "supervisor", "vacant"), ("change.check", "reader", "exit") }
            .Select(k => Card(asked with { ActKind = k.Item1, Role = k.Item2, ToRoot = k.Item2 is null }, k.Item3))
            .Select(r => r.Single(x => x.Kind == "question") is var c ? (c.Title.Words!.Key, c.Detail!.Words!.Key, string.Join(",", c.Detail.Words.Times?.Keys ?? []), r.Single(x => x.Kind == "evidence").Detail!.Words!.Key) : default));   // a landing, a publishing, Delivery's decision (at an exit or a vacancy leading with since or until) and a requirement passed up (a review, never a landing's decision) each say what yes and no do, over what is decided on
    }

    [Fact]
    public void A_card_offers_this_session_only_where_the_asker_session_is_open_and_only_once_and_no_where_a_stricter_rule_still_decides_naming_that_rule()
    {
        static IReadOnlyList<Row> Card(Question q, Func<string?, bool>? open = null, Func<Question, IReadOnlySet<string>>? effective = null) => WorkRows.QuestionRows([new QuestionState("q1", "q1", q, "root", null, [], null, 1, T, null, null)], id => new Words("actor." + id), _ => true, _ => true, _ => [], open, effective);
        var asked = new Question("line:l:ask-1", "m", null, true, "w", "on", "off", "line/l", "door", T.AddHours(1), "l")
            { ActKind = Call.Run, Places = "build", Evidence = "rm -rf build", AskerActor = "builder", Place = "machine/ws/repo", Suggestion = new("builder", ["rm -rf build"]) };
        Assert.DoesNotContain("session", Card(asked)[0].Acts.Select(a => a.Verb));
        Assert.Equal(["yes", "session", "for-60", "for-1440"], Card(asked, id => id == "builder")[0].Acts.Select(a => a.Verb).Take(4));
        var stricter = new Rule("builder", Call.Run, "rm *", "machine", null, Effect.Ask, "supervisor", default, "seed");
        var beneath = Card(asked with { Suggestion = new Suggestion("builder", ["rm -rf build"]) { Beneath = stricter } }, _ => true, _ => new HashSet<string>())[0];   // no answer takes effect
        Assert.Equal(["yes", "no"], beneath.Acts.Select(a => a.Verb));
        Assert.Null(beneath.Form);
        var words = beneath.Detail!.Words!;
        Assert.Equal(("work.permission.beneath", "rm *", "work.rule.review"), (words.Key, words.Args!["pattern"], words.Parts!["answer"].Key));
    }

    [Fact]
    public void A_card_leaves_out_each_answer_the_suggestion_lists_as_changing_nothing()
    {
        var asked = new Question("line:l:ask-1", "m", null, true, "w", "on", "off", "line/l", "door", T.AddHours(1), "l")
            { ActKind = Call.Run, Places = "build", Evidence = "x", AskerActor = "builder", Place = "machine/ws/repo", Suggestion = new("builder", ["x"]) };
        var card = WorkRows.QuestionRows([new QuestionState("q1", "q1", asked, "root", null, [], null, 1, T, null, null)], id => new Words("actor." + id), _ => true, _ => true, _ => [], _ => true, _ => new HashSet<string> { "session", "always-repository", "always-machine" })[0];
        Assert.Equal(["yes", "session", "always-repository", "always-machine", "to-role", "no"], card.Acts.Select(a => a.Verb));
    }

    [Fact]
    public void An_evidence_well_past_its_bound_is_captioned_by_what_is_decided_on_and_says_how_long_it_was_a_commit_to_land_a_piece_or_what_was_asked_to_run()
    {
        var asked = new Question("asker", "m", null, true, "w", "y", "n", "there", "read", T.AddHours(1), "a1") { Evidence = new string('x', 100), EvidenceLength = 70_000, AskerActor = "builder" };
        string Caption(string? kind) => WorkRows.QuestionRows([new QuestionState("q1", "q1", asked with { ActKind = kind }, "root", null, [], null, 1, T, null)], id => new Words("actor." + id), _ => true, _ => true, _ => ["supervisor"])
            .Single(r => r.Kind == "evidence").Detail!.Words!.Key;
        Assert.Equal(["work.evidence.cut", "work.evidence.land.cut", "work.evidence.piece.cut"], new[] { Call.Run, IReviews.Land, Call.Part }.Select(Caption));
    }
}
