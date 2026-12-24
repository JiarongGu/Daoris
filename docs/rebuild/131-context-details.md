# 131. What occupies a conversation's window

A short exchange can use a large part of a model's window. The program may have sent tool definitions,
instructions and skills before the first message. The person needs to see which figures came from that
program and which Daoris could work out from the conversation.

## One reading

The [model window](130-model-window.md) already travels from the driver to the conversation as
`Report.Fill`. Optional categories travel with it. A category has a name and size, an identifier when
known, and a flag for material kept available until needed. The same fact supplies the conversation
rows and the reply when someone opens the context panel. No second request goes to the agent on open.

The Claude driver follows [Orca's example](../entries/orca-index.md) and asks the running program for
`get_context_usage` with `detail: "summary"` after the answer. The program can prepare that report
alongside the next input starting with version 2.1.304. The answer ends immediately. A missing report
leaves the previous count intact. The driver keeps the main reply's count and window, since the summary
can estimate the parts and show a smaller capacity for automatic compaction.

The Grok driver recognises its program's `response_completed` notification and requests
`_x.ai/session/info` on the same ACP connection. The session's system prompt, tool definitions and
messages are distinct estimates. Skills and servers named inside messages would count twice if
added again. The shared ACP session matches the request and reply by id. A program with just the
standard `usage_update` needs no extra request.

A late breakdown can refine the last answer only while its run, turn, model and measurement still match.
Compaction clears that measurement. A new turn takes a fresh reading. A report never restarts a turn,
records another charge or changes the speaker.

## One display

The [panel beside the model](126-context-beside-the-model.md) and the side pane use the same breakdown.
Only occupied categories divide the bar. A remainder keeps its own line. The program's deferred tools,
the reserve for an answer and the room left over are all separate. A person can expand Daoris's estimates
of the conversation entries even with a provider breakdown. The two sets of figures overlap.
For common categories the label follows the language of the window. Point at it to see the original.
Unrecognised names appear in full as supplied by the driver.

The Codex sessions we ran gave the used count and capacity alone. In that case the panel
uses Daoris's estimates for the visible contents and labels them accordingly. An input charge,
a cache hit or an output count cannot tell which part of a conversation took that space.
