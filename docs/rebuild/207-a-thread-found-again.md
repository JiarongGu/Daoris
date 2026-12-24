# 207. A thread found again after its effort changed

A person changes how hard the agent thinks in the middle of a conversation, closes the desktop and comes back later. The conversation should go on in the thread
it had. In one run on a real account it did not. The next process opened a new thread and sent it the whole conversation again. This serves goals 1, 4, 5, 6 and 8 in
[the purpose](../purpose.md).

## What happened

The [mark](45-codex-driver.md#the-window-and-its-mark) of a Codex thread has a fingerprint of what the thread was offered. The effort of the cast was
[already left out](200-effort-between-turns.md#opening-a-codex-thread-again). It came back in through the words of a door: `helper.start` tells the agent what it is, and
said `You are codex <model> medium.`

| Process | Effort when it opened | Effort when it closed | Fingerprint it computed | Outcome |
|---|---|---|---|---|
| 1 | medium | medium, after high | `2ee65a0a…` | new thread |
| 2 | medium | high | `2ee65a0a…` | the same thread |
| 3 | high | high | `b1c29534…` | refused before any `thread/resume` |

The second process hid the fault, because the effort was back at the level the thread began with.

The record has everything that goes into the fingerprint. Arguments, variables, folder, doors and setup were the same at all three starts. `Launch.For` with these inputs gives
the first fingerprint with *medium* in that sentence and the second with *high*, both to the last digit. No order that differs between processes had a part in it.

The sentence was also wrong. A thread keeps its tools' words, so after the change inside process 1 the agent was at high and still read *medium*.

## What a thread is told stays true while it lasts

[Helper.Casts](../../src/Daoris.Runtime/Helper.cs) now names the provider and the model of the agent at work. Both stay for as long as the thread does. The role's other
choices are listed with their efforts as the settings have them. A choice of the same model at another level is always listed. It used to disappear while the agent was at that
level, which changed the words as well.

A sentence added to a door later has to follow the same rule: what can change inside a thread does not belong in its description.

## The same offer in another order

Looking through every value in the fingerprint turned up two that could differ for the same offer. Neither played a part in the run above.

| Value | Before | Now |
|---|---|---|
| the parts of the setup that the role brings | as listed in the settings file | in one order |
| the keys of an object in a door's schema | as written | in one order, by the rule the hash of an attempt's givens already had |
| the doors | in the order of the dictionary they came in | by their names on the wire |
| the variables | by name | by name |

`DoorSchema.Ordered` has the rule for schemas, for both hashes. The order of an array still counts.

Everything that was compared still is: program, arguments, variables, sandbox, folder, model, policies, the choice of setup, and each door with its name on the wire, kind,
description and schema. A difference in any of them opens a new thread, because `thread/resume` cannot change the tools of a thread.

Marks from earlier builds do not match. A Codex conversation from before reads itself into a new thread once.

## Not chosen

- **Leaving door descriptions out of the fingerprint.** A thread would go on with words that no longer hold, and nothing would show it.
- **Taking the effort out of the text in the Codex driver.** The driver would have to know the sentence of one door. The words would also stay wrong for every other maker.
- **Comparing with the effort the thread began at.** The mark would match, and the agent would go on reading a level it is not at.

## Guarded by

`A_level_changed_in_the_thread_keeps_the_thread_through_each_restart` changes the effort in the thread in both directions, with a restart after each. The role offers the helper
and names the same model at another level. `A_thread_goes_on_with_the_same_offer_in_any_order_and_with_no_other` has the reordered offers beside ten that differ.
`What_the_helper_door_tells_of_the_agents_does_not_follow_the_effort_at_work` holds the words themselves. All three failed before the change.
