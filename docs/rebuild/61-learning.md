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

## One operation with two audiences

Give the writer the `learn` tool in settings if it should be able to record experience.
A role with permission to leave a note gains no new power. The writer must hold the task.
A person can also record, replace or withdraw a lesson on a finished task through the
window or console. The following is a writer's call in the first column.

```json
{"audience":"project","text":"本栏目每份预告的最后一行固定写「风过白桦」。","why":"The editor explicitly asked for this on every notice."}
```

- `project` reaches writers and independent readers in the same workspace and repository.
  An agent can add only a verbatim excerpt of a request the person opened or a message the
  person left on that task. On a split, the part the person wrote is eligible. Inherited
  parent text cannot become the person's words through that split. Read-only retrospectives
  get project guidance only. Work checks the excerpt against the original and supplies its
  source in place of the agent's reason. The original reason remains in the history for
  inspection. Only the person can change project guidance.
- `role` goes to later writers in that role in the same place. A method can include the
  agent's own judgement. A later holder with permission can correct or withdraw a method
  an agent recorded there. Only the person can change an entry made by the person.

The writer or person names the current id in `replaces`, gives a reason and supplies either
new text for the same audience (which can be omitted) or `withdraw` set to true without text.
Work refuses a stale edit. One text may occupy 1,000 characters and a reason 300. Each audience has room for 4,000
characters of instructions including labels and separators, measured in UTF-16 code units.
A full audience refuses the addition and explains how to make room. No older instruction
silently falls out. The limits bound what travels, not the history of changes.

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
