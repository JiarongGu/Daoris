# 107. What waits for the person

An agent stops for the person in three ways. It asks permission for an act, it asks a question, or a task cannot go on until
somebody decides. Each used to be a full panel under the last one, in the page's old controls. Five of them pushed the work
off Home, and a task's page asked the same question twice, in its box and in the column beside it.

Now everything that waits is one list. One thing is open and can be answered where it stands. The others take a line each
that says who waits, for which task, why and for how long.

## Where it shows

| Place | What is in it |
|---|---|
| Home and the inbox | Everything: live permissions first, because they run out, then what has waited longest |
| A task's column | What its parts wait for. Its own decision stands in its heading, and its own box goes through its permissions and its question |
| Settings, and a column that covers its conversation | The live permissions alone |

[Attention](../../src/Daoris.Page/src/organisms/attention.tsx) draws all three. `waiting` in [team](../../src/Daoris.Page/src/core/team.ts)
says what belongs in each. The host decides that something waits. The page only leaves out what the same page already asks.

## Answering

- **A permission** offers the host's own choices in the host's order. A reason goes with a refusal where the agent hears it.
  Where it does not, the words wait in the conversation's box.
- **A question** offers the choices the agent wrote under it, one press each ([119](119-coming-back.md) says how they are read).
  Below them is a box with the draft of its conversation, so an answer begun on Home goes on there. *You decide*
  sends the agent a plain sentence that says so. The hint shows the sentence first.
- **A decision** shows the reviewer's findings and the result. The next steps stand first. Stopping, pausing and giving up are
  in the menu. Each says what it does and whom it reaches before it is confirmed, and it is confirmed for the task as the person
  saw it. Words about what should change go from here too, and the task starts again with them. An act with a form of its own,
  such as a split, stays on the task's page.

The link on each card leads to the question in its conversation, or to the task it came from.

## Asked once

- An answer that the host has taken is not asked for again. The question says it has arrived until the row moves on.
- While an answer to a permission is on its way, or nobody knows whether it arrived, the other choices are locked. *Retry* sends
  the same press, which the host counts once. A refusal says why and leaves every choice open.
- Words that did not arrive stay in the box or can be taken back into it.
- What the person is answering stays open when something else arrives. Once it is settled the one after it opens, and the
  keyboard goes with it. Alt with an arrow moves between them.

All of this is read from the [Store](../../src/Daoris.Page/src/core/store.ts) and its `Actions`. The list keeps only which item is open.

## The pieces

- The library's [RequestList](../../src/Daoris.UI/src/prompt/request/RequestList.tsx) holds the lines, the open item and the
  keyboard. [RequestCard](../../src/Daoris.UI/src/prompt/request/RequestDock.tsx) is the frame that permissions and questions
  already had over the box, so a request looks the same in both places.
- The library's `Inbox` was the other candidate. It is a mailbox: read and unread, archive, later. The host keeps none of these
  for something that waits, and an archived permission would still hold up its agent.
- An organism cannot import `assistant/`. What both need moved below them: [answering](../../src/Daoris.Page/src/molecules/answering.tsx)
  (the draft of a box, what became of a press, the detail of a card), [card](../../src/Daoris.Page/src/molecules/card.ts),
  [people](../../src/Daoris.Page/src/molecules/people.ts), [draft](../../src/Daoris.Page/src/molecules/draft.ts),
  [pressing](../../src/Daoris.Page/src/core/pressing.ts) and [kept](../../src/Daoris.Page/src/core/kept.ts).

[Home](../../src/Daoris.Page/src/places/home.tsx) and the inbox show `Unconfirmed` even before the home row arrives.
A press whose conversation disappeared can still be retried after a change or a fresh opening. The two recovery cases
in [window.test](../../src/Daoris.Page/window.test.ts) cover this.

## Trying it

[attention.test](../../src/Daoris.Page/attention.test.ts) covers the behaviour above without a browser. In `/gallery.html` the
state `home` has a permission, a question and a decision together. Focus and spacing have to be tried there or in the window.
