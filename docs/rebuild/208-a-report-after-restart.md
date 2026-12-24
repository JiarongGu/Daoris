# 208. Finish a report after a restart

A person handed two measurements to a writer. The writer asked a colleague to check them. The desktop
closed before the writer produced the report. On reopening, the writer should be able to finish from
what came back. A second file of the same name should let the same people revise the report. The
person should still be able to open a separate conversation. This exercises goals 1, 4, 5, 6, 8 and 10
of [the purpose](../purpose.md).

## Two ways into a conversation

A [thread with the same tools](207-a-thread-found-again.md) can continue. At a change that does require
opening another thread, the [plain rendering](193-choosing-and-running.md) carries earlier requests
beside the new one. One such run answered the very first question again. Its first request said to give
only the time. The last asked for a notice. Both arrived, with only a short heading to distinguish the last.

[Entry.AfterPlain](../../src/Daoris.Runtime.Protocol/Driver.cs) now marks both ends of the earlier
conversation when joining history to a new message. All three plain protocols share this one join.
It leaves the original record, a regular new turn and the first brief unchanged. Dropping the old
requests would drop the material the new question was about. The tests check the strings at the
driver boundary. The live answers below are observations from individual conversations.

## Files and places

In WebView2 the host cancels the default browser navigation before the drop reaches the page.
The [page](../../src/Daoris.Page/src/core/page-box.ts) mistook that for another editor having taken the
files. An editor that takes files stops the drop from propagating. A drop that reaches the page can still
belong to its composer. The gallery covers the drop already cancelled during capture. In the desktop
the draft and both dropped files remained together, with one card for each file.

Starting a separate conversation from a working folder can meet another conversation using it.
The existing refusal identifies the holder. The [opening](../../src/Daoris.Page/src/assistant/opening.tsx)
offers its conversation and the existing choice to work without that folder alongside the draft.
The person keeps the words and can review them before sending. Nothing stops the earlier work.

## Windows run, 24 December 2026

The desktop ran on a separate Windows desktop. Its WebView2 loaded the built page at the development
origin for observation. The working profile had no Codex executable in its search path. The only
external models used for the report were Claude Opus 5.6 xhigh through an ACP extension and Grok 4.6 low.

1. The writer received a CSV and asked for a calculation. The colleague used the file and returned
   the difference and a test reference supplied only to the colleague. The desktop closed after this
   answer and before the file was written. The record showed the interrupted turn.
2. The reopened desktop continued the work. The report existed on disk with the reference, the two
   differences and their sum of 3,158 bytes. The measurements are requests to local programs.
3. Another opening and a second CSV of the same name added one channel without a baseline. The writer
   addressed the prior answer by session. The follow-up ran from that answer, received version 2,
   and identified the previously unseen total of 1,543. The writer updated the file and excluded the
   channel without a baseline from the comparison.
4. A separate planning chat received a room, a random reference and a proof label. After reopening,
   the writer asked that existing chat for the room and reference. Both came back. The proof label
   stayed out of the reply. After one more opening, the planning chat recalled the label.
5. In the [updated desktop](206-going-on-tomorrow.md), the person left an unsent draft in the
   report conversation and scrolled up to read an earlier exchange. The reading pane showed
   600 of 1,948 pixels. Closing and reopening the desktop restored the draft and the same
   position, 512 pixels from the top.
6. A planning agent had instructions to hand back every result. It did so when given a file by
   the person, ending that conversation. The writer saw the refusal and left the report alone.
   In the next run the test role used ordinary replies with the person and handed back answers to
   colleagues. In its own conversation it kept a reference sheet. The writer sent both earlier
   tables with [one question](205-between-conversations.md). All three files had the same name.
   The planner reported versions 2 and 3, two and three channels, totals of 1,941 and 3,484 bytes,
   and the reference from its own first file. The writer repeated these figures and the planner
   was waiting for the person again. The busy recipient and two questions across a restart are
   separate scripted cases in note 205.

7. In the writer's conversation, the plus menu opened the conversation search. Selecting the
   planner left an editable draft. After reopening the desktop, typing @ and part of the title
   found the same planner. The writer sent one question through Daoris. The planner answered
   with its reference and the counts of two and three channels. The record showed one question
   and one answer, with both conversations available for the next message.

## Showing the same versions to the person

The planning agent saw the right numbers. The original desktop showed two cards of the same name
with only their sizes to distinguish them. Its materials list included only the planner's own sheet.
The [view](../../src/Daoris.Views/SessionRows.cs) now includes incoming questions and shares the
[version index](../../src/Packages/Daoris.Runtime.Context/NamedFile.cs) with the runtime. The question's
files can arrive out of order. Assigning numbers again in display order would switch their meanings.
The cards keep the original name and address. Their second line can show the recipient's version.
The desktop recognises the material suffix by its existing message boundary, while the agent keeps
all the original instructions.

## Six turns through three processes

In a separate Codex run the input was a schedule with a random room number. The first three turns on
GPT-6.3 Astra went from medium to high and back to medium. The next two after closing and restarting
the host went from medium to high. After a second restart the sixth was still high. The same thread
served all six turns across three processes. The two resume responses included earlier turns. Only
the first outgoing turn carried the schedule. The final notice contained the right time, place, number
and headcount. A separate run with an intentional change to the launch environment forced a fresh
thread for the last question and also returned a correct notice.
