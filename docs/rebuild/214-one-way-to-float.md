# 214. One way to float, close and choose

A person opens a menu in one part of the window, scrolls, presses Escape and goes on typing. Each group of the
[component library](99-independent-ui.md) had written that for itself, and each did it a little differently. A list being read jumped back
to its top in one place and stayed in another. Now the behaviour is written once, in the library's foundation. The groups keep their looks,
their entries and their words. This serves goals 6, 8 and 11 of [the purpose](../purpose.md).

## What was wrong

The checks below ran on the old code first, in a real browser. None of the six groups passed.

| What a person does | What happened |
| --- | --- |
| Scrolls the page with a long list open | The list jumped to its top in context, data, workspace and artifacts. In files and media the menu closed, though its control was still there |
| Presses Escape after the focus fell to the page | Nothing, in most menus and panels and in every dialog |
| Goes to another window with a menu open | It stayed open in context, data, media, workspace and artifacts |
| Scrolls after a right click | In data and conversation the menu stayed on a point its row had left. In developer it closed when something else scrolled |
| Presses Escape while a dialog is busy | In context, files and part of artifacts the browser was left to decide. At a second press it closes the dialog, and the application still believes it open |
| Opens a long list in a low window | In data, files, workspace and documents it reached past the edge |

## What is shared

| In `src/Daoris.UI/src/foundation` | Carries | Used by |
| --- | --- | --- |
| [float.ts](../../src/Daoris.UI/src/foundation/float.ts) | `useFloat` places what floats, follows its control and hands the focus back. `useMenuFloat` and `useMenuKeys` add the keys of a menu | Menus, panels and selection bars of context, data, developer, documents, files, forms, conversation, calendar, workspace, artifacts, media and prompt |
| [modal.ts](../../src/Daoris.UI/src/foundation/modal.ts) | `useModal` opens a native dialog and answers Escape, the backdrop and the browser's own request to close | Dialogs of context, forms, artifacts, calendar, files and media |
| [segments.tsx](../../src/Daoris.UI/src/foundation/segments.tsx) | `Segments`, one choice among a few side by side | Eight groups. The review had counted seven of these copies. The eighth was in files |

The rules a person can feel are in [the foundation's guide](../../src/Daoris.UI/src/foundation/API.md#浮层的共同规矩). Three needed a decision:

- **Beside a control, it follows. On a point, it closes** when what lay under the point scrolls. A menu beside a button still means that button.
- **A menu closes when the window loses the focus. A panel stays.** Somebody copying a line from another window must find the half-filled form.
- **A dialog always takes Escape itself.** The application may refuse to close. The browser never decides in its place.

The old `forms/core/placing.ts` and `conversation/core/floating.ts` are gone. The library's source is about 850 lines shorter.

## What stays apart

- **Navigation's layers.** They hold a stack of modals, submenus with room for the pointer to cross, and a way out that is animated. They already stand in the same queue for Escape.
- **The segmented field of forms.** It is made of native radio buttons, so a form can submit and validate it.
- **Hints and notices.** They take no focus and are not closed by a press outside.
- **What is drawn under the pointer during a drag** in files and workspace. It is a picture of the thing being moved.
- **The prompt's sheet at the bottom of a narrow window.** It is an arrangement given to `useFloat`.
- **The switches of context, prompt and artifacts.** Each is one button whose keys come from the browser. They share no steps that could drift apart.

## Half the library is not in the desktop

The review measured that and suggested removing four groups until something uses them. The measurement holds. The conclusion does not follow:
the person asked for [a library that stands on its own](99-independent-ui.md), with its examples. Those groups stay, and use the shared
behaviour like the rest. What was a second implementation of a control in use is what left.

## Tried

- [overlays.test.ts](../../src/Daoris.Page/overlays.test.ts) opens [37 subjects](../../src/Daoris.UI/catalog/overlays.tsx) in headless Edge and walks each through scrolling,
  Escape, a press outside, the keys, and where the focus goes. It takes about 15 seconds.
  It lives beside the page's tests because the browser runner is there. The library has no test runner of its own.
- The menu for adding a filter and the one for zoom were checked last, and were red. In the first, Tab did nothing at all: this change had caused that. Both are repaired.
- 31 states of the desktop that use these parts, at two widths, each through the check it already had. All 62 passed.
- The same 29 overlays and choices drawn by the library before and after, compared pixel by pixel. 23 are identical. In the other six the edge of the window
  is respected, the calendar no longer covers its own control, or the button of an open media menu looks pressed.
- The type checks of the library and the page, the library's build and its declarations.

## Not tried

- Touch, a screen reader, and an input method choosing words inside a menu.
- The desktop's own window. Everything above ran in a headless browser.
- The pictures compared were light, in one width. Dark, narrow and zoomed windows were not compared.
