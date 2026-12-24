# 95. Settings, and everything that can be added

A person comes to Settings to change one thing, and to extensions with a folder in
hand. Settings is one page to read, with its sections beside it. Everything that can
be added comes in through one door, whichever layer it belongs to.

## One page

The [place](../../src/Daoris.Page/src/places/settings.tsx) puts the sections at the
side and the open one in the reading column. In a narrow window the sections stand
above it. Arrow keys, Home and End move between them either way. A section is a list
with hairlines between its items, drawn as [note 108](108-settings-at-work.md) says.
What is only on or off is a switch, and the press is the change.

An account's switch stands beside its state. A role opens in place. A plugin's tools
stand together in Permissions under the name their author gave them.

## Two kinds, one door

A plugin brings agents tools and skills. It is a registration in the settings, so
each scope turns it on or off and each tool has a permission like any other action.
A system extension is native code. It extends the contracts a start is composed
from: the system (HAL), model drivers, plugin formats, kernel services and window
displays. It can extend several at once.

Nobody has to know which one a folder holds. *Add from a folder* asks the plugin
service to look, which runs nothing. It shows what each plugin brings and which
programs installing it will start. What it can read is told in
[note 49](49-layer-5.md#install-a-plugin). When no plugin is there, the page asks whether
this is a system extension and says that its code runs as Daoris does. Only that
second press installs native code.

## What the window reads

[ExtensionRows](../../src/Daoris.Views/ExtensionRows.cs) folds two rows in the
window's own watch and sends them only while Settings is open.

- `plugins` comes from the registrations in `config.loaded` and `config.changed`.
  `plugin.state` adds whether the files changed and how many sessions a program
  runs beside.
- `extensions` comes from `extension.listed`. `extension.status` adds the line a
  service says of itself. What each service and driver does now is no fact in the
  record. The window looks while Settings is open ([note 100](100-plugin-services.md)).

A start clears the running programs and those lines, because neither outlives a
host. A new registration clears what was said of the old one.

The page presses `look`, `install`, `refresh` and `remove` on `plugins`. They become
the plugin service's own requests, which take them from the person alone. One may last
ten minutes, because an installation starts each program to ask for its tools. A row
says what became of its last change, and says a removal above the list, where the thing
itself no longer stands. `extensions`
keeps `install` and `remove`, and gains `enable` and `disable`. An extension that is
turned off keeps its copy and its place in the order, and no start loads it. The
console has the same two words. One that is changed while it runs is listed twice: what
runs now, and what the next start takes. The [page](../../src/Daoris.Page/src/core/extensions.ts)
shows those as one thing.

Turning a plugin on or off is an ordinary save of `plugins.<id>` in the chosen scope,
through the same editor, conflict check and queue as every other setting. C# names its
two values, so *All settings* draws the same switch.

## Where each layer leads

An extension names each layer it stands in and what it brought there. A driver leads to
Accounts and a display to its panel. What a service last said and what it does on the bus
now have a view of their own ([note 109](109-extensions-at-work.md)). *What supplies each layer* lists all five for this start, built in or added.

## What is left

- Changes to native code wait for the next start. Nothing in the window restarts Daoris.
- A display's panel can belong to one conversation. *See the panel* opens Home, where
  only the ones for every place are.
- The plugin service does not list the formats it can read, so the layer list says *Built in*
  for the one this build brings.

## Evidence

[ExtensionRowsTests](../../tests/Daoris.Views.Tests/ExtensionRowsTests.cs) follows a
plugin through a change, a failure, a new registration and removal, and a service's
words across a start. [PluginPressTests](../../tests/Daoris.Host.Tests/PluginPressTests.cs)
covers the presses. [ExtensionTests](../../tests/Daoris.Host.Tests/ExtensionTests.cs) turns
an extension off and on across three starts. The page's
[tests](../../src/Daoris.Page/extensions.test.ts) cover the folder's two outcomes and a
dialog answered too late, and that only the last change to a thing is said. The gallery's `settings-extensions` has each state.
None of these has been run yet.
