# 230. When a session can finish

A correction about a meeting reached the guide through the task page. The same correction sent
straight to the guide's session waited unread while the task finished. Both requests had been
accepted. The missing decision belongs to [Runtime](41-runtime.md), where the session knows what
its agent has taken. The kernel has already committed the message. Delivery to a particular turn
depends on the driver, the turn and any intervening withdrawal.

## What a caller can rely on

The kernel admits a request, then records the answer to that request. The caller chooses what
to wait for. A send (`session.say@1`) gets `session.queued@1` with the original request sequence in
`Re` when the session records it. A turn can take it later or the person can still withdraw it.
Work retires that send, and still waits for the session result. Stop and Resume have different
completion conditions and keep their own success reply.

An agent asking a colleague or starting a helper needs the answer to go on. It gets an id and
instructions for waiting. It can finish independent work and yield its turn. The outstanding
question or child belongs to the session. A reply, including a failure, supplies an input and
wakes the session through the same mechanism as a message. A reply before yield waits its turn.
After restart Runtime joins the outstanding question or folds the child's close against the
original act. Holding a model call open would occupy a slot the helper itself can need.
An explicit final submission still ends outstanding children. The helper receipt says so.

## One decision at turn end

Use the same queue as [the direct conversation](229-the-next-message.md). A message, a question
waiting its turn or an answer already back keeps the session open. Two entries need to say more
than their kind alone. A progress notice is useful while work continues but does not hold up
submission. When another input keeps the session open the notice stays too.
A continuation carrying unconfirmed words after a task loses its run still needs a
turn even if the previous turn handed back. Both travel with the entry. An ordinary retry of the
old turn falls away with its result.

- A helper returns to its parent and a writer submits to Work once their accepted inputs have
  had their turns. An intermediate result stays in the session with its files. An outstanding
  child that has yet to answer is different from an answer already in the queue. The rules for
  ending children, explicit stop, failure and withdrawal still apply. A new turn after a submission
  tells the agent to return its current result. An explicit replacement supersedes the earlier
  submission. An implicit helper return retains that submission and its files with the follow-up.
- A reading signals its verdict in the act's commit. Give additions to that reading their own
  turn so the signal cannot race an unknown steering receipt. Only the final verdict counts. If the last correction is
  withdrawn before the reader yields, the verdict still applies. After a correction is read
  the reader must submit a fresh verdict. A previous pass cannot approve changed work.
- A turn that would start a later message waits for earlier offers to settle. A definite miss
  takes its place in order. Acceptance and expiry both release the wait without replaying the
  offer. A message arriving while the result's files are being copied can join the queue even
  after the turn yields.

For [several recipients](152-several-in-one-chat.md) the kernel can accept the sends together
but one recipient can stop before taking the words. Runtime keeps the sender's request open
while the existing kernel calls return, without blocking the loop that serves them. It names
the recipients that declined. Each send uses the original request sequence and recipient index
as its key. After a restart the service rejoins those requests and collects the outstanding
receipts. If some recipients declined, the editor keeps only those recipients for a retry.

The host test sends the same correction through both entrances. It checks the original guide
takes a second turn and the lead receives the revised place. The runtime tests race a group send
with Stop, cross receipt order with hand-back, and replay a lost writer with a result and files.
