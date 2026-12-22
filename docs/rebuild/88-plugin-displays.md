# 88. What an extension can show

An extension can have work for an agent and something to show the person.
A service may serve a tool even with the window closed. A display can follow
someone else's facts without being a service. The two start independently.

## One watch for the window

A display contributes a [DisplaySource](../../src/Daoris.Views/DisplaySource.cs)
to the window. It names its slot and the record kinds it follows. The window
already has the order, replay boundary, open place, pending paint and delivery
version. Its [reader](../../src/Daoris.Host/WindowReader.cs) includes the
contributions in that same subscription. A private kind can reach a display
without teaching the runtime to interpret it.

On each matching record, the contribution gets the previous panel and the record.
Return the same value to leave it alone, a new value to show it or null to
withdraw it. Keep the fold in that value so that opening a record afresh rebuilds
it from the beginning. A package can contribute several independent displays.
Only panels for the current place and panels with no place appear on screen.

[Panels](../../src/Daoris.Page/src/organisms/panels.tsx) uses the inspector's
document renderer and ordinary navigation. A title opens the content. A target
goes to the corresponding place with its usual history, reading position and
draft. A new value changes the content of an open panel in place. With no
panels the window uses no room for them.

## Evidence

The [watch test](../../tests/Daoris.Views.Tests/SnapshotTests.cs) follows a
private fact across replay, live updates, a change of place and withdrawal.
The [page test](../../src/Daoris.Page/window.test.ts) reads and removes the
panel through the store. The navigation gallery opens a journal, follows its
link into a second conversation and comes back.
