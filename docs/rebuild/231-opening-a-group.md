# 231. Opening a group chat

The person should know who got the first message. If one guest cannot join, they should be able
to invite just that guest again in the same chat, even after reopening the window.

## One receipt for the opening

[Starting a conversation](41-runtime.md) checks the names and the place first. A refusal here leaves
the opening in Home. Previously, once those checks passed, the runtime answered as soon as it
recorded the first session and sent the invitations. A guest could then fail to open the folder
without the person ever hearing about it.

The first session and the calls to its guests now commit together. They use the same keyed
[round](152-several-in-one-chat.md) as a later message to several people. The runtime waits for the
guests' replies outside the queue that starts them. After interruption it rejoins the calls in
invitation order before consulting the folder again. The kernel already holds those replies for
the outstanding request. A second list of pending invitations would need its own recovery protocol.

There are two times to distinguish. Before the round commits, a request given back can still
expire. Afterwards, expiry could report failure for a chat that already exists or for words already
received. A [forward in a unit](43-once.md) retires the original take-by deadline at that same
commit. A later reader can recover the answers after a night away. Extending the window timeout
would also keep uncommitted requests alive and would still fail after a long enough absence.
A receipt check alone makes no such commitment. A failed unit leaves the deadline unchanged.

A guest opening a folder can delay the next line of the conversation. Stop and interrupt go to
an existing speaker immediately. The session itself decides what it can still do with waiting words.

A guest has joined when its session accepts the opening. Each model takes its turn independently.
A later failure to answer belongs to that session. Even if every guest declines, the first session
exists. Its `session.started` reply carries the chat id, the missed guests in `bring` and their reasons.
Starting a chat alone still records the session and answers in one commit.

## Continue where the others are

The host returns both the destination and the missed recipients. The page puts the words, quotes
and files in that chat for the missing companions, keeping their chosen roles. If someone has
already started typing there, the opening can be recovered beside the new draft. Home stays free
for the next conversation. Sending again uses the chat's ordinary invitation path. After the
retry the box returns to its previous audience. A choice the person made themselves still stands.

If a reply takes too long the page offers **Check if it arrived**. The host checks the original
operation key. A retryable failure to check still leaves that key in place, as it would after a
restart. A definite answer can restore the invitation without duplicating the opening.

[Runtime tests](../../tests/Daoris.Runtime.Tests/VerbTests.cs) interrupt a folder lookup and lose
power between a refusal and the reply. [Host tests](../../tests/Daoris.Host.Tests/TaskPressTests.cs)
check the destination and missed recipients together. [Page tests](../../src/Daoris.Page/circle.test.ts)
exercise addressing the retry. The gallery shows the invitation in the chat.
