# 105. The desktop on the independent components

The [component library](99-independent-ui.md) and the assistant built on it were only reachable from a preview page. The
window a person works in still had its own list, transcript and message box. Now that window uses the components for the
list, the conversations, the tasks, the start of new work and what came out of it. [Settings](108-settings-at-work.md) brings accounts, roles,
permissions and [extensions](109-extensions-at-work.md) into the same window.

The aim is real work in the new design. So nothing was given a second store, a second stream of events or a pretend host.
The components draw what [the Store](../../src/Daoris.Page/src/core/store.ts) holds, and every press goes through its `Actions`.

## The window

| Part | Drawn by | Keeps |
|---|---|---|
| Title strip, columns, notices, keys | [the shell](../../src/Daoris.Page/src/templates/shell.tsx), as in [93](93-desktop.md) | Back and Forward, the last places, restarts, refused edits |
| The list | [sessions](../../src/Daoris.Page/src/assistant/sessions.tsx) | Pinning, sections, projects, unread marks, the archive, mute, drag, search through the record |
| New work | [opening](../../src/Daoris.Page/src/assistant/opening.tsx), on [Home](../../src/Daoris.Page/src/places/home.tsx) | The team or one agent, [where they work](110-where-work-starts.md), files, a task recorded for later |
| A conversation or a task | [room](../../src/Daoris.Page/src/assistant/room.tsx) | Everything below |
| Extensions and their panels | [extensions](../../src/Daoris.Page/src/organisms/extensions.tsx), as in [109](109-extensions-at-work.md) | Adding, scopes, permissions, readings of each service, the plugins' own blocks |
| Settings, roles, permissions, accounts | [settings](../../src/Daoris.Page/src/places/settings.tsx), as in [108](108-settings-at-work.md) | Scopes, one draft, conflicts, the exact file, sign-in, other systems |
| Search, what stands beside a page | the page's own organisms | All of it |

[The window](../../src/Daoris.Page/src/places/window.tsx) picks the page by the row at its place. A conversation and a task
are the same `Place`: a flow, a box under it, and what was made beside it. A task differs in where its lines come from
([story](../../src/Daoris.Page/src/assistant/story.ts)) and in its column.

## Following one piece of work

1. **Begin.** The words come first. The team needs nothing more. One agent also needs a role, and the picker shows the
   maker and model each role runs on. Either can be given [a project or a folder](110-where-work-starts.md).
2. **Talk.** Each line of the record becomes one entry. A run of acts folds into one stretch of work, and an act reads its
   whole input and output when it is opened. A question from an agent is answered where it stands. A message under way
   can be changed, moved forward or taken back over the box.
3. **Decide.** A permission takes the place of the box. While someone is typing it waits over the box instead and names
   itself, until they go on to it. The other places that show it are the strip, the list and Home.
4. **Read what came of it.** Files, changes, results and hand-backs stand beside the conversation. Each leads back to the
   line that made it, can be saved, and can join the next message. The [readers](90-results-desk.md) for documents are the
   page's own, inside the component's frame.
5. **Hand over.** A move, a helper and a task given to a colleague are one kind of line that says who gave what to whom and
   what came back. It opens the conversation the work went to. *Go on with another model* is in the menu of the page's head
   and under the box, and [says first](173-another-model.md) who may take over and what goes along.
6. **Steer.** A task's column has everything that can be done with it: every act with its form, who is on it, what holds it
   up, its parts, the result, the checks, the dependencies and the lessons. Starting an agent is one press. Any other act
   says what it does, and asks for what it needs, in its form there before anything happens.

The head has one control for the column beside the page. Opening a result puts that column away, and the other way round,
because they share the room.

## Finding a line

- The list looks in titles at once and in the whole record through the host. Ctrl+K does so from anywhere.
- Ctrl+F looks in the open conversation. What the page has not read back to is asked of the host and stands above the
  rest, and going there loads it. Where nothing is found, the same words can be looked for everywhere, which also reads
  what an act was given and returned.
- A visit to a line takes the focus and marks it. The person's own questions stand along the right edge of a wide page.

## One box, reached from the whole page

[page-box](../../src/Daoris.Page/src/core/page-box.ts) takes a file dropped anywhere on the page, Shift+Esc to go to the
words, and Ctrl+Shift+Q to answer what is selected, in the flow or in the column beside it. The window keeps a file that
nothing takes from opening in its place. The drafts, their files and their keys are those of [92](92-writing.md).

[Talk](../../src/Daoris.Page/src/core/pressing.ts) reads the receiving agent's actions once for the Stop button and
the hint in the box. When the turn ends the hint invites a new message. An outstanding request names the agent waiting
for an answer. An ordinary reply can stay unread without joining that list ([128](128-work-inside-a-reply.md)).

## How it fits together

- **Layers.** `assistant/` turns rows into the library’s public types and stands between the organisms and the templates.
  All drawing layers may use `@daoris/ui`. [check-layers](../../src/Daoris.Page/check-layers.ts) keeps components out of
  the record and keeps an organism from importing `assistant/`.
- **What stays the same object.** A line that did not change keeps its entry ([kept](../../src/Daoris.Page/src/core/kept.ts)),
  so that an answer being written need not redraw the rest of a long conversation.
- **Two designs in one document.** The page styles by tag and attribute. [apart](../../src/Daoris.Page/apart.ts) scopes each of
  its sheets to stop at a component and resume at an explicit `data-page-slot`. `tokens.css` and `ground.css` are shared. The page's colours and
  the library's are two lists of the same values, and [check-css](../../src/Daoris.Page/check-css.test.ts) compares them.
- **Building.** [vite.config](../../src/Daoris.Page/vite.config.ts) reads the library from its source with the page's one React, so
  the library needs no separate bundle. The [type check](../../src/Daoris.Page/tsconfig.components.json) reuses its declarations
  when the components are unchanged. The desktop project tracks the source of both.
- **The preview** at `/assistant.html` opens this same window over [a pretend host](../../src/Daoris.Page/src/gallery/assistant-host.ts).
  It is a place to try the page, and never part of the desktop's build.

## What this replaced

The old session and request pages, their transcript, composer, queue, story and list, and the box's own quoting are deleted.
The task menu can show exchanges with the person, changes of hands or results alone. The active filter in the header returns to the full record. A separate switch shows only what was said. `Editor` remains for the forms
of a task's acts. [What waits](107-waiting.md) and stepping in with an agent use the [shared box](106-members.md).

## Trying it

`npm run dev` in `src/Daoris.Page`, then `/gallery.html` for every state and `/assistant.html` for a story that answers.
In the desktop itself, one round covers the joins: give the team a request with a file, open the agent's conversation,
type while a permission arrives, answer it, open the result, go back to its line, and close and reopen the window with
words left in the box.

## Not done

- Words inside an act's input or output are found by the search over everything, not by Ctrl+F.
- A task's own page reads its results. The live files of an agent open only in that agent's conversation, as before.
- A maker's own conversation outside Daoris is not listed.
