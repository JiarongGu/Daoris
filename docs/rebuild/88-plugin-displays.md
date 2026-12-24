# 88. What an extension can show

An extension can have work for an agent and something to show the person.
A service may serve a tool even with the window closed. A display can follow
someone else's facts without being a service or a driver. The two start independently.

## One watch for the window

A display contributes a [DisplaySource](../../src/Packages/Daoris.Views.Display/DisplaySource.cs)
to the window. It names its slot and the record kinds it follows. The window
already has the order, replay boundary, open place, pending paint and delivery
version. Its [reader](../../src/Daoris.Host/WindowReader.cs) includes the
contributions in that same subscription. A private kind can reach a display
without teaching the runtime to interpret it.

`DisplaySource.Follow` has two halves. *Take* folds each matching record into
whatever the display keeps, during replay and live. The same value back means
nothing changed. *Show* makes the panel of what is kept, and null withdraws it.
[Displays](../../src/Daoris.Views/Displays.cs) calls *Show* only for a window
that has a place open, so replaying a long record costs its folds alone. Records
that came together are drawn once. Every watch begins with fresh folds. A source can also name a slot per record, which
gives it one panel for each session, task or other thing its records speak of.
Only panels for the current place and panels with no place appear on screen.

The watch only hands a record over. Each contribution folds and draws on a worker of
its own, one call at a time and in the order of the record, and the window paints the
rows it drew last. So a panel can appear a moment after the page, and slow code is
late with its own panels and holds up neither the window nor another contribution.
Two contributions of one plugin can run at the same time, so what they share must
allow it.

A contribution that throws stops alone. Its last panel stays and says why it no
longer updates. One whose call has not returned within 10 to 20 seconds is stopped in
the same way. Its thread cannot be taken back, but nothing it still does is shown. The
watch and the other panels go on.

## Blocks

A panel is a title, a tone, a one-line summary and a list of
[blocks](../../src/Packages/Daoris.Views.Display/DisplayBlock.cs). A block has a kind, that kind's
own data, and the blocks it arranges. The set of kinds is open.
[Show](../../src/Packages/Daoris.Views.Display/Show.cs) writes the ones every window draws:

- text: `text` (Markdown), `document`, `code`, `diff`, `log`, `notice`
- values: `fields`, `stats`, `table`, `list`, `progress`, `bars`
- charts: `chart` (amounts by step), `trend` (readings over time), `share`
- structure and time: `tree`, `timeline`, `figure`
- things to open: `actions`, `link`
- arrangement: `stack`, `columns`, `section`, `tabs`
- inside a line or a cell: `time`, `duration`, `tag`

Code, patches, program output and charts are drawn by the readers and charts the window uses for its own files, terminal and
usage. A chart reading that is null is drawn as missing, never as nought.

Words are a [Phrase](../../src/Packages/Daoris.Views.Display/Phrase.cs): a string, or the same
words in several of the window's languages. A link names a place of the window,
which opens with its usual history, reading position and draft, or an https
address, which opens in the browser. A block starts no work, so it needs no
permission of its own.

## Renderers

The page keeps its renderers in one [registry](../../src/Daoris.Page/src/core/display.ts).
A renderer reads the block's data and draws it. The
[standard kinds](../../src/Daoris.Page/src/molecules/display/standard.tsx) are
added the same way as any other:

```tsx
displays.add("garden.weather-map", {
  read: data => number(fieldsOf(data)?.zoom),
  Draw: ({ value, visit, inline }) => <WeatherMap zoom={value} />,
});
```

A block already on screen is drawn by a renderer that arrives later.
Until then the window shows the block's own `Text`, then the blocks inside it,
and only without either the data itself. Data its renderer cannot read, or a
renderer that throws, is named in place and takes no other block with it.

[Panels](../../src/Daoris.Page/src/organisms/panels.tsx) gives each panel one
line in the [column beside the page](93-desktop.md). It comes out by itself where it does not cover the page,
and a button on the strip opens and closes it. The first panel
stands open. A press opens another below its line and closes the first. A new value changes an
open panel in place, keeping what the person sorted or unfolded. Under them a button
leads to the extensions they came with ([note 95](95-settings-and-extensions.md)).
With no panels the window uses no room for them.

## Evidence

The [watch tests](../../tests/Daoris.Views.Tests/SnapshotTests.cs) follow a
private fact across replay, live updates, a change of place and withdrawal,
a source with several slots beside one that fails, and one that is slow and then
never returns beside one that is not.
The [page tests](../../src/Daoris.Page/window.test.ts) read and remove a panel
through the store, draw one of each kind in both languages, and add a renderer
for a kind the window did not know. The navigation gallery opens a
[journal of every kind](../../src/Daoris.Page/src/gallery/displays.ts), follows its
link into a second conversation and comes back.

The [Journal example](../../examples/extensions/Daoris.Example.Journal/Journal.cs)
contributes a kernel service and a display from one installation. Its service
keeps the journal for agents. Its [home panel](../../examples/extensions/Daoris.Example.Journal/JournalDisplay.cs)
shows the latest result, the earlier ones in a table and which session started
which, each linked to its session. The panel folds the record itself, with no
request to the service.
The [installation test](../../tests/Daoris.Extension.Tests/InstallTests.cs)
loads Journal alongside a separately installed driver, finishes a session,
opens the same home in a new process and checks that removing Journal removes
its panel.
