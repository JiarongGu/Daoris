# 229. The next message after a result

A person can add something while a colleague is busy. In a direct conversation the agent
could finish its first answer with `hand_back` and close the session over the unread message.
The window then offered to start another conversation. The person had already sent the words.

[Runtime](41-runtime.md) decides at the point it would accept a successful close, including a
late door reply or settlement after a lost run. If the conversation belongs to the agent itself
and a message still waits, record the result and kept files as an agent reply between turns.
Folding that reply consumes the pending result and clears the debt for a cut turn. The ordinary
between-turn decision takes over in the same commit. It can make room, keep the current run
or ask for a fresh one. The reply also retires a pending continuation if the door answered after recovery.
A restart sees what was committed. There is no second queue or resend.

While the turn is returning its result, new messages wait for the next turn even on a driver
that takes steering. An edit, withdrawal or change of order still applies until a turn takes
the message. When a steer is still in flight, wait for the receipt before closing. Only a definite miss
returns to the queue. Words already taken by the driver do not come back. If the queue is empty,
the normal final result closes the session. A helper, leased writer or proof reader still
returns to whoever asked. Answering another session's question follows its existing path.

Stopping after a result with more messages waiting saves that reply and leaves those messages
for resume. The transcript shows the answer above the turn footer. The output index includes
the intermediate answers alongside the final one, with their own turn numbers. A withdrawn
message cannot become the question that an output links back to. Whether the door or the
turn ends first, the next message uses the same context budget. When even compaction cannot
make it fit, the limit is reported and the previous result is still available.

The runtime tests exercise the turn and door finishing in either order, a withdrawn message,
two successive additions on one run, a helper and recovery across the return boundary.
