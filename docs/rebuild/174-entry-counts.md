# 174. Whose count is beside a line

A person looking at the same conversation under two models can see different token counts. They need to be able
to tell which figures came from the service and which Daoris estimated. The parts of a service's report and
the contents of the conversation cover the same space.

[The context package](163-context-package.md) already makes that distinction for each entry. The window's reply
was dropping it. [ContextEntry](../../src/Daoris.Views/Context.cs) passes it through to the generated page types.
Both the panel beside the model and the longer account at the side use [one label](../../src/Daoris.Page/src/molecules/filling.ts).
A mixed entry is a tool result with a reported count and an estimated input. Plain text sent as a single block has
an estimate even when its previous agent knew the size of the original pieces.

Expanding a summary shows the entry numbers it covers, including disjoint ranges carried across a follow-up.
The page uses the context package's `StandsFor` list. The ranges add no new token counts. Ordinary entries
do not need to search the history of compactions.

The label belongs to the number. A tool result can have a maker's count even where the maker did not send a
breakdown of the entire window. A total and the proportions in the bar keep their existing sources. Nothing
counts a deferred tool or adds the entries to the provider's categories a second time.

Both ways of looking through long histories now group entries with a single pass over the list, appending each
one in place within its group. Previously every result copied the whole preceding group. The page still shows
the most numerous kinds of work first at the side, and the largest items first beside the model.

[StreamTests](../../tests/Daoris.Views.Tests/StreamTests.cs) takes all three sources through the window reply.
[The page example](../../src/Daoris.Page/filling.test.ts) shows them under a provider breakdown in both languages
and checks where percentages belong.
