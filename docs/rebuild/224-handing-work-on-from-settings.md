# 224. Who can give whom work, from Settings

A person who already talks with a role should see whom it can give work to, choose that and take it back, all on the page.
It has to work from an empty home and for a project that has no repository. This serves goals 1, 6 and 7 of
[the purpose](../purpose.md).

## What happened

In a run from an empty home a person made two roles and listed one as the other's colleague. The first could ask the
second for advice. It could not give it work until somebody had written the declaration of `split` into the machine file by
hand and then allowed it.

That declaration came into a home in one way only, with the starter roles, and those are copied only where no role exists.
A home where the person makes the first role never got it. The card said *Unavailable*, and a role drafted by an agent was
saved without the permission and nobody was told.

## What an action is stays with whoever serves it

The doors a starter holds are now in every role's profile with the declaration of the service behind them. They are `split`,
`wait`, `board`, `redirect`, `stop`, `learn`, `record` and `hand_over`. `redirect` and `stop` go
[as `split` does](#changing-and-stopping-what-was-given-out). The others are refused until a setting gives one to a role.
[`Starters.Doors`](../../src/Daoris.Configuration/Starters.cs) reads them from Work's, Records' and the starters' own files.
There is no second list of declarations and no copy.

- **A setting holds the choice alone.** `"doors": { "split": "allow" }` on a role is enough. The starters write only that too,
  and nothing of `redirect` and `stop`.
- **A declaration in the person's own settings still wins**, with its own kind and type, and is everybody's by default as before. A
  checkout's `daoris.json` and the files it names can add actions of their own, but not under these names, as it was with
  `hand_over`: entering a repository would otherwise give everybody what the settings gave nobody. Such a file is refused with the
  name, and a rule of its own can only narrow. Homes with the earlier copies go on as they are. Those copies also wrote a refusal
  under *Every role*, which reads as anybody's: a role made there is refused until a person allows it on its card.
- **Refused, not left out.** A program at work keeps the tools it started with, and a role with all tools may do whatever no
  rule refuses. So an action taken away has to be refused by a rule. The next attempt to give work away is stopped, also in a
  conversation that is under way.
- **What no starter holds is as it was**, except that [taking unfinished work on](226-taking-up-unfinished-work.md) asks the person each time. Landing and accepting stay the person's. An action such as opening or pausing a task is
  given to a role by a declaration in a file.
- The preview before a start lists the actions a role has. It used to list the refused ones too.

## Changing and stopping what was given out

In a run with no repository the person moved a date and asked the coordinator to tell whoever was at work. Its role could give work
out, since the card writes `split`, and had no `redirect`. It tried `reassign`, which asks the person each time, and
while that question stood the writer finished with the old date. Work had told the coordinator to call `redirect` all the same.

A role that can give work out can now change and stop what it gave out. Where no setting speaks of `redirect` or `stop`, each goes
as `split` does for that role at that place: allowed, asked first or refused.

- **It opens nothing else.** Work goes by where a piece of work was handed out, not by who did it. An agent can steer what was handed out from
  its own conversation or task, by itself or by the person, since the result comes back there either way, and what was handed on from that.
  Work of another conversation or task is refused.
- **What counts is the strictest rule on `split`**, as at the gate. Where a checkout's rule has `split` ask, these ask too.
- **A setting that speaks of one of them stands**: a choice on the role, under *Every role* or in a wider place, a standing approval, or a
  declaration of the person's own. Homes with the earlier copies refuse both under *Every role*, so there they are allowed by name.
  What the person's file says of either before the starters are copied stands as well. Starters copied by an earlier build have both
  written on them and keep them until those are reset.
- **The value names its source.** The origin is the setting that decided `split`, in explain, in the preview and in Settings, where the
  row says *Follows "Assign work"* and from where, also when that is a project's own file. Where nothing decided `split`, both are refused as
  built in. A press on the row sets it for itself.
- **Taking `split` back takes these too** wherever they follow it, also in a conversation under way. Work already given out goes on, and the person can still change
  or stop it.
- **The words fit a role without them.** The person can hand work out from a conversation whose role cannot. What Work and
  Runtime tell an agent to do with `redirect`, `stop` or `split` now says that it needs the tool. As a part comes back to a conversation, the
  agent is also told to turn to the person where it has none.

## On the page

*Who it works with* on a role's card has three rows:

| Row | What it says | What can be done |
|---|---|---|
| Collaborating roles | Each role and where it works | Edit both, and the permission, in one form with one Save |
| Assign work | What the role can do with them now, and from when a change counts | Allow, ask first or refuse, at one press |
| Who can give it work | Every role that can, where, and whether it asks first | Read |

A closed card says whom the role gives work to.

- **One save.** `kind: "handing"` has [SettingsEdit](../../src/Daoris.Views/SettingsEdit.cs) write `delegates` and `doors.split` of
  one role together and leave the rest of the role alone. A change of either elsewhere is a conflict the person sees first.
- **Allowing it is suggested with the first colleague only where nobody said anything of it.** The form shows that it is a suggestion.
  Moving, adding or removing one where there are colleagues already suggests nothing.
  A refusal or a question written anywhere above, under *Every role*, in the workspace or on the role itself, stands when somebody is
  chosen. The form names where it comes from, and only a press on the permission replaces it, for this role alone.
- **What was allowed goes with the last colleague.** Somebody added and taken out again leaves the draft as it was. Where the open
  file allows it and its last colleague is removed or the list is reset, the same save takes that out, and the form says so. What was
  said above holds again. A refusal or a question of the role's own stays.
- **A role an agent drafts goes by the same rule**, in [`splitWith`](../../src/Daoris.Page/src/core/delegating.ts), with what every role
  starts from as the place above. The agent has no say in it. A refusal or a question the person chose in the form is kept in the
  agent's next draft. A change under *Every role* while the form is open is a conflict like any other.
- **Any place there is something in.** The list has the workspaces, rooms and repositories the settings or the work know. A new
  name can be typed, and the project opens with the first work given there.
- **The roles are those of that place**, asked of the host as [Home does](186-roles-at-work.md). One it does not have is named
  as running on the defaults.
- **Where it is saved.** The form says whether it holds everywhere or for the one project chosen above.
- **When it counts.** A new conversation has it at once. One already begun keeps the tools and the instructions of its start, as
  [note 39](39-configuration.md) settles. Taking it back counts in both. Work already given out goes on.

The result comes back to the conversation it was given out from, by the way there was
([58](58-team.md), [135](135-rooms-and-replies.md)). The role that takes it needs nothing set for that.

## Not chosen

- **Write the declaration from the page.** Each home would hold a copy that no later build corrects.
- **Copy the starters although the person made roles.** Roles nobody asked for would appear beside theirs.
- **Allow it for everybody.** Whom a role can turn to for advice and whether it can give work away are two choices, and the second
  starts work somewhere else.
- **Declare it only where a setting names it.** Resetting the setting would then take the rule away together with the action, and a
  conversation under way could go on giving work out.
- **A page of its own for who gives whom work.** The card already is where a role is understood.
- **Have the card write `redirect` and `stop` beside `split`.** Homes already saved would stay as they are, a file edited by hand would miss them,
  and each later action of this kind would need the same. The starters did it, and kept both when `split` was taken back.
- **Allow the two for everybody**, as Work bounds them anyway. A role refused `split`, or asked for it, would then change work
  without the word the person set for giving it.
- **Let `reassign` go without asking.** It also reaches work the role never gave out, and passing work on is not changing it.
- **Have Work ask Configuration for the role's tools before it writes to a conversation.** The settings can change between the words and
  the call, so the sentence would still have to hold without the tool.

## Limits

- The list says a place and a role. Which companion takes the work is still chosen as it is given out.
- A colleague in a repository needs that repository registered, as before.
- Who can give this role work is told for the scope that is open.

## Evidence

Each new behaviour was seen to fail first.

- [SettingsTests](../../tests/Daoris.Configuration.Tests/SettingsTests.cs) and [StarterTests](../../tests/Daoris.Configuration.Tests/StarterTests.cs):
  an action given by its cell alone, a declaration of the person's own, starters without copies, what goes with `split` and what does not,
  and a starter whose `split` is taken back or set to ask while a conversation is under way.
- [WriteTests](../../tests/Daoris.Configuration.Tests/WriteTests.cs): explain gives both the cell and the origin of `split`.
- [OutsideTests](../../tests/Daoris.Configuration.Tests/OutsideTests.cs): what a checkout may not declare, that its rule loosens nothing, and that a rule on `split` counts for what goes with it.
- [DirectHandOutTests](../../tests/Daoris.Work.Tests/DirectHandOutTests.cs), [BoardTests](../../tests/Daoris.Work.Tests/BoardTests.cs),
  [ReassignTests](../../tests/Daoris.Work.Tests/ReassignTests.cs), [CorrectionTests](../../tests/Daoris.Work.Tests/CorrectionTests.cs) of Work and [ColleagueTests](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) of Runtime:
  the sentences that name a tool hold without it.
- [SettingsTests of the views](../../tests/Daoris.Views.Tests/SettingsTests.cs): the joint save.
- [DirectHandOutTests of the host](../../tests/Daoris.Host.Tests/DirectHandOutTests.cs): from an empty home, with the presses the page
  makes, one role gives another project work and passes a change on while it is under way, the result comes back, and the next attempt
  after the refusal starts nothing.
- [settings.test](../../src/Daoris.Page/settings.test.ts) and [role-assist.test](../../src/Daoris.Page/role-assist.test.ts): the card, the
  joint draft, a refusal and a question that stay from each place above, a colleague added and removed, the last one removed or reset, a
  conflict, the places offered, and the source a followed action names.
- `settings-handing` in the gallery: a real browser adds a colleague at a new project, saves, takes the permission back, and
  resets the colleagues after leaving that question once.

## In the Windows desktop

The native window ran on a separate desktop with an empty Daoris home. WebView2 ran the built page in development mode
for automation. In Accounts we chose an existing sign-in by its folder. In Roles we made an editor and a coordinator,
both running Claude Opus 5.6 at xhigh. No settings file was edited by hand. Neither workspace had a repository.

From a conversation with no project the coordinator gave work to the editor in each workspace. Both results came back
there. A change of plans sent just one part out again. After closing and starting the application, the same conversation
gave the amended answer without another assignment. We then set Assign work to Deny on the role card. In this same
conversation the kernel refused a further attempt. Across both starts the record had exactly three parts, each claimed,
returned, delivered and cleared once, all to one conversation. See [225](225-where-words-belong.md) for what each was told.
