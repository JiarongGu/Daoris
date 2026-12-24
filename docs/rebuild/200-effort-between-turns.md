# 200. Another effort between two turns

A person sees that the next question is harder than the last and lets the agent think longer. Before this, the run was closed and another was opened.
The new one read the whole conversation again, which costs time and tokens for words the agent had in front of it a moment ago. This serves goals 1, 4, 5, 6
and 8 in [the purpose](../purpose.md).

A run may now be an [IEffortRun](../../src/Daoris.Runtime.Protocol/Driver.cs). It is asked between turns, and it answers in one of three ways.

| Answer | Means |
|---|---|
| true | The program says it is at that level. The next turn runs in the same process and session |
| false | This program cannot do it here. The run is as it was, and opening another is left to try |
| an exception | It was refused, or nobody answered. Where the run could still go on, it is at the level it had |

None in place of a level asks for the program's default.

## One rule for all drivers

[Effort.cs](../../src/Daoris.Driver/Effort.cs) in the driver kit has the rule. A driver only says how its program is asked and passes on what the program then says.

- **Accepting a request is no evidence.** All of these programs can accept a level and run at another, because of a limit, a variable or the model. Only the level the
  program names afterwards counts.
- **A third level is put back.** Asked for `max` at `low`, a program may go to `high`. Nobody chose that, so the run asks for `low` again and then refuses, with both names in the
  reason. If it cannot be put back, the run ends.
- **No answer ends the run.** After 15 seconds, or when the caller gives up, nobody knows the level. A turn there could run at a level no record has.
- **One thing at a time.** A turn cannot start during a change, and a change cannot start during a turn.
- **Nothing is sent for the level it is at already.**

So after false or an exception the run is at its old level, or it is over and says why.

## What each program can do

| | Asked with | The level is read from | Default |
|---|---|---|---|
| Claude | `apply_flag_settings` with `effortLevel` | `get_settings`, asked again: `applied.effort` is what the next message will use | `effortLevel: null`, see below |
| Codex | `thread/settings/update` with `effort` | The notice `thread/settings/updated` | Asked for by its name |
| Grok | `session/set_config_option` with `reasoning_effort` | The options in the reply | Asked for by its name |
| Any other ACP program | `session/set_config_option` with the option its session has for it | The options in the reply | Asked for by its name |

A program that does not know the request answers false. One that gives a reason is refused with that reason.

### Claude

Some versions run a model without the wanted level at the nearest one it has. `CLAUDE_CODE_EFFORT_LEVEL` goes before the setting, and an organisation can set a limit. That is why
the settings are read again. A Claude that does not tell its settings at the opening gets no request and answers false.

It is not certain what null brings back where the run was started with `--effort`. The result counts only if it is neither the level of the start nor the last one. Otherwise the
answer is false. A run started without a level said its default when it opened, and has to return to that.

The settings also name the effort of a turn now. No reply of Claude does, so `Ran` had none. It is told where the model that answered is the one the settings are for.

### Codex

The reply is empty and comes before or after the notice. Both are waited for. The notice comes only for a change.

A null effort in the request changes nothing. The default is the `model_reasoning_effort` of the home, or else the level the thread began at when no level was asked for. Where
neither is known, `model/list` has the one of the thread's model.

### Grok and other ACP programs

The default is the level the session showed before one was set. If the program has changed the model since, the one listed for the new model counts, and without that the answer is
false. A level the session does not offer is refused before anything is sent. A session with no levels has none to go back from, so its default is true at once.

The reply must still show the mode the run promised. If it does not, the run ends as it does [on any other change of mode](190-agent-models.md#from-the-choice-to-the-run).

## Opening a Codex thread again

A closed thread can also go on at another level. Its [mark](45-codex-driver.md#the-window-and-its-mark) used to include the effort, so every change led to a new thread and a second
reading. The effort is told to a thread at each opening and is no part of what it was offered. It is left out of the fingerprint now. No door may name it either, as
[one did](207-a-thread-found-again.md).

In its place the mark has the level Codex uses when none is asked for. Without a level a thread could stay at the last one it had. So the reply has to show the wanted level, or
the default when none is wanted. If it shows another, the mark is refused and the conversation is read into a new thread.

Claude's mark is the session alone and never included the effort. ACP runs have no mark, so there the change in the run is the only way that reads nothing twice.

## Not chosen

- **The effort of `turn/start` in Codex.** It needs no request of its own, but nothing would confirm the level before the turn is under way.
- **Trusting the reply.** Orca reports a level Claude accepts as set and leaves out `max`, for which it found no confirmation. Reading the settings answers it for every level.
- **A table of default levels.** It would be a guess that ages with each model.

## Evidence

The [shared rule](../../tests/Daoris.Driver.Tests/EffortTests.cs) runs over a small program. [Claude](../../tests/Daoris.Driver.Claude.Tests/EffortTests.cs),
[Codex](../../tests/Daoris.Driver.Codex.Tests/EffortTests.cs) and [ACP with Grok](../../tests/Daoris.Driver.Grok.Tests/EffortTests.cs) have their own requests and answers.
[One case](../../tests/Daoris.Driver.Grok.Tests/RunTests.cs) goes from turn to turn in one session and checks that the second prompt has only the new words. All of them use
stand-ins. The Codex requests are checked against the schema kept for 0.177.4.

What the requests mean comes from these places, read only:

- Claude Code 2.1.355: the messages and descriptions in the installed program.
- Codex 0.177.4: the kept schema, which says the request is for the turns that follow.
- Grok: its guide, which says the option applies to the current model and leaves the prompt as it is.
- Orca (`3e8ba6e3bf3`): the requests to Claude and Codex, that a null does not clear the effort in Codex, that its reply and its notice come in either order, and that older versions
  of Claude never answer.

The [desktop run](203-browser-sign-in.md) used Claude directly and through ACP, and Grok. Clearing an explicit xhigh in Claude yielded medium on that account.
An idle temporary Codex thread sent the settings notice. A [six-turn run](208-a-report-after-restart.md) then kept one Codex thread through two restarts and three changes of effort.
Confirmation of Claude's `max` remains untested.
