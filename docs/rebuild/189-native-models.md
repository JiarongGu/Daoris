# 189. What a Claude or Codex sign-in can run

Which models an account has, how large their windows are and how hard they can think differs from one sign-in to the next and from week to week. The person
chooses among them in [the catalogue](188-model-catalogue.md), and a role is held to them. So the facts have to come from the program that will run the model.
This serves goals 1, 4, 6 and 8 in [the purpose](../purpose.md).

Before this, a check of an account kept a list of names. Everything else the programs said in the same reply was dropped.

## Where each fact comes from

Both drivers answer an account check with `AccountReport.Catalog`. Nothing here asks once per model, and nothing calls a model.

| | Claude | Codex |
| --- | --- | --- |
| Asked | `initialize`, `get_settings` and a context summary in the same process | `model/list`, then `config/read` and `fs/readFile` on the same server |
| Name | `value`, and `resolvedModel` as a name of its own | `model`, or `id` from a server without it |
| Name for people, description | As listed | As listed |
| Efforts | `supportedEffortLevels` | `supportedReasoningEfforts`, in their order |
| Default effort | `applied.effort`, for the model it was read with | `model_reasoning_effort` of the home, or else the model's own |
| Window | The active model’s summary or an explicit `[1m]` | The file Codex keeps its list in, see [below](#the-window-of-a-codex-model) |
| Inputs | Not said | `inputModalities` |
| Features | `fast`, `adaptiveThinking`, `thinkingOff` | `fast`, `ultrafast` |

Words are the protocol's own. An effort is never translated or put in another order, because it goes back to the program as it came.

A feature is something the model can do. It does not say that Daoris turns it on. What every launch rules out is left out: Claude's automatic permission mode
and Codex's own team of agents.

## Unknown, none and no

`null` is unknown and an empty list is none. The two programs say no in different ways.

- **Codex sends the list of levels for every model.** An empty one means there are none. Codex then writes `none` as the default, which is no level and is dropped.
- **Claude leaves a field out.** In the listing of 24 December 2026 `supportsEffort` is never false. It is missing for Haiku 4.5 and true for all others. An older
  program does not know the field and leaves it out everywhere. So a missing field means no only where another row of the same listing has it.

A list with one entry nobody can read is unknown as a whole. Half a list would pass for all of it. A row without a name and a row marked `disabled` are left
out, and the rest of the account stays usable. Where no row has a name, the check fails as before.

## Alias and model

Claude lists `opus` and says that it runs `claude-opus-5-6`. The run reports the second name. Before, a role that named it was told that the account
does not offer it, and nothing could be looked up for the model at work.

Now both are in the catalogue. The alias follows the maker's newest model and the full name stays with one. They share efforts, features and default. They
share the words too, except where these describe something else: `default` is a choice and not a model, and *Opus 4.6 (1M context)* is not the name of the model
with the smaller window. Such a model stands under its full name alone.

The full names come after the listing, so the maker's order stays and the aliases come first.

## The window of a Codex model

`model/list` has no window. Codex works it out for each run from the maker's list, which it has just stored as `models_cache.json` in the account's home. The
driver has the same server read that file, so it also works for an account in WSL. It then reckons as Codex does (`with_config_overrides` and
`usable_context_window` in its source):

1. `model_context_window` of the home, at most `max_context_window`. Without it `context_window`, or else the largest.
2. Of that, `effective_context_window_percent`.

For GPT-6.3-Astra this gives 258,400 of 272,000. [The recorded run](../../tests/Daoris.Driver.Codex.Tests/Captures/674fcfff-3667-464c-b591-31f468d174a5.json)
of that model was told the same number. So the catalogue and [the panel beside the model](126-context-beside-the-model.md) have one denominator.

The file can be left over from another sign-in or another day. A row counts only where its efforts and default are those the server has just listed for the
model. With a `model_catalog_json` of the person's own the file is not read as evidence at all. Whatever fails leaves the window unknown and the model in the list.

## The window of a Claude model

Claude's list gives no sizes. In the same process, before the first turn, `get_context_usage` with `detail: summary` reports
`rawMaxTokens` for a named model. That reading belongs to the model and the aliases that resolve to it with the same window.
The compaction setting can reduce `maxTokens`, so only the raw size counts. An explicit `[1m]` asks for a million.
Other models can tell their size in a reply. [The runtime keeps the measurement](192-model-window.md) with the account and model.

## From the choice to the run

- **The name goes to the program as chosen.** `opus` stays `opus`, so the account's own meaning of it holds.
- **What will run is read before the first turn**, from `get_settings` and from the reply to `thread/start`. It is `Ready.Expects`.
- **Another effort than the one asked is refused**, with both named. It was so before. With the levels known, fewer launches get that far.
- **What ran is what the answers say.** `Ran` takes the model of the reply, and Codex's change to another model during a turn counts.

### Codex's `ultra` is less than it says

`ultra` is Codex's level for thinking hard while handing parts to its own agents. In the request Codex replaces it with the model's
`multi_agent_reasoning_effort` (`resolve_reasoning_effort` in its source, read on 24 December 2026). Today that is `xhigh` for six of the seven models that list
`ultra`. Daoris turns Codex's own agents off, because its team does that work. What is left of `ultra` is then `xhigh`, below `max`. The reply to `thread/start`
repeats the level that was asked for, so the check at the launch cannot see it. This was read and not run.

The level stays in the catalogue under its name, as the account does offer it. Whoever wants the most thinking in Daoris should take `max`.

## What was not chosen

- **A table of known models.** It is wrong on the day a maker changes one, and it cannot know what an account may use.
- **Starting each Claude model once to read its window and default.** It costs a start for each of nineteen names at every check.
- **Hiding an alias or its full name.** Existing roles use the first. The record of every run uses the second.
- **Reading the file of Codex without asking the server.** It has hidden models too, and it may be of another sign-in.

[Orca](../entries/orca-index.md) was read for the shape of both listings (`claude-model-list-probe.ts`, `codex-structured-model-catalog.ts`,
`codex-configured-launch-defaults.ts`). Taken from there: the full name beside the alias, leaving out disabled rows, and the home's effort before the model's.
Different here: Orca keys a row by the full name and drops the alias where it can, it has no windows, and it treats every missing effort as unknown. No code was taken.

## What it does not do yet

- Most Claude windows are unknown until the model has answered once.
- Claude tells the default effort of one model, the one it would run by itself.
- That a missing `supportsEffort` means no rests on one listing. Starting Haiku 4.5 with an effort would settle it: the program should say that none is in force.
- Fast mode is shown and cannot be chosen.
- `retirementAt`, by which Codex says that a model is about to go, has no place in the contract.

## Tests

[Claude](../../tests/Daoris.Driver.Claude.Tests/CatalogueTests.cs) and [Codex](../../tests/Daoris.Driver.Codex.Tests/CatalogueTests.cs) each have a
`CatalogueTests`. They play the program through [one stand-in](../../tests/Daoris.Runtime.Tests/AccountStage.cs) with rows as the programs sent them. They
hold aliases, the four ways of saying nothing, defaults, windows with and without proof, and that more models need no more questions.
[The desktop's account tests](../../tests/Daoris.Desktop.Tests/AccountTests.cs) go through the sign-in with programs that know none of the new questions.
