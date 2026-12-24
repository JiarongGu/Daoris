# 159. Whom a new conversation is with

A new conversation starts with a person or with several, and only then with a model and a folder. The start ought to show who
there is to turn to, what each of them does, and who will answer. This serves goals 1, 2 and 6 in
[the purpose](../purpose.md) and goes on from [companions](151-companions.md),
[several in one chat](152-several-in-one-chat.md) and [usual companions](156-usual-companions.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| Who gets the words, in four small lists: the team or a role beside Send, a companion under the box, *Ask others too*, and one more list for each of them once there were several | Nobody could see at one place who would answer. Two of the lists looked alike and meant different things |
| Companions with the same heart beside each name | They could not be told apart before the names were read, and nothing said what one of them does until the list was open |
| A companion chosen while the team had the words | Their name stood under the box and the words went out as a task. A word to somebody became work |
| A conversation with one companion | Its lines carried the maker and the model. The companion was named in the heading alone |

## What it is

**The question names them.** The large line over the box has the face and the name of whoever was chosen, or the faces of
several. For the team it shows the mark and a short question.

**One directory beside Send has everyone.** [The opening](184-starting-a-conversation.md) now keeps the seats
inside this directory. Search by name, duty, maker or model. A companion can join others. A role may answer on
its own or be given to a companion. A role with no usable account says why. The check at the start can still
try an enabled account whose sign-in has yet to be checked.

**The role stands next to them.** It says what somebody comes as and on which model. With several chosen it first asks whose
role. A role nobody listed can be written there.

**A companion's work can be checked.** *Have it checked* makes a task of it: the companion does the work and another agent
reads it. Without it the words are a talk. A talk with several is never a task.

## In the conversation

- Every line, the activity over the box, a permission and a compaction are the companion's own, with the role and the model
  behind the name. A change of model does not make them somebody else.
- The heading has their face, or the faces of several. So has the entry in the list on the left while there is room for it.
- *Ask someone in* shows each with their face and what they do. Where the words can go to several, the list has those in the
  chat first, and then those who would join.

## How a face is drawn

A companion's settings may hold a picture. The components know nothing of companions. A participant that has a face of its own
carries a key, and [the window](../../src/Daoris.Page/src/assistant/speaking.tsx) says once how that key is drawn. A new
picture is seen everywhere at once, and no line of a conversation is made again for it. Without a picture it is the first
letter of the name in a circle. An agent that is no companion keeps its square.

## What was not chosen

- **A page to choose a person before the words.** It would stand between the person and the box each time.
- **Cards with everything known about somebody.** Who they are is written in Settings. Here it takes a line or two.
- **Ranking by what was asked.** Nothing guesses who suits the words.
- **A companion as the first choice on an empty start.** The team stays that until the person chooses somebody.

## What it does not do yet

- What was chosen goes with the draft. The next new conversation starts with the team again.
- A seat cannot be moved or pinned.

## Where it is held

[The start's own acts](../../src/Daoris.Page/src/core/opening.ts) decide what a choice means,
[the list of people](../../src/Daoris.Page/src/molecules/who.tsx) says who there is, and the
[components](../../src/Daoris.UI/src/prompt/pickers/RecipientPicker.tsx) draw the cards and the names beside Send.
[The page tests](../../src/Daoris.Page/parlour.test.ts) hold the choice, the check, the seats and whose a conversation is. The
gallery has `start`, `start-one`, `start-checked`, `start-several`, `start-list`, `start-roles` and `companion`, and presses
its way through the first and the roles.
