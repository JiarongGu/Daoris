# 128. Work inside a reply

[114](114-reading-a-reply.md) settled how a finished reply reads and [115](115-what-a-reply-hands-over.md) what it hands
over. This is about the time before that. While a reply is written the person wants to know what is being done, which
files have changed already and what a command said, without losing the line they are at.

The behaviour was compared with the chat of the installed Claude Desktop, version 19.56994.1.0. Its groups of actions
have one line, a changed file has a bar of its own with the lines added and removed, and output that was cut says so.
Daoris had the groups, the folding and the following. What it lacked is below. Only the behaviour was taken. The
components, words and data are ours.

## What changed

| Before | Now |
|---|---|
| A changed file was a count until the reply ended | Each changed file has a line under the work that changed it, with its lines added and removed |
| The line of a running group said which step it was at | It names the act under way, then what is already done |
| Between two quick acts the line jumped to the count and back | The act that ended stays named for 0.7 seconds, unless words follow it |
| A command and what it returned were two boxes | One terminal, with the command on top. Other inputs are listed by name |
| Output that was cut only said so | Where the whole is kept, the line opens it in the reader beside |
| One act that changed five files counted as one | The host's own count is used, in the line and in the summary |
| Going back from the reader led to a stretch of work | It leads to the very act, and opens it |
| Opening something at the foot could go on following | Opening stops the following. Closing it at the foot starts it again |

## One place for each file

The rule of 114 stands: a file is told in one place at a time.

- While the reply is written, its files stand under the work, in the order they were first touched. A line never moves
  and a second change to the same file adds to its count.
- Once the reply lists its files, that list has them and the lines under the work go. A change that is open for reading
  stays until it is closed.
- A turn that broke off and lists nothing keeps the lines.

[story](../../src/Daoris.UI/src/conversation/core/story.ts) decides this for each stretch of work. A `custom` entry in the
turn, or a `turn` that names its changes, counts as the list. The act under way is not among the files yet, because
nobody knows whether it will succeed.

## A reply can stay unread

In the desktop a plain delivery of two files ended up as a large question with a second answer box. The list and the
inbox both said the person owed a decision. The runtime listens for more input after *every* free reply. Listening
alone only says that the person can write again.

The runtime already keeps the outcome of the last ordinary turn across parking and an intervening summary.
[SessionHeader](../../src/Daoris.Views/SessionHeader.cs) uses that outcome for the list, conversation and inbox together.
When a free conversation yields normally, the reply stays in the transcript and can be unread in recent conversations.
The person can answer it in the usual box, including when the agent wrote a question in prose. The view makes no guess
from the punctuation. A separate permission, a hold, a wait for another agent or an assignment still awaiting handback
keeps its own place. [StreamTests](../../tests/Daoris.Views.Tests/StreamTests.cs) covers the ordinary reply.

## Interfaces

- `ToolCallData.files`: how many files one act touched. `target` is the first.
- `ToolGroup`: `files` shows the changed files while the group is closed, `going` says that nothing follows the work yet,
  `onOpenChange(path, call)` reviews a file. The notice of folding is now `onFold`.
- `ToolCard`: `counted` shows the changed lines in its `brief` look as well.
- `ConversationFlow` works out `files` and `going` by itself. Its `onOpenChange` also gets the call when it comes from work.
- [madeAt](../../src/Daoris.Page/src/assistant/lines.ts) finds the act an output came from.

Pressing a file's name opens its changes in place. The button at the right opens them in the existing reader, through
the calls that were there. The reader and the column beside the page are untouched.

## Where to try it

- The component gallery, conversation, tools: "回复还没写完，文件已经改了" has a running command, a file changed once and
  one act that changed three files.
- The live conversation in the same gallery: ask anything and watch the files stand under the work until the turn ends.
- In the desktop: ask an agent to change a file and run a command. The host needs no change for it.

## Evidence

[reading.test](../../src/Daoris.Page/reading.test.ts), "files changed on the way", covers the files under the work, their
counts, their leaving when the reply lists them, a turn that broke off and the way back to the act. It was seen to fail
without the rule. The hold on the following, the 0.7 seconds, the terminal and the look at each width need the real
window and have not been checked there yet.

## Left open

- An act that changes several files names the first and counts the rest. The names come with its patch, when it is opened.
- The list under a finished reply still shows such an act as one file. That belongs to the outputs.
