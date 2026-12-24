# 89. The design kit: one hand for the whole window

The window's own components and the roles they are drawn in. The list, the conversations, the tasks and the start of new
work are drawn with the [independent components](105-desktop.md), which hold the same colours. It serves goals 4 and 6 of [the purpose](../purpose.md):
one quiet place for many makers' work, where what needs the person is the only thing that stands out.
[Note 14](14-window-design.md) gave the tokens their names; this note says what they are for now.

## The direction

- **Neutral greys.** The reading surface stands a shade lighter than the rail. In daylight it is white.
- **Colour means something.** Blue is the one act that moves the work on, the focus ring and what is under way. Amber waits on
  the person. Red is a failure, green an outcome. Where you are and what the pointer is over are greys, so a list of a
  hundred tasks stays calm.
- **A hairline or a step of grey, never both.** Parts of a page are set apart by a line and air (`Section`). A box is for a group
  that is acted on as one. Shadows belong to what floats.
- **Words first.** A state is said in words beside its mark. A count is a figure after a heading, not a badge.
- **Nothing jumps.** A press on its way keeps its size, its words and the focus. A list keeps its marks in one column.

## What there is

|Need|Use|In|
|---|---|---|
|An act|`Button` (`primary` once in a view, `default`, `ghost`, `danger`; `busy` while it is on its way)|`atoms/button.tsx`|
|An act that is only a mark|`IconButton`, always with its `label`|`atoms/button.tsx`|
|Taking words along|`Copy`, `Download`|`atoms/button.tsx`|
|Typing|`Field` (`multiline`, `search`, `code`, `help`, `problem`)|`atoms/field.tsx`|
|One of a few known values|`Segments` when they fit side by side, `Choice` when they do not, `Check` for on or off|`molecules/tabs.tsx`, `atoms/field.tsx`|
|Acts or fields that open beside a control|`Popup` with `MenuGroup` and `MenuItem`, or `role="dialog"` with fields|`atoms/floating.tsx`|
|A row that leads somewhere|`Item`; `Entry` for a task or a conversation|`molecules/item.tsx`, `molecules/entry.tsx`|
|A titled part of a page|`Section`|`molecules/section.tsx`|
|More of the same thing, in place|`Fold`; in settings the library's `SettingsEntry`|`molecules/facts.tsx`|
|On its way, nothing, did not come|`Loading`, `Empty`, `Failed`|`molecules/notice.tsx`|
|Something to know before going on|`Notice` (`strip` across the window)|`molecules/notice.tsx`|
|A key press|`composing` first, then `stride` for arrows, Home and End|`core/keys.ts`|

## Decisions

- **A select stays the platform's.** Where the engine lets a page draw the list (`appearance: base-select`) the kit draws it in its
  own hand; elsewhere the platform's list appears. A list built by hand was rejected: it would have to rebuild typing to
  find, the reader's words and the arrows, and be wrong somewhere.
- **One floating layer.** `Popup` places, focuses, closes and gives the focus back for every menu and small form. Escape goes to
  it before a pane or a drawer. The place is worked out by one function without a page (`core/placing.ts`), so it is tested
  without a browser. It follows scroll, resize and its own content's size by their events; nothing polls.
- **Busy is not disabled.** A disabled button drops the keyboard's place. A press on its way refuses a second one and keeps the
  focus; `disabled` is for what cannot be pressed at all, and its `title` says why.
- **The accent left the lists.** The current row was a blue field. With many makers' work in one list it outshouted the mark that
  waits on the person.
- **The field's ring is its edge.** One line around what is being typed, not a border inside an outline.

## Where to look

The gallery's first six entries (`kit-controls`, `kit-fields`, `kit-floating`, `kit-lists`, `kit-states`, `kit-charts`) draw the real
components in both themes, both languages and the narrow frame. `check-css.test.ts` holds every ink on every surface, the
new greys included, and that no grey strays from neutral. `kit-controls` and `kit-floating` also press and type.

## Still open

- The answers, the team and the settings are still drawn with these parts beside pages that use the independent ones.
