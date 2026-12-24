# 67. A different maker picks up last month's work

The north gallery prepared an admission card for the weather vane exhibit. It
replaced the wording. The south gallery used the same exhibit title for its own
card. Now a volunteer needs two details from the north gallery's approved card.
This is a new commission, with a new writer. The organiser has no reason to
remember a task number, keep a chat open or copy the card into the new request.

## What the team already knew

On 22 December 2026 we ran the following trial at `ddd5c3c` in two ordinary
workspaces. Neither had a repository. Each opening used the Host console. The
stand-in set up roles and accounts, allowed both roles to read the record, opened
the two cards, asked for one correction and opened the volunteer request. The Host
closed between operations. There was no standing instruction about either card,
no explicit lesson and no external send.

| Work | What was on record |
|---|---|
| North, task 146 | The first reading passed a card carrying ZB-029. |
| Same task after the change | The second reading passed the new line with JR-471. |
| South, same title | A later reading passed the south gallery's NS-613. |
| North, task 986 | The volunteer asked for the approved phrase and ticket number, separated by a slash. |

Claude Sonnet 5.5 wrote the cards and GPT-6.3 Astra high checked them. For the new
request the two makers traded jobs. Claude reported the model but no effort
(medium requested). Both writing sessions, 1004 and 1285, tried to read history.
All eight calls failed. The first refusal, at 1097, said that plain work was
reachable only through its own claim. The independent readers did not have the
record tool at all. After a revision, reader 1546 approved a request to paste
the card. The board said done in 106.4 seconds. The volunteer still had no slip.

## Where the evidence belongs

DeepSeek Flash proposed a project ledger and a handover package. Claude Opus 5.5
proposed project memory kept with the repository, with a decision's evidence and
supersession history. Both worked independently from the [purpose](../purpose.md).
A third reader compared both proposals with the current product. It identified
itself as OpenAI GPT-6. We requested GPT-6.3 Astra high. Its variant and effort
were unconfirmed.

We read Orca at `94436098b37`. In `src/main/ai-vault-search/session-search-service.ts`
the host can supply the search scope. Under the same directory,
`worker/session-search-readers.ts` reuses readers. In
`src/shared/native-chat/transcript/agent-session-handoff-context.ts` the first request
and the most recent exchange have priority when space is short. The gallery needs
one particular source, which may be in neither exchange.

[Task history](49-layer-5.md#reading-the-record) already records each submission,
reading, change of direction and result. [Lessons](61-learning.md) carry a
deliberately retained practice. Last month's admission card is evidence for this
request. It does not establish a practice for future exhibitions. We chose to
let the team consult the original record ([D52](../decisions/D52.md)).

The person can look up the same work in quick search. It matches the project,
title, request, visible notes, current result, material names and contents. Use
words from different fields together to distinguish two cards. It also reads
[what was said and done](91-history.md) in every conversation, and leads to the
line. Open the matching task for the versions and readings.

## Reading the original

With the role's permission, the writer and reader can independently use
`record`. For example, start with `{"about":"风标展","kind":"drafts"}`.
A match says where to look. Read `{"task":"146"}` to see what happened after a
match. Words said in a conversation with no task are found the same way and read
on by `session` ([note 150](150-what-the-person-said.md)). Pages run from the newest back ([D60](../decisions/D60.md)), so the first
entries are the latest and tell whether the match still holds. A later withdrawal
or correction might contain none of the words used in the search. The first
request in a sequence of pages fixes its boundary. A new request sees later changes.

A session's workspace and repository travel with the session. A task started
with neither can consult other ordinary work in that same unnamed place. A
named gallery and a repository in that gallery are different projects. Work
in another project can still go through a colleague there. The desktop and
console can read across projects. The starter lead, writer and reader receive the
tool. Existing roles retain their settings. A reader without this tool still
reads the sources in its brief. A retrospective still needs its declared tools.

The trial used a fresh [version 38](36-microkernel.md#store-compatibility) home.
Opening a purged store with an older build is unsupported.

## The second run

We repeated the three submissions and the volunteer request with the same roles
and makers. The stand-in supplied neither a task number nor an extract. On
December 21 at 21:04:04 UTC, task 996 opened. Writer 1014 (GPT-6.3 Astra high)
searched for 风标展 and read task 146. Two distinct calls for that task 3.461 seconds
apart returned the same entries at different record positions. Both came from
the writer. The independent reader 1171 (Claude Sonnet 5.5, medium requested,
effort unreported) searched for 风标展 and 入场卡 and identified the correction.
All four replies contained JR-471. None contained NS-613.

At 21:04:27 UTC the checked slip came back, 22.9 seconds after opening.
No one asked the organiser for the original. No revision was needed.

> 烛光留在海棠里/JR-471

A correct slip here demonstrates access to the evidence. The failed run also
shows that a reader can mistake a truthful explanation of a blockage for the
requested deliverable. A search alone cannot settle that judgement.
