# 190. What each model can do, as its own program says

Someone who gives work to an agent chooses a model and how hard it should think. Two models of one maker can differ in both, and a choice the program
then drops is worse than none, since the work goes on at another strength than was paid for. This serves goals 1, 4, 6 and 8 in
[the purpose](../purpose.md). It covers Grok and every program that speaks ACP.

## What is told of a model

[Model](../../src/Daoris.Runtime.Protocol/Driver.cs) has a name to call it by, a name to show, a description, its window, its efforts, the one it starts at, and what it takes.
Each part is what the program said of that very model, in the program's own words.

| Efforts | Means |
|---|---|
| none given | Nobody said. One can still be asked for, and the run finds out |
| an empty list | There is none to set. A run that asks for one does not start |
| a list | These, in the program's order, by the values it is set with |

Pictures are left open for both. ACP and Grok say whether the *program* takes a picture in a message, and that is no word about a model. OpenCode's own list of models has
some that take text only.

## Grok

- **The list is asked for after the sign-in.** Grok already names models when it is greeted, and they need not be the account's. A greeting recorded for this work had two models
  of 500k, while the list Grok 1.0.112 had stored for the login on this computer had four of 256k. `_x.ai/models/list` is asked once the sign-in is accepted. The greeting's
  list stands only where that has no answer. A check that is cut off keeps who is signed in.
- **Every row has its own efforts.** Grok 4.6 has `xhigh`, Grok 4.5 does not. An effort is known by the row's `id`, because Grok is set by it. The `value` is what Grok
  sends on, and the two can differ.
- **The default is the person's.** `reasoningEffort` is what a session of that model starts at with the person's own settings. Without it the row marked as default counts. One
  that is in no row is left open.
- **A model that does not say it takes an effort has none.** Grok's guide says that it drops an effort set there.
- **The budget uses the window a session opens with.** The largest listed size is shown separately. The ACP session does not select a size. While it works,
  [the reading of the session](130-model-window.md) goes before this number.

## Any other program that speaks ACP

A session lists one menu of efforts, and it belongs to the model the session is on. OpenCode 2.0.21 has seven for one model, four for another and none
for a third. So a check knows the efforts of the model a new session starts on, and leaves those of the others open.

A description can say more ([note 120](120-acp-programs.md)):

- `"eachModel": true` has the check put its own session on one model after the other and read each menu. Nothing is prompted. It stops after 20 seconds, and the rest stay open.
  A menu counts only if the reply shows that the session is on that model. What it is at then may come from the model before, so it is not told as the default.
  It has to be asked for, because a program might keep a model set this way as the person's own choice.
- An entry of `models` can be an object with `name`, `window`, `displayName`, `description`, `efforts`, `defaultEffort` and `inputs`. ACP has no window before a turn. What the program says goes first,
  and the description fills in the rest.

If a program has an on and off switch for thinking beside its levels, the longer menu is the effort. Two models of the same name in two groups show their group.

## From the choice to the run

A check and a run read a session through the same [AcpOptions](../../src/Daoris.Driver.Acp/AcpOptions.cs). A run sets the mode, then the model, then the effort, and
starts work only when the replies show all of them. Four ways to lose a choice are closed:

| How it was lost | Now |
|---|---|
| A new session named the model asked for, so nothing was set. Orca's notes say OpenCode 2 only suggests a model there until one is set | The model is set once in any case. Grok is exempt, since its session, reports and results name the model that runs |
| A program with the older list of models beside its options was refused | `session/set_model` sets it |
| After such a change the efforts of the former model were still at hand | They prove nothing. The effort is sent, and the reply decides |
| A turn was answered by another model than the session's and was recorded with the session's effort | The model is recorded, its effort is unknown. A choice such as `default` that is only [resolved to a model](196-acp-desktop.md) keeps its effort |

A program that keeps another model or effort ends the opening with both names in the reason, and the run is not tried again.

A check starts one program and a run starts one. `eachModel` goes through the check's own session. Grok is always started with `--no-leader`, so it joins no shared process. A Grok
sign-in is a program of its own that ends before the check starts.

## Evidence

[ModelTests](../../tests/Daoris.Driver.Grok.Tests/ModelTests.cs) has a Grok list recorded on this computer, Grok's other forms of a menu, the menus of a session, and the
first three losses. [AcpTests](../../tests/Daoris.Driver.Grok.Tests/AcpTests.cs) has the fourth. [RunTests](../../tests/Daoris.Driver.Grok.Tests/RunTests.cs) counts the starts and goes through six models in one check. [One case](../../tests/Daoris.Extension.Tests/DescribedTests.cs)
goes through the real console program with a stand-in whose two models have different efforts.

From Orca (`3e8ba6e3bf3`, read only) come the rule that a session's menu says nothing of another model, the longer menu, the id of a Grok row, and the recorded answers of OpenCode.
Not taken: its built-in list of efforts for a Grok model that has no menu, since that would be a guess.

Not run here: a signed-in Grok, and OpenCode. The answer of `_x.ai/models/list` has the shape Orca reads. The name is in the installed program, but no answer was recorded.
