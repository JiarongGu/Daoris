# Daoris (道衍) — roadmap

[The purpose](docs/purpose.md) holds the eleven goals the person confirmed (D38). Daoris is an
Agent OS for one person's projects. People bring words, material and decisions. Agents from different
makers work together on the person's behalf. A conversation, a document, a choice between alternatives
and a change to a program are all ordinary work.

[The decision](docs/decisions/D42.md) of 2026-12-21 replaces the earlier development sequence.
[Note 54](docs/rebuild/54-layers.md) records the implementation we started with.
[TASKS.md](TASKS.md) holds the inventory and [the archive](docs/task-archive.md) holds receipts.

## What comes next

[The desktop and collaboration delivery](docs/task-archive.md#desktop-and-collaboration) builds on [a session that changes hands](docs/rebuild/74-grok.md).
It includes companions, work between projects and conversations, WSL and shares, independent packages and the choice of model.

The review on 24 December identified three things to try together on that build. The evidence in each note covers its own part.

| Order | Responsibility | What a run must establish | Goals |
|---|---|---|---|
| 17 | Work that is handed out comes back | Ask another project a question that changes nothing in its repository, and one that does. Add a requirement while the result is being checked, and let somebody else check it. The lead gets the final answer itself, the newest requirement is met by somebody, and no author checks its own work without the person being told. The same holds without any repository. | 1, 2, 3, 4, 6, 10 |
| 18 | The desktop keeps working | Use the person's own setup on Windows and in WSL. Let one place start slowly, an approval outlast a failed write, a sign-in change and a program refuse to end. Another conversation still receives, sends and stops, and the one that failed goes on where it was. | 5, 6, 7, 8, 9 |
| 19 | One set of interactions and one contract for developers | Write in Chinese without a sentence coming back, leave a form with Escape and find the words again, and meet the same menus everywhere. A stranger starts Daoris from a fresh clone and attaches Hal to a program of their own by what the notes say. | 6, 10, 11 |

Next, make [the window run](#s1-the-loop-passes-once-for-real) on this tree. Reconsider what follows from that run.

## The order by goal

**Carry one session between makers.** [A session changes hands](docs/rebuild/74-grok.md)
follows Claude handing a library notice to Grok and a separate Codex reader checking both
lines. Runtime owns the handover and the driver translates the turn ([D59](docs/decisions/D59.md)).

**Run with a different driver.** [A third driver at work](docs/rebuild/73-ports.md)
follows a reading across three providers. Check account capabilities, file names and program
environments against the system that runs them ([D58](docs/decisions/D58.md)).

**Change the drivers without changing the team.** [The driver boundary](docs/rebuild/72-drivers.md)
keeps a maker's protocol and an operating system's calls outside the shared host ([D57](docs/decisions/D57.md)).

**Follow a question through the team.** [The bilingual notice](docs/rebuild/71-relay.md)
takes a new question back to the service desk. Let the independent reader check the source
of the answer ([D56](docs/decisions/D56.md)).

**Keep one lifetime for a task's space.** [The follow-up across the project](docs/rebuild/70-scale.md)
checks that a writer can resume in its room or checkout. A checkout alone needs a Git save
([D55](docs/decisions/D55.md)).

**Across the project, keep one account of the work.** The [whole-system
review](docs/rebuild/69-whole.md) follows an assignment from the request
to the desktop and checks which facts govern replies, replacements and
recovery ([D54](docs/decisions/D54.md)). The person's full window run
below is still outstanding.

**Twelfth, answer once.** The writer of a [postcard](docs/rebuild/68-unfinished.md)
needs a name that only the person can choose. Keep the question through a restart
and carry the answer through to the checked card ([D53](docs/decisions/D53.md)).

**Eleventh, consult earlier work.** A [gallery volunteer](docs/rebuild/67-recall.md)
needs details from an approved card. A new writer and a separate reader can find
the source in the right project ([D52](docs/decisions/D52.md)).

**Tenth, work from the originals.** A [club editor](docs/rebuild/66-materials.md) brings
a tide table and a note. The team can share just the table with the station, replace
the table and check the finished text against the current sources ([D51](docs/decisions/D51.md)).

**Ninth, create what the work needs.** A [local bulletin](docs/rebuild/65-origin.md)
needs a place of its own for the first issue. The team can establish it and use it again
for a correction. A draft can stay in an ordinary workspace ([D50](docs/decisions/D50.md)).

**Eighth, let the team take the first step.** In [the reading club](docs/rebuild/64-initiative.md)
one sentence asks for a draft or an update. The receiving role chooses whom to involve and
what to deliver. A person who already knows the destination can start there in one action
([D49](docs/decisions/D49.md)).

**Seventh, carry one request across kinds of project.** In [the meeting notice](docs/rebuild/63-across.md)
the activities team needs a change to a website. The website editor needs the activities team's
answer. Both assign work through the same relationship ([D48](docs/decisions/D48.md)).

**Sixth, let colleagues correct work.** In [the renamed column](docs/rebuild/62-correction.md)
a writer corrects what its predecessor recorded. A lead can intervene in delegated work.
The roles decide when a change should go to the person ([D47](docs/decisions/D47.md)).

**Fifth, learn and correct mistakes across assignments.** In [two nature columns](docs/rebuild/61-learning.md)
the next writer comes from a different maker. It needs to retain the first column's convention
without applying it to the second. A reader judges the result without inheriting the writer's
private habits. A correction must leave the earlier work explainable ([D46](docs/decisions/D46.md)).

**Fourth, keep many kinds of work going.** In the [birdwatching example](docs/rebuild/60-continuity.md)
one writer hands on a meeting phrase while another prepares a shopping list. The host stops.
Both requests need to continue with their own work intact ([D45](docs/decisions/D45.md)).

**Third, let agents hand over unfinished work without going in circles.** In the
[plant exchange example](docs/rebuild/59-handover.md), the person asks for an announcement
and answers one question. The agents find the missing information, decide who continues
and bring back a checked result ([D44](docs/decisions/D44.md)).

**Second, let a team organise its own work.** In the [stargazing example](docs/rebuild/58-team.md),
an agent decides which projects can help, hands over parts of the work and brings their answers
together when the person changes the plan. The person sets responsibilities ([D43](docs/decisions/D43.md)).

**First, one request across agents.** In [the book club example](docs/rebuild/57-renewal.md),
a person asks for a draft. While one agent is checking another's work, the person changes the request.
They can leave and return to the same work. They receive the current draft with the evidence of who
checked it. The entire example works without a repository. It covers goals 1, 2, 3, 4, 6 and 8.
The [runs](docs/rebuild/57-renewal.md#returning-to-a-finished-request) include reopening during a
reading, revising an approved result, reading both versions in the window and stopping during work.
The [wording check](docs/rebuild/57-renewal.md#keeping-the-approved-wording) also exercised
a follow-up that depended on the exact text of the approved result.

The order below is for designing Daoris. It prescribes no sequence of jobs for the agents who use it.
Each row is a whole responsibility. Reconsider the next row in light of what actually happened in the
previous run. A new design starts from the goals, with implementation choices made at comparison time.

| Order | Responsibility | What a run must establish | Goals |
|---|---|---|---|
| 1 | [Carry one request across agents](docs/rebuild/57-renewal.md) | The changed request survives a handoff and a restart. An independent check of the old draft cannot finish the new request. The result returns to the person. | 1, 2, 3, 4, 6, 8 |
| 2 | [Let a team organise its own work](docs/rebuild/58-team.md) | Give a lead a request that needs help across two projects. It seeks help, delegates, responds to a change of direction and brings the results together without the person assigning each part. | 1, 2, 6, 10 |
| 3 | [Let agents hand work on without going in circles](docs/rebuild/59-handover.md) | A question reaches the person or a colleague who can answer it. The answer travels with the work within its scope. The agents change hands and finish without repeating a question or passing the work back and forth. Compare each maker's actual settings with direct use. | 1, 2, 3, 4, 6, 7, 9 |
| 4 | [Keep many kinds of work going](docs/rebuild/60-continuity.md) | Move unfinished work voluntarily and at a limit. Recover after interruption, show a silent stall and share the machine without losing work or exceeding a limit. | 1, 4, 8, 10 |
| 5 | [Learn, correct and remember](docs/rebuild/61-learning.md) | Find the source of a repeated mistake. Correct it and show what the next agent actually received, what changed across projects and which decisions still hold after months of use. | 3, 5, 9, 11 |
| 6 | [Let colleagues correct work](docs/rebuild/62-correction.md) | Correct a standing instruction across makers and change a delegated assignment. Trace the author, the affected work and any intervention the person chose to require. | 1, 2, 5, 6, 7, 9 |
| 7 | [Carry a single request across kinds of project](docs/rebuild/63-across.md) | A request needs both a colleague's answer and a change to a repository. Follow one delegation, change of direction and independent judgement across that boundary. Apply the repository's requirements to the change it receives. | 1, 2, 3, 6, 10 |
| 8 | [Let the team take the first step](docs/rebuild/64-initiative.md) | Give the team the desired outcome. Leave the people, destinations, order and verification to the roles. Compare a draft, a publication and a request addressed directly to the site. | 1, 2, 3, 6, 10 |
| 9 | [Give a new project a home](docs/rebuild/65-origin.md) | Start without a registered destination. Follow the first issue, a restart, an amendment to the same issue and a draft that needs no repository. | 1, 2, 3, 6, 7, 10, 11 |
| 10 | [Work from the originals](docs/rebuild/66-materials.md) | Hand the station a table. Keep an editor's note with the club. Replace the table, restart and verify the source and text of the announcement. | 1, 3, 4, 6, 8, 10, 11 |
| 11 | [Consult earlier work](docs/rebuild/67-recall.md) | Change a card, restart, switch makers and use the current wording for a new request. Distinguish a more recent card in another workspace. | 1, 3, 4, 5, 6, 10, 11 |
| 12 | [Answer once](docs/rebuild/68-unfinished.md) | Reopen while the writer waits for a signature. Answer once and check the printed text. Ask separately for a list of missing details. | 2, 3, 4, 6, 8 |
| 13 | [Across the project](docs/rebuild/69-whole.md) | Reopen the tide-table task. Find the request, colleague and checked result. Quote a restart notice without losing an attempt. | 2, 4, 6, 8, 10, 11 |
| 14 | [Shared lifetimes](docs/rebuild/70-scale.md) | Reopen while a task owns its space, continue its work and return the space. Keep a pending save visible. | 1, 4, 6, 8 |
| 15 | [A question for the desk](docs/rebuild/71-relay.md) | Let the team go back to a role for a different job, carry the evidence through the handover and distinguish the next wait. | 1, 3, 4, 6, 8 |
| 16 | [The driver boundary](docs/rebuild/72-drivers.md) | Build the host without concrete drivers. Choose among three providers, honor the platform's folder rules and reopen the bilingual notice. | 1, 4, 6, 8 |

The [meeting notice](docs/rebuild/63-across.md) brings the [route change](docs/rebuild/62-correction.md) and
[repository delivery](docs/rebuild/55-own-work.md) into the same request.

The first responsibility already includes steering, stopping, permission decisions, independence and
recovery where they affect one request. Later work extends their reach. An agent's role and the person's
settings govern the agent (D39). A project supplies its own tools, materials and conditions for accepting
the result (D3). A project can gain a new capability without requiring other projects to use it.

## How to tell whether the direction is right

Follow one request from the person's first words to the result they receive. Include returns for
correction, replaced agents and work carried on under a new identifier. Record the following separately.

- Decisions only the person made, questions repeated and defects they found after delivery.
- Actions a stand-in took, including preparing a brief or clearing a blockage outside Daoris.
- Work the product did, including retries, waiting, each check's evidence, rework and the makers and
  model tiers that actually ran. Report elapsed time separately from overlapping work.

A press records a channel (D40). A press that changes several records is still one intervention.
A task count cannot measure the work a person had to do. In [the third S4 run](docs/rebuild/55-own-work.md#the-third-run)
the stand-in opened sixteen tasks, seven to carry on work that had ended. The repeated attempts
belong with the original request when judging cost.

Revisit the depth and cost of verification when repeated returns or repeated checks delay delivery,
when a stand-in has to start the same work again, **or** when a defect escapes. Record what changed
between attempts, what each check added and what the project required. Keep evidence for the
current result and the effective request. No project check is waived by this planning decision.

A useful counterexample for every design is an ordinary request that needs no files. Conversely,
when a development project does require a clean copy, a build, independent review and a landing,
its own requirements must still hold. A stand-in completing either example is evidence of what
remains to be built.

## How a piece is built

1. Give two designers from different makers the relevant [purpose](docs/purpose.md) alone, in
   separate rooms. Each reports its maker, input and independence. A third agent compares their
   designs with existing behaviour, decisions, prior art and real runs. Record disagreement and
   the observation that would change the choice.
2. Design one complete responsibility. Split internal work where people or agents can work
   independently. Keep related interfaces, readers, writers, callers, tests and documentation in
   the same delivery. Write the final behaviour's test first and see it fail. Remove the way it replaces.
3. Build and check the changed projects as [the brief](AGENTS.md) describes. This repository
   requires its own checks, a close reading and a wide reading from another maker where available.
   Record fallbacks. Review the complete change and run `node tools/rebuild-checks.ts --all` at
   the end of a step. Delivery lands on a press. Where it cannot, record the authorised step-in
   with `tools/land.ts` after both readings.
4. Record the proving run. Before the next block, compare the outcome with the original request.
   A separate small fix can stand alone. An internal implementation milestone never needs a
   separate release merely to let the next part use it.

### What binds every step

Preserve the boundary between the kernel's mechanisms and the policy above them (D20).
Redesign any layer where the responsibility requires it. For each change to a shared mechanism,
name the need it serves, existing alternatives and which older path it retires. Keep real failures
and the evidence behind platform choices. The old rule to stop if main stays red for four hours stands.

Before real use, fix a finding if it can lose work, run two agents in one place or exceed a limit the
person set. Correct false statements and faults observed in real use. Record other uncertainties with
a way to test them. A fix cycle that fails to converge calls for a fresh look at its cause.

Until the surface run below passes in full, everything is plain text and only permissions are judged.
The original end condition remains in force. Local operation needs no remote. Machine-local state
stays on the desktop. Every use of a model reports what actually ran.

## Evidence from the earlier plan

The S numbers below locate evidence and requirements that still matter. The previous order, including
every original experiment, is in `git show 9088424:ROADMAP.md`. It no longer schedules work.

### S1. The loop passes once for real

The sentence that ends the surface layer remains this one. On a real repository, a person at the
window signs an account in, asks in their own words, a real agent builds, the checks and a reader of
another maker pass, it lands, and that person saw and answered everything through the window.
The new install then starts clean, with a fresh home, workspaces set up again and accounts signed in
again (D4). [An automated window run](docs/rebuild/221-working-across-makers.md) reached a landing with a
Claude builder and a Codex reader on accounts already signed in. The person's sign-in and run through
the window, including starting again with the new install, remain open.

### S2. The documents tell the truth

The purpose is recorded in one place. [Decisions](docs/decisions/README.md) preserve the reasons for
past choices. [The document router](docs/README.md) points to current design notes.

### S3. Daoris carries one piece of its own work

[Note 55](docs/rebuild/55-own-work.md) records this project's first landing, later readings by Codex
and the work that still needed a stand-in. The first landing here with Codex readings was `84443e6`.

### S4. Sustained use

[Note 56](docs/rebuild/56-sustained-use.md) records the earlier attempt. Its ten parts no longer
define separate root tasks. Preserve the cases that exposed missed handoffs, repeated attempts,
capacity waits, quiet agents, restarts and work left without a holder. Exercise them in the
responsibility where they arise.

### S5. What a role starts from, and the reviewer's ground

Record which sources shaped each agent. Give a checker the effective request and the project's
grounds for judgement, without the author's private instructions or trail. Compare what the agent
actually receives with direct use, including each maker's settings and tools.

### S6. The door for a wish

A person should be able to ask in ordinary words. An agent can ask another role, involve another
project, and return an intelligible result. Preserve the earlier assistant's use cases when
retiring its unbuilt implementation.

### S7. The person's side

Keep decisions, interventions and questions understandable. A person can decline, steer or stop,
delegate answers within scope, and see which choices agents made. Check whether an unanswered
question survives closing the window and can be answered later.

### S8. The watch

A stall should be visible without anyone watching. Verify that the mechanism can distinguish
silence, a resource wait and a pending decision, and test what happens on a change of provider version.

### S9. Books, and pulling an agent back

Verify the origin and scope of memory, its correction and its effect on later work. Include a
deliberate move to another maker, even when the original account still has capacity.

### S10. The drivers' second pass

Role settings must mean the same thing when a person changes makers. Check how tools, background
work, permission prompts and long conversations behave in each maker's own program. Disclose
differences between the requested and effective settings.

### S11. As real use asks

Keep the earlier triggers for account use, a third maker, cross-project work, shared resources,
record continuity and documentation. For S11b include the cost of requiring every check in actual
use, alongside defects after delivery and work outside software. Reconsider the scope with
evidence from the entire request.

### The dated list

The window run, real handoffs in both directions, another maker's audit of the rules and memory
that shape agents, and an independent reading of the order remain open until evidenced.

## Replanning

At each block's end, or when evidence puts the order in doubt, reconsider it from the purpose
and the recorded runs. An independent maker reads the proposed order before it lands. Preserve
the reasons for changes and report questions that only the person can decide.

## Growth criteria

New makers declare their abilities and prove the common contract. Account and resource policy
need usage evidence. A new integration needs a real project to use it. A release requires the
declared checks and rehearsals. Adoption and publication remain the person's call. Development
is currently unpublished `0.0.x`. The [Windows desktop archive](docs/rebuild/232-desktop-distribution.md)
takes an explicit version. An installer and a public release workflow remain open. A local
package build takes [the version it is given](docs/rebuild/140-packages.md#consume-a-build).
