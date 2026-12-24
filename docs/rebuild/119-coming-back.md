# 119. Coming back to answer

A team works while the person is elsewhere, and now and then it cannot go on without them. Until now nothing said so
outside the window. Whoever came back had to look for the question, and type an answer that the agent had already written out.

Now Windows reminds them once, a press leads to the very thing that waits, and a choice the agent offered is one press.
The list of [what waits](107-waiting.md), its cards and the way an answer travels are the ones that were there.

## The reminder

- **What calls.** The three things the list holds: a permission, a question, a decision on a task. A turn that ended or a
  message that came in does not.
- **When.** Only while the person is not in Daoris' window. It waits a second and a half, so what a standing answer settles
  at once calls nobody.
- **Once.** Each thing calls one time. A newer picture, a restart of the host or a permission over a question does not repeat
  it. The next question of the same agent does call. What waited before the window opened is on Home and calls nobody.
- **One at a time.** The latest replaces the one before it and says how many others wait. It goes when its thing is settled
  or the person comes back to the window.
- **Off.** The setting *Notifications* turns it off with the count in the title bar. A muted conversation or request stays
  quiet. Turning either on again brings up nothing old.

## The way back

A press brings the window forward as it was, closes a dialog or a search that stood over it, and opens the place. In a
conversation it goes to the line that asks and puts the keyboard on the first choice, or on the box for words. For a permission
the keyboard is on its card. A decision opens its task. The links in the list go the same way. The answer is an ordinary press,
so the agent goes on as it did before.

## Choices in a question

Agents write choices as a list, whichever program they run in, so the page reads them from the words. [asked](../../src/Daoris.Page/src/core/asked.ts)
takes a list for choices when it ends the message under words that ask, or when it is numbered or lettered and stands right above
a closing question such as *which do you prefer*. Two to nine short items count. Checklists, code and pictures do not. A list it is
unsure of stays in the text: a missed choice can still be typed, and one that was never offered would mislead.

The agent hears the choice in its own words, with whatever the person added in the conversation. In the list a choice goes at once.
In the conversation it is chosen and then sent, so words can go with it.

Claude Code also has a form of its own for questions, `AskUserQuestion`. Its answers belong in a form that Daoris does not have,
and it was allowed without them, so the agent went on as if the person had said nothing. The [driver](../../src/Daoris.Driver.Claude/Tools.cs)
now sends the form back and says to ask in the reply and end the turn. Codex has its form switched off already.

## The pieces

| Piece | What it decides |
|---|---|
| [calling](../../src/Daoris.Page/src/core/calling.ts) | What is new, whether it may call, and the words. It reads the list the page shows, so the two cannot disagree |
| [Store](../../src/Daoris.Page/src/core/store.ts) | `hear` runs on every picture at once. A minimised window draws no frames, so nothing here waits for one |
| [Reminder](../../src/Daoris.Desktop/Reminder.cs) | Whether the person needs telling, and where a press leads. `TrayDesk` is Windows' part of it |
| [ViewsModule](../../src/Daoris.Desktop/ViewsModule.cs) | `CALL` from the page with one thing or nothing, `VISIT` back with its place |

The host could have sent the reminder instead. It would have needed the page's language, its names for things and a second
opinion on what waits. The tray icon is there only while a reminder stands: taking it away also takes back its notification, so
an old one cannot be pressed.

## Evidence

[calling.test](../../src/Daoris.Page/calling.test.ts) covers the choices, the once-only rules and the way from the page to the desktop
and back. [attention.test](../../src/Daoris.Page/attention.test.ts) covers the choices in the list. [ReminderTests](../../tests/Daoris.Desktop.Tests/ReminderTests.cs)
covers the wait, the person being there, withdrawal and the press, with a stand-in for the desktop. [RunTests](../../tests/Daoris.Driver.Claude.Tests/RunTests.cs)
covers the form that is sent back, on a synthetic exchange.

## Not done

- The notification itself, the window coming forward and the focus after it have not been tried on a real desktop.
- A real Claude session has not been seen to ask again in words after its form was sent back.
- Nothing calls once the window is closed, because the host ends with it.
- One question with choices is read. Several in one message stay text.
