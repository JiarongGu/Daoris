# 121. What the next person can check

A club asked for a notice. One editor looked up the time and asked a station which badge to wear.
Another took over and wrote the notice. A reader could tell that it named a time and a badge but could
not tell whether either was right. The change serves [goals 1, 3 and 9](../purpose.md).

## The record

The [board](../../src/Packages/Daoris.Work.Facts/Board.cs) already observes what the agents do. Its record of acts tells a
successor which actions might have taken effect. A short description of an action cannot supply the answer.
[Evidence](../../src/Packages/Daoris.Work.Facts/Evidence.cs) pairs each question and tool call with the answer that came back
on that same session and act. For a colleague already on duty the later reply identifies the question.
The driver identifies a connected service in the same description it gives the conversation. A name alone
does not determine whether a tool speaks for an outside source.

[Grounds](../../src/Packages/Daoris.Work.Facts/Grounds.cs) gives the next writer the answers and points out outstanding
questions. [Readings](../../src/Daoris.Work.Service/Readings.cs) gives the independent reader the sources
beside the request and the result. A writer's handover note, thoughts, directions to a helper and command
history stay out of that evidence. The reader can still consult the original material its role lets it read.

Each question names [the versions of the files that went with it](180-files-between-colleagues.md), and each answer the
files that came back. Both are given along.

Each item names its source. A failed tool is marked as such. Identical replies to the same question are
shown once. A cut names the entry that holds the rest, which the agent [can open](177-going-back-to-the-original.md), and the account says how many returns did not fit. Colleagues' answers come
first when choosing what fits. The record retains the calls even when the account cannot show them all.

## A desktop run

In a plain folder an editor running Claude Opus 5.6 took a single choice from the inbox after a restart.
A local tool supplied 07:35. A station reached through an installed ACP description supplied the green
armband. GPT-6.3 Astra took over and added the edition mark required by its own project instructions.
A fresh Claude Opus 5.6 session cited the tool and the station separately and checked the two local
instruction files. No notice was sent. The installed ACP program reported the model as `opus`.
