# 130. The window of the model at work

A person following a conversation needs to know how much of the current agent's context is occupied.
An account can run several models. A turn can make several requests, each reading the conversation again.
Neither the account allowance nor the sum charged for those requests measures this window.

## From the program to the conversation

Use the existing `Report.Fill` and the session's [window readings](163-context-package.md). A driver can give the window size while
leaving the count absent. A measured zero still means zero. The runtime keeps capacity by provider, account and
model, prefers it to [what was listed for the account and to the card](192-model-window.md), and uses a count only for the run and model that produced it.
Compacting clears the count. An agent asked only to summarise cannot replace the working agent's reading.

- Claude names the models used in the result. Match the main reply's model and its canonical name, using
  the initial selection to disambiguate windows of the same model. A helper's larger window
  says nothing about the main conversation. Use the latest main request's input, cache reads, cache writes
  and output. On the first turn the window normally arrives with the result. Later requests in the same
  process can use that reading sooner. A [breakdown](131-context-details.md) can follow the answer
  without changing the window or the count.
- Codex supplies `modelContextWindow` beside the latest request. Its cumulative totals serve accounting.
- ACP supplies a session reading in `usage_update`. A model listing can fill in a missing capacity through
  the driver's dialect. Grok's `totalContextTokens` must never overwrite a more specific live reading.
  Its session report can also supply the [parts](131-context-details.md) of the current context.

## What the person sees

The denominator in [the panel](126-context-beside-the-model.md) is the whole window. The runtime subtracts
the answer reserve once for the input limit and applies the configured threshold to that limit. A panel
refreshing after a change of size drops the previous reserve and threshold until it has the matching reply.
With only a size, Daoris can show its estimate of the contents. With no size, a count stands alone and
[manual compaction](127-compacting-by-hand.md) is still available.

The preview offers two agents with the same model label and different capacities. Have the conversation go on with
another model to see the reading change. The driver's tests also exercise a helper model, a changed session window, and
capacity without a count.
