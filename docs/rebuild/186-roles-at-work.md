# 186. The roles there are where work starts

Whoever starts something in a project should be offered the roles that project has, each with what it is for and the models it runs on there. This serves goals 1, 2, 4
and 6 in [the purpose](../purpose.md): several projects, each with its own roles, that can be relied on to do what the page said they would.

## What was wrong

The host was right all along. A role is resolved from the person's own settings, then the workspace's, then the project's or the room's, and a press goes by the result.

The page showed something else. It holds one reading of the settings, that of whatever Settings was last left at, and Home took its roles from there:

- **After opening the window** these were the person's own. A role that only a project or a workspace has was missing, and one it sets up differently stood there with
  the wrong words and the wrong model.
- **After a look at another project's settings** they were that project's, wherever the work was going.
- **A companion got the first role of that list** where nothing was known of them. It could be one the chosen project does not have.

The host accepts the press for such a role. It then runs on what every role starts from, so the wrong name went unnoticed. Where that names no model it fails once the work
has begun.

A conversation already asked for the settings of its own place, in [the window about its model](173-another-model.md). Home now asks in the same way. The host and the
contract did not change.

## Which place counts

It is the one the press names, worked out in [`startsAt`](../../src/Daoris.Page/src/core/opening.ts):

| What is chosen | Whose roles |
| --- | --- |
| Nothing, or a folder | The person's own |
| A workspace, or a folder with a workspace written beside it | The workspace's too |
| A room | The room's and its workspace's too |
| A project | The project's too, and those of its workspace. One written beside it replaces the one it is registered in |
| A project whose workspace was emptied | For a task still its registered one, because Work fills that in. For a conversation none |
| A project that is registered no more | None. Nothing can go out there |

A read of a project without a workspace gets the registered one. So where none is to count, the page names an empty one.

## While the answer is on its way

[`core/roles.ts`](../../src/Daoris.Page/src/core/roles.ts) keeps one answer for each place, shared by every part of the page:

- An answer belongs to the place it was asked for. After any number of changes of mind a late one cannot show up at another.
- Until the first answer nothing is said of the roles there. `reading` says that they are on their way, and those of the last place are never put in their stead.
- A place that was looked at before has its roles at once. They are asked for again when the settings change or the host starts anew, and the last answer stands until then.
- A refusal comes with its reason, beside whatever was known, and can be tried again.

Once the answer is there, a companion who has no role yet, or has one that came along from elsewhere and is not had here, gets theirs: what they usually do in this
place, else what they did last if the place has it, else its first role. A role the person picked is never changed, nor that of somebody
[taken along](167-taking-somebody-along.md). If the place lacks it, `lacking` names it and the page can say so before anything is sent.

No role is made up. Where none was ever set up the list is empty and nothing is said to be missing, for the first start brings the starters.

## Use it in a part of the page

```tsx
const at = startsAt(store);
const { roles, reading, refusal, again } = useRolesAt(store, at);
const missing = lacking(store);
```

| | |
| --- | --- |
| `roles` | Each with its `name`, `duty`, `cast`, the models to go on with in `next`, and `from`. Undefined until the first answer |
| `from` | The widest place that says something of the role: `person`, `workspace`, `repository` or `room`. One that only the project has can be shown as the project's |
| `reading` | It is being asked for, the first time or again |
| `refusal`, `again` | Why it could not be read, and another try |
| `missing` | The chosen roles this place does not have |
| `at` | The place itself. Undefined where nothing can go out |

The hook asks by itself when the place or the settings change. `rolesHere(store)` and `lacking(store)` say the same outside a component, and ask nothing.

## Tests

| Suite | Covers |
| --- | --- |
| [The host](../../tests/Daoris.Host.Tests/SettingsPressTests.cs) | What is read at each kind of place has the roles and models a start there goes by. A role nobody set up runs on the defaults, or fails after the press |
| [The page](../../src/Daoris.Page/src/core/roles.test.ts) | Which place is asked for. Changes of mind and late answers. Refusals. Who gets which role. Duties, models and `from` |

The gallery's host now sends the `settings` row on every page, as the real one does. Without it nothing can be asked on Home.

## What was not chosen

- **Moving the reading Settings holds to the place chosen on Home.** Settings would then open somewhere else than it was left, and two parts of the page would pull at one reading.
- **Roles sent with every page.** The host would resolve every project for a list that is seldom open.
- **A refusal from the host for a role it does not know.** Every other way to start would change with it. That is a decision of its own.

## Handing work on

The same role field reads the destination of each part. A registered project inherits its workspace when the part
names none. A role the person chose goes along. For a new suggestion the last role at the destination comes first,
then the default Work uses there. Reading another project's settings can no longer change that suggestion.

## Limits

- The whole-team overview still takes its configured roles from the scope open in Settings.
- `from` says who sets the role up first. Where each single value comes from stays in Settings.
- Files changed outside the window show up once the host has loaded them.
