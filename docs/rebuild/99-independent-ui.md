# 99 · An independent desktop component library

The person wants a component library first, built on its own. It should be possible to assemble the interactions of a desktop assistant and support the eleven goals in [purpose](../purpose.md). A component takes a model of what is visible and reports what the person did. The host decides how to carry it out and supplies the next state. The catalog uses local examples. No model runs when someone opens it.

## Boundary

The page in [89](89-design-kit.md) owns a working screen, its vocabulary and the desktop protocol. Its gallery opens that screen. Importing it into another front end would also bring its store, generated wire types and assumptions about where a session lives. The independent package in [Daoris.UI](../../src/Daoris.UI/README.md) instead takes React as a peer. It has its own entry, styles, type declarations and catalog. The [desktop window](../../src/Daoris.Page/src/places/window.tsx) now uses the library in its [assistant view](../../src/Daoris.Page/src/assistant/room.tsx). The [desktop integration](105-desktop.md) keeps the store and the host actions in the page.

A model choice, the tier which actually ran, a queue and the state of a transition are separate information. A request to transfer work does not by itself mean it arrived. A contribution can supply more than one capability. Its kind is a label from the caller. Rendering a setting does not decide who can change it. Granting permission, dispatching work, reading memory and executing an extension stay outside the UI. These distinctions hold for a writing project without a repository too.

A plugin can register itself as a service, intercept, schedule and receive work and also contribute a driver, a platform implementation or a view. The [station example](../../src/Daoris.UI/catalog/examples/plugin/Demo.tsx) separates the lifetime of the panel from the lifetime of the collector. It shows a new reading and a repeated one using a local script. The component kit takes those outcomes as inputs. Only a run through the kernel can establish that interception actually took place.

The [service desk](../../src/Daoris.UI/src/preferences/services/Desk.tsx) accepts the window's extension rows. A missing reading and a detached service are different states. A group counts the messages waiting and received. Only the in-hand count belongs to the individual reader. The result of an interception comes from the record. Membership and counters alone do not establish it.

## What connects to the controls

The desktop connects to **Daoris**. Claude Desktop is an interaction reference. The same conversation may pass between agents from different makers. Provider events, account details and protocols belong in their drivers. The controls accept the information needed to display a turn, including the tier that actually ran when known. A maker's name can be data without becoming a condition in a component.

The desktop already has the route. Keep its adapter on the application side when moving a screen to the library.

- [ViewsModule](../../src/Daoris.Desktop/ViewsModule.cs) exposes the Daoris view through Shenora. The [page connection](../../src/Daoris.Page/src/core/host.ts) subscribes to `VIEWS.CHANGE` and `VIEWS.STATUS` and opens a snapshot with `VIEWS.OPEN`.
- [Store](../../src/Daoris.Page/src/core/store.ts) owns ordering, duplicate events and recovering missed changes. A screen maps the resulting rows to the list and conversation. Component callbacks use the page's [actions](../../src/Daoris.Page/src/core/press.ts) with the current row and version. The application sends `VIEWS.PRESS` and displays the resulting state.
- The existing [output index](../../src/Daoris.Page/src/core/outputs.ts) groups what was produced or used. Keep the source entry, turn, session and revision when presenting a result. An output supplied by a plugin takes this same route.
- An original attached to a message can use the [reader](../../src/Daoris.UI/src/outputs/README.md) as a reference. This keeps its link to the message that supplied it. Opening a reference leaves the list of results, the latest delivery and unread counts alone.

The catalog supplies local data in place of a running host. It does not connect to a maker's desktop or take a dependency on the page. Installing the package and replaying a view event are separate checks from running the desktop with a real driver.

The [assistant view](../../src/Daoris.Page/src/assistant/) maps session rows, individual messages and the output index to the public component types. It keeps the open item and reading position by session. Changing the maker can change the data, but never selects a different event transport or a maker-specific page.

### Trying the page connection

