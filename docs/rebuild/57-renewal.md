# 57. One request across agents

Design adopted 2026-12-21 under [D42](../decisions/D42.md). This is the target for the first whole
responsibility in the [new order](../../ROADMAP.md#the-order-by-goal). A claim that the product does it
needs a run. [Note 54](54-layers.md) records the layers that existed at the start.

## What the person sees

The person gives an agent some material and says what they want. They can leave, return, amend the
request or stop it. They can see who is working, what needs a decision and what came back. When the
work is complete they get the result itself and a short account of what was checked and by whom.
The account can stay beside the result. A request for two sentences should yield two sentences.

A project may consist of conversations and material the person supplied. The agents may use a folder
or a particular tool when the work calls for it. The person need not name a project, tool, role,
repository or way of checking before asking for help.

## A concrete test of the design

Someone wants a draft announcement for a Saturday book club. They give three messages. On Monday
the plan was 2 pm in the small hall on the first floor, with a book each member has read. On Wednesday
the venue changes to the reading room on the third floor. On Thursday the host says a handwritten
excerpt can replace the book. The person wants a source line and a draft only.

While another agent is checking the draft, the person adds “Half an hour later. Make it two sentences
for the group. Leave the internal notes out and don't send it.”

One acceptable result is “Come to the third-floor reading room at 2.30 pm on Saturday for book club.
Bring a book you've read or a handwritten excerpt to share.” A checker can explain which information
changed and which stayed in force. The person can see the sources separately. Nobody has sent the draft.

The agent decides what the three messages mean. There is no rule about announcements, weekdays or the
number of sentences in Daoris. A grant to send a message and a request to draft one are different things.

## What must survive a handoff

| Evidence | What it establishes |
|---|---|
| Original words, material and later instructions, in order, with their sources | The next agent can distinguish what the person changed from an agent's interpretation. The original remains available. |
| The work each agent took on and what it was given | A replacement can pick up the work. The checker can see the request and grounds for judging it without inheriting the author's private trail. |
| A particular result and the instructions it answers | The checker knows what to inspect. A late answer to an earlier request cannot finish the current one. |
| Independent judgement and its evidence | The result's author cannot accept it. The actual maker, model and effort where known are visible. A fallback is disclosed. |
| What remains owed, to whom and why | A restart can recover the next action. A stop stays stopped. An uncertain outcome stays visible until resolved. |

An amendment keeps the identity of the work. It can change the intended result after a draft or even
after a previous result was accepted. The previous result and judgement remain true of their own
version. A new judgement is needed for the changed request. A late response must never silently replace
the current result. Where a decision requires the person, show the decision and its effect in plain words.

## Responsibilities and boundaries

The [kernel](36-microkernel.md) supplies committed facts, ordered reads and the lifecycle of requests.
It has no notion of what counts as a good announcement. Configuration supplies the agents' settings.
The runtime and drivers give agents their working context and report who actually ran. The collaboration
logic associates the person's words, each handoff, the result and its judgement. The surface makes that
record usable and allows the person to intervene. The same operations must work after the window reopens.

Keep one source for the effective request. A writer may also need its notes, a checker may need project
decisions, and a recipient may need only the final text. Those differences do not justify three separate
interpretations of the person's changes. The checker's independence concerns the author's private context,
not the person's instructions.

The development project is a useful second example. Its result can be a change on a particular line.
Its own [requirements](../../daoris.json) then apply, including proof in a clean copy and review of the
change against the effective request. The same project can ask for a discussion or a draft without
asking anyone to change a file. A repository's presence does not decide what the person meant.

## The comparison

Claude Fable 5.2 and DeepSeek Flash each received the same eleven goals without this tree. Both put a
durable account of work and independent checking before expanding the team. Fable's first example
required a repository. DeepSeek allowed ordinary material but deferred changing direction. Either
restriction loses part of the example above. A separate Claude Opus 5.5 session compared DeepSeek's
proposal with Fable's earlier purpose-only design and the current system. That session used the
19 December version while the new answer was pending. The two Fable proposals count as one maker's view.

The existing record and independent readers give a starting point. Neither another store nor a
permanent sequence of planner, writer and reader roles follows from the goals. What matters is the
record of the request and the independence of the judgement. Keep the person's settings in charge
of which agents can take the work.

## Evidence for accepting the whole

Use the same request throughout. Start from ordinary material without a repository. Have a second
agent receive the first draft, amend the request, then deliver the old verdict late. Close and reopen
while work is outstanding. Verify that the current request and the checked draft agree, that the earlier
verdict cannot complete it, and that a second reopening does not repeat the work. Exercise stop on a
repeat of this scenario. Show the result, its sources, the actual participants and any missing evidence.

Use controlled agents and a controllable clock for reproducible orderings. Then run the example with
real agents from two makers. Record the person's decisions, the actions of any stand-in, and automatic
retries separately. A single instruction affecting several agents is one intervention. A seat identifies
the channel only. Count preparation outside Daoris, too. If someone has to rewrite a brief, assign
the next agent, remember a correction or assemble the final text by hand, name that gap in the run.

The proof for this responsibility and the outstanding [window run for a development project](../../ROADMAP.md#s1-the-loop-passes-once-for-real)
answer different questions. Record each separately.
