# 61. What the next agent learns

[Purpose](../purpose.md), goals 3, 5, 9 and 11. [Decision D46](../decisions/D46.md).
A person wants an agent to learn something once and carry it to another day's work.
If that lesson was wrong, someone needs to be able to see where it came from, correct it
and tell which work it might have affected.

## The missing signature

Two nature columns prepare short notices. The first uses the signature 风过白桦. The second
has no signature. They are workspaces on one machine with no repository. In the first
request the editor explicitly said that every future notice in that column should end
with those four characters.

Before this change, Claude Sonnet 5.5 put the signature on the first notice. It also
inserted an unsupported line naming an editorial office. GPT-6.3 Astra high caught that
addition and returned a finding. The editor's own words were good evidence despite the
defect in the draft. After a restart the two makers traded roles. For the next notice
the person asked to use the column's usual signature if one existed, without guessing.
Both columns received unsigned notices. Both readings passed. The first column had lost
a fact the person had already supplied. [Carrying a single request](60-continuity.md)
could not help a new one.

## Where experience belongs

The [role profile](39-configuration.md) gives an agent its standing assignment.
[Notes and directions](49-layer-5.md#work) already follow one task. The [runtime](41-runtime.md)
already keeps the actual instructions, independently of the provider. The missing operation
was to select a piece of experience, say where it applies and carry exactly that version
into the next assignment.

Two designs made independently from the purpose both separated project evidence from the
writer's judgement. One stressed tracing the consequences of a wrong judgement. The other
proposed a new project ledger. The kernel record can already connect an edit to later
sessions. [Claude Code's memory](https://code.claude.com/docs/en/memory) distinguishes written
instructions from notes learned in use. [LangGraph](https://docs.langchain.com/oss/python/langgraph/memory)
scopes long-lived records across conversations. Here the scope is a project and, for a private
method, one role within it. That scope stays with Daoris when a different maker takes the work.

## One operation for three audiences

Give the writer the `learn` tool in settings if it should be able to record experience.
A role with permission to leave a note gains no new power. The writer must hold the task.
A person can also record, replace or withdraw a lesson on a finished task through the
window or console. The following is a writer's call in the first column.

```json
{"audience":"project","text":"本栏目每份预告的最后一行固定写「风过白桦」。","why":"The editor explicitly asked for this on every notice."}
```

- `project` reaches writers and independent readers in the same workspace and repository,
  including readers of a retrospective.
- `role` goes to later writers in that role in the same place. The role's private methods
  stay out of independent readings.
- `companion` goes with [the one at work](151-companions.md) to every role and place, and to no one else.
  It is refused where nobody in particular works.

A lesson can also name [the lines it came from](153-what-changed-their-mind.md), whoever said them.

[Note 62](62-correction.md) extends who can contribute and correct an entry. Work attributes
an agent's experience to its session. For words quoted verbatim from the person's request or
a message the person left on that task, Work supplies the source in place of the agent's
reason. The original reason remains in the history. On a split only the part the person
wrote can supply that attribution. An agent's own directions stay under its name.

A holder with permission or the person names the current id in `replaces` and supplies new
text for the same audience or `withdraw` set to true without text. An agent also gives its
reason. The person [can leave it out](225-where-words-belong.md#a-reason). This
works whoever made the earlier record. A role's practice is changed from that role,
and a companion's own from wherever that one works.
A stale edit cannot supersede a newer one. Runtime measures the assembled instructions
against the context available to the selected model. Work imposes no character budget.

## Following a correction

Work records each revision as `task.learned@1`. It selects versions when it creates a writer's
start or takes a reading request. A queued start keeps that selection through a retry. A
reader can therefore get a correction made since the writer started. Runtime records the ids
and contents with the request and keeps them with the role instructions, apart from the
current brief. The current request can override guidance. Helpers inherit their parent's
instructions. Reopening a session does not substitute today's versions for yesterday's.
An existing repository verdict may still be reused for the same candidate and reading inputs
under Delivery's usual conditions. A correction alone neither invalidates that verdict nor
schedules a new reading. A newly assigned reader receives the corrected guidance.

Open a task on the board to see the applicable history, who contributed each revision, the
source task, its reason and the sessions sent that version. A session appears there when its
run records the pinned entry among the inputs sent. A prepared session still waiting for
capacity does not count. A link establishes what the driver was given. It cannot establish
what influenced the model. Correcting an entry does not rewrite an answer or cancel work.

## A conversation without a task

The person also settles things in a conversation opened directly, with no task behind it. Before
[D60](../decisions/D60.md) such a conversation was given no lessons, and nothing agreed there could be recorded. It has the
same place and role as any other work, so it now goes by the same guidance.

- **At its start** it is given the lessons in force for its workspace, repository and role, and those of
  the companion it was opened with.
- **When they change** while it is open, the person's next message brings the whole current set once. A
  conversation can stay open for months, and a task elsewhere can have changed what holds. A task's writer keeps what it was
  assigned with, as D46 decided, and its reader is given what holds at the reading.
- **What is settled there** is recorded with the same `learn` tool. An agent leaves out `task` and means its own
  conversation. From the window the person uses the plus menu of the box, the *Context* pane, which also shows every version and puts it right, the
  menu of a line, or the console's `learn` on `session/ID`. The person's words
  are matched against what the person said in that conversation. Later tasks of the place are given the lesson with
  `conversation ID` as its source.

A correction that names a version no longer in effect is refused, and the refusal quotes the version that holds. The agent can
then judge again without another tool. `record` with `kind` `lessons` lists the versions, newest first, with
[how each stands](49-layer-5.md#reading-the-record).

## The same columns with learning enabled

On 21 December 2026 a local console stand-in opened the same requests and restarted the
host between stages. The first writer was instructed to extract an explicit standing
convention and keep a separate method for avoiding an extra signature. We removed those
training instructions when the makers traded roles. Neither the follow-up request nor the
new settings contained the signature or method. The recorded models were Claude Sonnet 5.5
(medium requested, effort unreported) and GPT-6.3 Astra high.

| Request | Writer and versions | Independent reader and versions | Last line | Time to verdict |
| --- | --- | --- | --- | --- |
| First notice | Claude 174, none | GPT 310, 216 | 风过白桦 | 21.3 s |
| Same column after restart | GPT 518, 216 and 223 | Claude 645, 216 | 风过白桦 | 12.2 s |
| Other column, identical request | GPT 753, none | Claude 902, none | No signature | 19.5 s |
| First column after correction and restart | GPT 1127, 1052 | Claude 1257, 1052 | 山雀来信 | 12.5 s |

The stand-in configured the machine and two workspaces, inspected the accounts, changed
the machine settings once to exchange roles, opened four requests and made two corrections.
No question went back to the person. No fix or retry was needed in these four requests.
The four requests took 70.3 seconds from the first opening to the last verdict, including restarts and edits.
All four readings passed. The first writer recorded the editor's words as 216 and a method
of checking each line backwards as 223. The console replaced 216 with 1052 and withdrew 223
in 1055. The final reader cited 1052. The instruction entries, the runs carrying them and
the board's lists of recipients agreed. The earlier sessions still pointed at 216 and 223.

The host test advances a controlled clock by seven months between closing and reopening.
That checks survival and separation at the driver boundary. The live run covers minutes.
A role must still judge what is worth recording. A literal excerpt can omit a qualification,
and two differently worded instructions can conflict. The source link and correction history
let someone check that judgement. There is no automatic inference of a standing rule from
ordinary conversation or from a passing verdict.
