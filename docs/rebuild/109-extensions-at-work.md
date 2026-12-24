# 109. What was added, and what it does now

A person opens *Extensions* for one of two reasons. They want to add, change or remove something, or they want to know
what a plugin is doing. The page used to answer both in one long list, with controls of its own. It now draws the
[library's](99-independent-ui.md) catalogue, folder review and service desk over the rows the window already had.

A plugin is a layer of service ([note 100](100-plugin-services.md)). It may stand before other services, take work, follow,
register parts while it runs, bring a driver or the system itself, or show a panel. The page must not make any of these
look like the main thing, and a plugin without a panel is as visible as one with it.

## Two views of one reading

| View | Answers | Drawn by |
|---|---|---|
| Added | What is here, is it on, who may use its tools, what changed | `ExtensionCatalog`, with plugins and system extensions in one list |
| What they do now | Where each service stands on the bus, what it holds, what needs a look, which way a kind of message goes | `ServiceDesk` |

[The page](../../src/Daoris.Page/src/organisms/extensions.tsx) keeps the list of changes above both, so turning from one
view to the other loses nothing. It begins with the first reading after Settings opens and ends when Settings closes. A
layer without a reading says that nobody could see it. It never says that the layer is idle.

What is wrong stands where it can be acted on:

- A failed service, a kind it declares and does not take, and a panel that stopped are findings on the desk. Each leads
  to its place. The switch between the views carries their number.
- Conversations whose driver is gone are named above both views, by driver, with a button to each. The conversations'
  own rows say so ([`undriven`](../../src/Daoris.Page/src/core/extensions.ts)).
- What became of a press stands on the card or the plugin it changed. A removal is told above the list.

## What can be pressed

| | Plugin | System extension |
|---|---|---|
| On or off | saves `plugins.<id>` in the chosen scope | `enable`, `disable`, from the next start |
| Take away | `remove`, asked in place first | `remove`, asked in place first |
| Else | read again, use the setting above, permissions by role | see what it does now |
| Leads to | permissions | Accounts for a driver, its panel for a display |

Tools and skills have their permission on the card, with where the value comes from. All of this goes through the same
`Store`, `Actions` and settings editor as before. The host and its requests did not change.

## Links

`settingsSearch.key` says what is open, so Back, search and other pages can lead to it. `plugin/<id>` and `native/<name>`
open a card. `extension/<name>` and `display/<name>` open the desk at that plugin or its panel. `running` opens the desk.
A panel for the page the person came from is drawn on the desk itself. Any other is on its own page, and the desk says so.

## Panels

[Panels](../../src/Daoris.Page/src/organisms/panels.tsx) beside a page are the library's `DisplayList`. The blocks inside
still go to the page's [registry](88-plugin-displays.md#renderers), so a kind that a plugin brings is drawn as before. One
panel is open at a time. The column comes out by itself where it does not cover the page, and stays away once the
person puts it away. A panel asked for by name is the one that is open.

## Not done

- What an interceptor decided is in the record and not in the window's rows. The desk has room for it (`events`), and
  [ExtensionRows](../../src/Daoris.Views/ExtensionRows.cs) would have to carry it. Until then the changes are the
  differences between two readings, and the desk calls them that.
- A system extension changes at the next start, and the window cannot restart Daoris.
- An extension that waits for its first start does not say what it will bring.

## Evidence

The page's [tests](../../src/Daoris.Page/extensions.test.ts) cover where each link leads, which panels belong to an extension
and how stopped conversations are grouped. The [window tests](../../src/Daoris.Page/window.test.ts) draw both views from
the gallery's `settings-extensions` and turn an extension off. The gallery's
[walkthrough](../../src/Daoris.Page/src/gallery/interactions.ts) goes through the panel and back with real presses. The desktop run opened the empty catalog. The preview
uses the gallery’s installed packages and their event updates so an existing plugin can also be inspected and refreshed.
