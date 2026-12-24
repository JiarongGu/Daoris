# 111. Drafting a role with an agent

A new role used to begin with a name and an empty box for its instructions. The person said that making one should have an
agent's help. Now a sentence is enough: an agent the person already has writes the role, and the person reads it, changes it
and adopts it. Making one by hand stays beside it, as it was.

## From a wish to a role

| Stage | What the person sees | What they can do |
|---|---|---|
| Wish | One box, and who will draft | Pick another role to draft |
| Drafting | The wish, the agent it was asked of, and what it is doing | Open the conversation, or drop the draft |
| Draft | The role as it would be saved, why it is so, and the model that ran | Adopt it, edit it first, or say what should change |
| Words | What the agent said, where that is not a role | Answer it |
| Waits, ended | What it needs, or why it stopped | Open the conversation, draft again, or drop it |

[role-assist](../../src/Daoris.Page/src/core/role-assist.ts) works out the stage from the conversation's own row. Nothing else
keeps it. [The page](../../src/Daoris.Page/src/organisms/role-assist.tsx) stands above the role cards in Settings.

## An ordinary conversation

- **Whoever is on the team.** The draft is asked of a role, *writer* unless the person picks another, on whichever maker its
  account can run. Limits, takeovers and permissions are those of any conversation.
- **No folder of the person's.** It starts from Settings (`settings`, `start`) and works in an empty folder of its own
  ([110](110-where-work-starts.md)). For one project it goes by that project's settings and is told where the project is,
  without holding its folder. This is the one start that may name a project and no folder.
- **The model that ran.** The page names what the last turn reported. Until something is reported it says only whom it asked.
- **An ordinary reply is enough.** The window reads the latest answer of a conversation marked Replied, even when it has
  moved out of the list that needs the person. Drafting a companion's habits uses the same reader.
- **No answer is made up.** What does not read as a role is shown as the agent's words. A colleague or an agent it
  named that is not here is left out, and the page says which.

## Saved like any other setting

Adopting puts the whole role in the one draft Settings has and saves it in one write to `roles.<name>`. The conflict, the refusal
and leaving it unfinished are the ones of every setting. `kind: "role"` has
[SettingsEdit](../../src/Daoris.Views/SettingsEdit.cs) write who plays it as the editor of a cast does. A name that is
taken cannot be adopted.

A role that hands work on needs the `split` action. Where nobody has set that, the draft suggests allowing it for this role alone. A
refusal or a question set for every role stands until the person changes it in the form. The colleagues, the permission and where it
comes from are there to read before anything is saved ([224](224-handing-work-on-from-settings.md)).

After the save the new card opens and the conversation goes to the archive. A refused save leaves both as they were.

## What is not lost

- The wish stays in the box until the start is on record. Dropping a draft puts it back.
- The wish and its conversation outlive the window, so a draft finished meanwhile is there when it opens again. A role being
  edited ends with the window, as every open setting does. The agent's own draft is still in the conversation.
- What the person rewrote goes along when they ask for a change. The next answer waits beside the editor and replaces nothing
  until they say so.

## Not done

- Only one role is drafted at a time.
- An existing role cannot be handed to an agent for rework from its card.
- The draft sets no effort, account or takeover of its own. They are in the editor and on the card.
