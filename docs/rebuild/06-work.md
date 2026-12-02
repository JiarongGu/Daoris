# Wave 3: unit 6 (Work and authority)

Purpose: keep what the owner asked and what it became, decide by one policy whether an act needs a yes and whose, ask
every question with five outcomes and a named next party, and ask the owner only what the policy makes theirs. Ceiling:
12,000 / 9,000 lines; tests at most 0.7 of production. Builders read this note and `06-work-harvest.md`.

## What stays from the settled rules (D354, D356, D32, D336; the harvest has the sources)

- **One judge for every yes.** An act (its kind, from the actor and channel it comes through, never from anyone's words), at a place (machine,
  workspace, repository; the narrowest row wins) is classed `none` (passes, recorded), `role` (a role answers, never the
  act's author or anyone of its family) or `owner`. Nothing configured means nothing restricted. The seed: every kind
  `none`, except `history.rewrite` and `data.delete` (owner) and `policy.change` (owner, and fixed). An unreadable record
  classes every act `owner` and says so once; an unknown class reads `owner`. The record lives in the home, never in a
  repository: a branch cannot loosen it.
- **The policy changes only by the owner's own act**: a window press or a press through the Host's owner pipe, naming the
  proposal and its digest; a rule of the record only by the owner's "always" on their card and their held *Remove* in
  Settings. An agent's word, a relayed quote or a file saying "approved" never changes it.
- **The owner holds no role.** A role is a kind of answering (reader, intake, supervisor); its holder is an agent
  configuration. A role nobody holds is vacant and passes the question up its line (repository, then workspace, then
  machine supervisor). A question nobody could answer waits as vacant (a wait an agent holds, never the owner's; a holder cast
  meanwhile takes it, seen by a watch on `casting.json`, which the owner edits by hand; a touch of the file, or an error of the watch, is one
  read on a bus timer two seconds later, read again a few times while it cannot be read) for `vacancyHours` (the casting's, a day unless
  it says), counted from when it became vacant and kept in the question's facts and as a timer on the bus, so a restart keeps the count. Only then it reaches the owner once, as the final exit: one notice with the
  whole story (what, who held it and how long, why each could not, the one answer needed), told once, kept by the home.
- **An ask becomes quests without the owner's dispatch.** Where the casting holds an `intake` role, `Intake` puts the ask to it as a
  role question keyed by the ask, through the holder runner, and the press returns at once: the agent reads the ask, splits it and names
  the registered repository of each piece (its last message: `YES` and one JSON array of repo, title, brief); the question's answered
  fact publishes a quest for each, carrying the ask's requirements, and the composition starts their lines outside the bus's handler, for the host's life; then the answer is taken by the actor that asked
  (the routing it reads is the question's own field, never the words its holder is told). A piece for a repository the owner did not name is the act
  `quest.publish` of the holder that routed it: published with the rest where the policy passes it, else put to the party it names as a question of
  its own (its deadline a day past the casting's vacancy, so one nobody holds reaches the owner in time), whose yes publishes it. A repository that
  has a quest of the ask is published to no more by the intake's answer, nor a piece of a title it has there by the piece's own, and a piece asked once
  is not asked again, so an answer heard twice starts only what the first left. Where none is held, or the intake settles nothing (`NO`, no answer by
  its deadline, no registered repository named), or each piece it routed elsewhere ended without a yes, the ask is one quest for the repository the
  owner named. The `ask` verb and the window's ask press take this one path.
- **An agent's word never closes work.** A quest is Done only on code's proof (Delivery's landed witness), Declined only
  with a reason. Open → Taken (an atomic take) → Done | Declined; a builder's linked quest is published taken by the lines, in one fact; nothing
  leaves a close; one title is one quest.
- **A question to the owner carries** what it is in the asker's words, what yes does, what no does, where to look, how it
  is known, who asked on which model; construction refuses one without them. Those words are its holder's prompt's: the owner's card says the act's kind
  and what yes and no do in the catalogue's words, over the evidence it decides on (`13-window.md`, follow-ups). One wait is one row, counted once.

## The contract

```csharp
public sealed record AskId(string Value);
public sealed record QuestId(string Value);
public sealed record QuestionId(string Value);
public sealed record Requirement(string Words, string? Shows);            // the owner's words and what a done must show
public sealed record Act(string Kind, string Place, string Actor, IReadOnlyList<string> Paths);
public enum Class { None, Role, Owner }
public sealed record Verdict(Class Class, string? Role, string Rule, string Reason);

public sealed record Question(string Asker, string Model, string? Role, bool ToOwner, string What, string IfYes,
    string IfNo, string WhereToLook, string HowKnown, DateTimeOffset Deadline, string Subject);   // all required when ToOwner
public sealed record Answered(QuestionId Id, Outcome Outcome, string Words, string By, string Tier);

public interface IWork
{
    Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct);  // the owner's words, verbatim
    Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct);
    Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct);
    Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct);     // Done(witness) | Declined(reason)
    Verdict Judge(Act act);                                                      // pure, no model
    Task<QuestionId> AskAsync(Question question, Actor asker, CancellationToken ct);   // to a role's holder, or the owner
    Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null);
    Task<Answered> AnsweredAsync(QuestionId id, CancellationToken ct);         // read from its facts; TimedOut at its deadline
    Task<bool> TakeAnswerAsync(QuestionId id, Actor asker, CancellationToken ct);   // the receipt: the next ask is a new question
    IRowSource Rows { get; }                                                     // kinds `ask`, `quest`, `question`, `holder`
}
```

`Outcome` is Delivery's five (pass, red, refused, timed out, broken). The `Actor` (Kernel, D380) is the one the channel an
answer came through was opened to (the owner's seat, a holder's or a builder's session), never named in the words. A question is asked as
its asker's own minted actor (a job scoped to the run for Delivery, one minted for the ask for Intake, the part for Lines), recorded on the
question; an actor this home never minted asks nothing, and Work never stands in for an asker. One predicate decides independence: an
answer by an actor of the family of the question's asker, or of a maker of the work judged, is refused as `own-work`; a holder is minted for
its inquiry as its own family and must be the one bound to the question.

## Inside

- Asks, quests and questions are fact logs (the kernel's); every state is a fold. A take is a compare-and-set under the
  quest's lock. Question facts are enveloped for the bus (`15-bus.md`): a holder's turn is a request to it for the casting's
  `turnMinutes` (30 unless it says, never past the question's deadline), and one the bus ends `TimedOut` moves the question up its
  line; the question's deadline and its vacancy are timers. A question is `asked`, then `opened` once the bus holds what it opened
  for it, citing the asked fact; one asked with no `opened` (a kill came between) was never asked. An asker waits on the question's
  `question.answered` fact or its deadline timer, whichever comes first. Asking again with the same
  asker, role, place and subject returns the same question while it waits, and once answered until the asker writes `question.taken`
  by its own actor (the receipt), once it has acted on the answer; so an asker whose wait was cancelled, or that restarted, reads the
  answer it missed by asking again, and its next ask after the receipt is a new question. Taken before it is answered (what it asked about has
  changed), the question is withdrawn: the request it stands at ends, its deadline is cancelled, nobody may answer it, and a wait on it reads
  a refusal.
- The risk record is one file in the home (`risk.json`): rows of kind, place, class, role, and the rules the owner's
  "always" wrote; the judge reads it on every call (no cache that outlives a change) and records `risk.judged` with the
  rule and revision for each verdict it gives a hold.
- **Asks grow the configuration.** A permission ask carries its match (`Allowing`: the asking role, the tool, and the
  match as Claude Code's prefix rules name one: a command's first word, or its first two for a tool of subcommands such
  as `git push`; a file tool's act kind; none for a compound command). The owner answers its card once (yes), always for
  the role in its repository, in its room (the workspace above it, only where the place has one) or everywhere, or no; an
  always writes one rule (role, place, tool, match; made, by whose answer, last used, uses; `rule.made` in the risk log)
  before its yes. The judge passes an ask a rule fits (its role, its place or one below, its tool, its match or one that
  begins with it) before it reads anything else, so nobody is asked. A rule's uses are counted in memory and written by
  the first use a minute or more past the record's last write (any write carries them): a hit never rewrites the file
  each time, and a restart loses at most that minute's uses. Settings lists the rules; the owner's held *Remove* takes
  one away (`rule.removed`). Holders answer YES or NO only; the tidy that merges and drops rules comes with the assistant.

- A question to a role goes to its holder: Delivery's reader requirement and an intake agent both ask through here; the
  holder is resolved from the workspace's casting (a small declared table: role → agent kind and account rule), vacant
  when none, then up the line, then the final exit.
- The owner answers through `AnswerAsync` as the owner's actor; for M1 that is a press typed at the seat, the console that runs the Host
  (the shell's window comes in wave 4).
- Rows: `ask` (the owner's words, since when it was asked, its quests as children), `quest` (state, its repository as its `Class`), `need` (shape `Need`: one requirement of the ask, its `Shows` as detail, Done when every quest landed, Failed when all closed and one did not, with a `proof` row about each quest under it: landed as a short commit, which is code's measure, or not yet, how and when it is known; the requirement itself is read, never measured: when all landed it says so, as nothing checked its `Shows`; the proofs follow the order the quests were published), `question` (Waiting
  on its role's holder, or NeedsYou when the owner's, with its deadline and the acts `yes` / `no`), its title the question's own words and its answer's detail the outcome, who answered (an actor worded by `Describe`, never its id) and the holder's words, with the prompt Daoris put to a holder (bound with it, cut at 2,000 characters and written to the question log once for a holder; the holder's reply that merely repeats it is not quoted; an intake's lists its repositories by name, never by folder, which ride only the prompt sent to the agent) as a child row of kind `prompt` and shape `Well` (its title the words "what the holder was told", its detail the prompt) that the card folds under a press, only a child of that shape, and `holder` (an `Agent` row about the line a role question stands at, Working while the question stands: the role, the agent and account it is cast to,
  the tier it runs at; it goes with the answer). Words in
  `src/Daoris.Work/Words.json`.

## Behaviours to prove

1. An ask keeps the owner's words; publishing it makes a quest; two takers race and one wins; a close by an agent's word
   is refused, a close with a landed witness is Done.
2. The judge: the seed, the narrowest place winning, an unreadable record giving `owner`, a policy change refused unless
   it came from the owner's actor with the proposal's digest.
3. A question to a role reaches its holder; a vacant role passes up; nobody → one final-exit notice, never repeated after
   a restart.
4. An owner question missing a field is refused at construction; one answered from its asker's family is refused.
5. Each of the five outcomes reaches the asker through `AnsweredAsync`; one given while nobody waited is read by the asker's next
   ask of the same question, until the asker takes it.

## Slices

1. Asks, quests, the judge, the risk record, rows: behaviours 1 and 2.
2. Questions, casting, vacancy, the final exit, answering by actor: behaviours 3, 4, 5.
3. Later (wave 5): the shared host that exchanges quests, records and disclosed knowledge between machines; it serves no
   window and answers no machine path.