Run `npm run dev` in `src/Daoris.Page` and open `/assistant.html` at the address it prints. The [preview](../../src/Daoris.Page/src/gallery/assistant.tsx) uses the same connection and store as the window. Its [local host](../../src/Daoris.Page/src/gallery/assistant-host.ts) answers requests and emits changes through the browser fallback of the Shenora bridge. It is an exercise of the page contract. No external model, account, tool or real publication is involved. The regular desktop build starts at `index.html`.

Use the plus at the top of the list to [start work](../../src/Daoris.Page/src/assistant/opening.tsx). The team can take the person's words or materials on their own. Choosing an agent names a role. The page shows the provider and model configured for the role. The home screen in both builds uses [the same opening actions](../../src/Daoris.Page/src/core/opening.ts). Returning to an earlier conversation leaves an unsent request at the start.

Try sending the prepared publication request, declining it, then asking for a helper. The returned work should appear with its source. Leave a few words unsent, switch to a different conversation, come back and use the simulated restart. Check the draft and open the outputs again. Choose another scene to see the same components with an existing snapshot from the page gallery.

## Reading, switching and finding work again

The [sidebar guide](https://support.claude.com/en/articles/18694317-get-started-with-the-new-look-in-claude) puts pinned items, personal sections and recents within reach. The [desktop guide](https://code.claude.com/docs/en/desktop) keeps background work and changes beside a conversation. The [task guide](https://support.claude.com/en/articles/13345190-get-started-with-claude-cowork) describes progress while the work is running and a preview of the result. These are reference interactions. Individual clients and accounts can have different layouts.

The installed desktop client's packaged styles and labels also show folding of long prompts, a prompt kept in view, actions revealed with focus or hover, an unread jump and an indication that a visible output is only a portion of the whole. The library uses its own components and words. A menu label alone cannot establish how a particular build behaves.

Follow one piece of work across the three surfaces.

| Surface | What stays in sight | What to try |
| --- | --- | --- |
| Conversation | The question, current response, who is working and anything that needs a decision | Read up during a stream, expand a tool result and return to the latest answer. Collapsing activity must leave a failed step and an unanswered request discoverable. |
| Session | The project, unread or waiting work, draft and last reading position | Move to a waiting session and back. The other session must not inherit the first one's open output or unsent text. Search for a phrase inside a message and follow the hit. |
| Output | Progress while running, the item that was produced, its revision and the message that produced it | Inspect earlier rows as new data arrives, then return to the live end. Check a partial output against its available total. Open the deliverable and get back to the right message. |

A preview or a file may exist before an agent finishes, and a second agent can review a different revision. The display should keep the producing message, the selected revision and the review outcome distinct. There need not be any source tree or command in this work.

Check spacing with both panes open and with the output area alone. The reader uses its own available width to lay out the title, actions and source. A count or activity dot needs room beside the label. In the state gallery, compare an empty response with a partial table and a long log. Let the delayed content arrive before measuring the next row. Each excerpt owns the space for its footer including the file location and action, and a scrollable preview should start with whole rows.

## How to see what the kit can express

The [scenario catalog](../../src/Daoris.UI/catalog/scenarios.tsx) links the use cases to the relevant component families. The desktop examples draw on the public [desktop workspace](https://code.claude.com/docs/en/desktop), [conversation and task](https://support.claude.com/en/articles/16761823-claude-cowork-and-chat-are-one-claude) and [artifact](https://support.claude.com/en/articles/9487310-what-are-artifacts-and-how-do-i-use-them) descriptions. The other set follows the goals in order, including handover, human decisions, correction and long-lived work. They name what to try. Runtime integration is a separate result.

The catalog uses the actual module exports and extracts local parameter descriptions at build time. Examples, source listings, this index and the TypeScript compiler stay out of the distributed component code. Each live example runs in its own document so that its viewport, focus, floating layers and shortcuts can be exercised separately. No page route or bridge is needed.
