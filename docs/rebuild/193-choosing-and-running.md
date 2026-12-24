# 193. From choosing a model to handing it the conversation

A person can pick a role in a project and later ask a different agent to continue. They need to know which login can
run that model, how much of the conversation will fit, and what actually worked. This serves goals 1, 4, 6 and 8
of [the purpose](../purpose.md).

## One account reading

The same account check that reads the login supplies its models. A driver reads its own protocol once per listing,
including [native programs](189-native-models.md) and [ACP programs](190-agent-models.md). The list of model IDs used
by launch checks is a projection of that report. A card provides the facts an account did not supply. A name-only
listing still works. A driver that can start any named model need not make up a list.

In a project a role can supply another home for the same account name. Casting returns the models and readiness
of that login together. Search, account tags and effort choices use this reading without changing the machine's list.
An account that only offers another model cannot make a signed-out model ready.

## What the person sees

[The catalogue](191-model-choices.md) opens for a role, for a new direction or for [a conversation under way](195-live-choice.md). Any of them can be the first place
the person needs model details. It asks for the account check on entry if there are unread logins. The existing
account book shares checks in flight. Typing a search and moving between rows never start a program.
Effort names stay in the maker's words. Long names can wrap in the same control.

The model's **advertised ceiling** and the **usable context** answer different questions. A provider may reserve
room or allow a larger setting than the one in force. Model details show both where they differ. Only the usable
context feeds [the runtime](192-model-window.md). The conversation shows the source of that size, the tier announced
at startup and the tier reported after a turn. A missing effort in the last report stays missing.

The new conversation, task options and permissions share the searchable directory. Choosing a recipient and
returning to the draft work from the keyboard. The directory owns its styles wherever it appears.

## A handoff with a plain history

A live branch carried an old request, its answer and a new request in the right order. The old answer had a heading.
The next request immediately followed that answer without a heading. The new agent repeated the old answer.
Each plain driver had its own copy of the same concatenation. `Entry.AfterPlain` now [separates the history from the current message](208-a-report-after-restart.md). The stored words, native entries and messages inside an already open thread stay unchanged.

## Evidence

In a separate desktop profile Claude reported its active model's raw window before a turn. Codex and Grok both
reported higher ceilings than the windows their sessions used. Each driver returned the requested marker. Repeating
the Grok to Codex handoff with the boundary returned the new marker. That observation is one example. The wire tests
check the boundary itself, independent of how a model answers.

The page checks in `models.test.ts` cover account restrictions and project overrides, and `filling.test.ts` keeps
the preceding agent's reading out of the panel after a switch. The desktop smoke run opened all three makers,
changed effort, checked a narrow window, cancelled, then applied a selection to a draft and discarded the draft.
