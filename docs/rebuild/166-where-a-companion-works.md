# 166. Where a companion works

A person thinks of someone first and of a settings file never: "Wren could look after the garden notes as well." They ought to give her
that from where she is, see where she already works and what she is doing there, and take her out again. This serves goals 1, 2, 4, 5
and 6 in [the purpose](../purpose.md) and goes on from [companions](151-companions.md) and
[usual companions](156-usual-companions.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| A project could name its usual companions, under *Settings › Roles* with the right scope chosen | The person had to leave the companion, know the scope and come back for each project |
| Her card listed where she is usual, as names | It did not say what she is there for or doing, and nothing could be changed there |
| The settings editor saved only to the scope that was open | Nothing about a project could be said from the companions, which are the person's own |

## What it is

Her card in *Settings › Companions* has a part of its own, **Where they work**. Everything is done in it:

| To | Press |
|---|---|
| Give her a project | *Give them a project*, then a workspace, a repository or a room. Those she has worked in come first. She gets the role she last had there |
| Start a project with her | Type its name in that picker and choose *New project*. The assignment itself gives the workspace a place in the sidebar and opening before any work starts |
| Say what she is there | The role in the line, from those that project has, then *What they do here* for the purpose in words |
| Have one room or repository differ | *Different somewhere…* in the line of its workspace, then its own role, purpose or *Take out* |
| Have it follow again | *Same as* the workspace, or *Bring back* where she had been left out |
| Take her out of one place | *Take out* |
| Keep her in the assistant alone | *Back to the assistant*, once she is at several places. With one, *Take out* does it |
| See what she is doing | The conversation in the line. It opens there. With nothing going on it is the last one |
| Have her go on with what is unfinished there | The button in that line, under *Left unfinished here* ([226](226-taking-up-unfinished-work.md)) |
| Change more of that project | The arrow beside its name opens its settings |

A closed card says in one line where she works and how much is under way, or that she is only in the assistant. Closed cards keep one
size.

## What a press changes

- **It writes the project's own file**, the same entry in `regulars` that the project's settings show. There is no second list.
  Both ends draw one line with the same controls, and what is changed at one is seen at the other.
- **The workspace holds in its rooms and repositories.** They are named in its line and written nowhere. A place gets an entry
  only when it says something else, and loses it when it is made the same again. Leaving her out there writes `false`.
- **Taking her out changes what is usual from now on.** Conversations and deliveries under way go on, and so does every other post.
  What she is still doing where she is no longer usual stands under *Also at work*.
- **It permits nothing.** Roles decide that, as before.

## How a save reaches another scope

A setting being edited always carried its scope, and a save always read that file again before it wrote. So the page can now name a
scope other than the one that is open. It does not switch to it, and the last project looked at under Roles stays.

Every reading of the settings tells who is usual at every place. An edit of a post is held against that, whichever scope is open: when
another window changes the same post meanwhile, the editor says so and nothing is written over it. A project whose file is refused can
take no post until it is mended, and only that one.

## What was not chosen

- **Posts kept with the companion.** A project's list and hers could then disagree, and an agent reads the project's.
- **Permissions or a model for each post.** Both belong to the role.
- **Another project registry.** A new workspace starts with its first assignment. No conversation, folder or repository is created for it.
- **Stopping her work when she is taken out.** Whoever wants that stops the conversation.

## What it does not do yet

- *Back to the assistant* writes one file after another. Where one is refused she stays at that place, and the line still shows it.
- A repository or a room whose file repeats its workspace word for word, as after typing the same purpose, is told as following it.
  Taking her out of the workspace then leaves her there, and the place gets a line of its own. *Back to the assistant* finds it too.
- A folder that is no registered project has no settings, so she can be at work in it and not usual.

## Where it is held

[Her places](../../src/Daoris.Page/src/core/posts.ts) are put together from the settings and the record,
[what an entry has to say](../../src/Daoris.Page/src/core/regulars.ts) is decided against the workspace, and
[the settings editor](../../src/Daoris.Page/src/core/settings.ts) writes it.
[One line](../../src/Daoris.Page/src/organisms/setting/regulars.tsx) serves the card and the project.

[The page test](../../src/Daoris.Page/regulars.test.ts) gives her a project, has a room differ, leaves an edit and comes back to it,
meets another window's change and takes her out of one place and of all. The gallery's `settings-posts`
[check](../../src/Daoris.Page/src/gallery/interactions.ts) presses through the same in a browser. Both run against a sample host.
[The host test](../../tests/Daoris.Host.Tests/RegularsTests.cs) of usual companions follows the same entries into a conversation that goes on.
