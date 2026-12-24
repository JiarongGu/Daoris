# 66. The tide table and the editor's note

The bird club wants one sentence its organiser can forward. A tide table lists several
groups, times and station codes. A note gives the club's heading, a reminder about
binoculars and an internal proof number. The estuary station knows the code book. It
needs the actual table to check the group and time. The editor needs both files. Only
the finished announcement belongs in the message to the club.

In [the previous trial](65-origin.md) the person typed all the facts into a request.
At `52fbc13` the task form had only that field for material. We sent a request and a
named CSV through the ordinary Host console. It refused the call with
`arguments.materials is not allowed`. Quoting the table by hand would make the editor
responsible for copying it correctly a second time. A path alone would give the next
reader whatever happened to be on disk when they looked.

## How to carry an original

DeepSeek Flash and Claude Opus 5.5 each read the [eleven goals](../purpose.md)
in a separate room. Both proposed a ledger. DeepSeek wanted a versioned package with
terms for its return. Claude suggested references to shared originals, with a snapshot
or a checked link. A separate OpenAI reader compared them to the running design. It
reported GPT-6. GPT-6.3 Astra high was requested, the variant unconfirmed. It found
the existing task could carry a version through assignment and review. We chose that
route ([D51](../decisions/D51.md)).

In Orca at `94436098b37`, `src/main/ipc/agent-attachments/agent-session-attachment-upload.ts`
takes local material into a session. A paste can give back a stored path.
`src/main/bots/bot-chat-attachment-references.ts` accounts for references left in chat
after storage is swept. We adopted selection on the desktop. The text belongs to the
task record, so a writer's room can go away without taking the source with it.

## Follow the table

The desktop reads a short text file as its words. A longer one, [a batch of them](182-many-files-at-once.md), or a file
of any other kind, goes as [the file itself](103-materials.md). The window and the console use the
same open request. A person can still give just the brief. Here is the part of the
request that carries material.

```json
{
  "brief": "给白鹭组写一句集合通知，请观测站核实潮汐表。",
  "materials": [
    { "name": "潮汐.csv", "text": "组名,站码,时间\r\n白鹭,K6,08:45\r\n苍鹭,C9,07:50\r\n" },
    { "name": "编辑便笺.md", "text": "开头用【潮间带】。提醒带望远镜。" }
  ]
}
```

The lead can ask a colleague to use the original table. It names the file in the
existing assignment. A colleague with no named material gets their own brief as before.

```json
{
  "children": [
    {
      "role": "observer", "workspace": "estuary", "title": "确认集合点",
      "brief": "查白鹭组的集合地点和时间，解释站码。",
      "materials": ["潮汐.csv"]
    }
  ]
}
```

When the station sends a correction, the person changes the original task. With the
new direction they supply just the new `潮汐.csv`. The note remains in effect.
The reader works from the current originals, the brief, the directions and the replies.
The writer's private notes stay in its room. The person can save the result text
that was read.

## Trial

Start from the two files. Move the first time and code to the other group in the new
table, keep the old file name, and close the Host during the second assignment.
Reopen the same desktop. A pass requires the station to receive only the selected table,
the corrected announcement to use the new row and the unchanged note, and a separate
reader to have the current sources. A request to supply the same material again, a stale
approval, or an ordinary task needing a repository would defeat the design.

The first run produced the right announcement and still failed. The station received
seven assignments after the correction. Its copy of the new table said version 1
while the club called it version 2. Work now passes on the selected version and
names the files and versions in the reply. The trial counts assignments as well as
checking the result. In the next run the station declined to confirm a place from
a table with no place names. The independent reader flagged the missing place.
We clarified in the station's role that the supplied code book was its own directory.

On 2026-12-22 the club and station used Claude Sonnet 5.5 (medium requested, effort
unreported). Codex GPT-6.3 Astra high read both announcements. These were real
sessions in two configured workspaces on a fresh [version 37](36-microkernel.md#store-compatibility)
home. Neither project had a repository. No message went out to the club.

- Task 151 opened at 19:05:34 UTC on December 21. Assignment 211.1 received just
  `潮汐.csv` v1. In 28.3 seconds the club got a checked sentence giving 石帆渡 at 08:45.
- At 19:06:06 the person replaced the table. The Host quit at 19:06:11 while
  assignment 736.1 was working. On reopening, another session continued that
  assignment. At 19:06:35, 29.6 seconds after the change, the second reading passed.
  The station had received just the table at v2. The reader had that table and
  `编辑便笺.md` v1. There were exactly two station assignments in all.

> 【潮间带】白鹭组请于 09:20 在风铃湾集合，记得带望远镜。

This run used the Host console. Separate page tests exercise file selection (at the
time including a slow read overtaken by another pick of the same name, where [both now stay](182-many-files-at-once.md#names)), a change of direction and
the download link. We then opened the same trial home in the desktop and clicked
the result link. WebView2 reported a cancelled download. Shenora's host had
cancelled it by default. With the window handing its plain-text result to WebView2,
the same click saved the 79 UTF-8 bytes of the checked sentence above, exactly.
A desktop test exercises that save in a fresh home. The full window trial remains on
the [roadmap](../../ROADMAP.md).
