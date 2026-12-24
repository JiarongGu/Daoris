# 108. Settings on the independent components

Settings was the last large page drawn with the window's own controls. Its shell, General, accounts, roles, permissions and
the exact file now use the [component library](99-independent-ui.md), as the [desktop](105-desktop.md) does. What a setting
means and how it is saved did not change: `store.editor` in [settings](../../src/Daoris.Page/src/core/settings.ts) still
queues the choices, keeps the one draft, sees a conflict and leads back to a change that was left.

## Where each part lives

| Part | Drawn by |
|---|---|
| Sections, search, page width, what waits in each section, [the way back to the work](185-back-to-work.md) | [the place](../../src/Daoris.Page/src/places/settings.tsx), in the library's `SettingsShell` |
| General, roles, every key, the exact file, what needs saying first | [settings](../../src/Daoris.Page/src/organisms/settings.tsx) |
| Companions, their words, [their pictures](162-a-face-for-a-companion.md) and [where they work](166-where-a-companion-works.md) | [companions](../../src/Daoris.Page/src/organisms/companions.tsx) |
| Accounts, signing in, where an account runs | [accounts](../../src/Daoris.Page/src/organisms/accounts.tsx) |
| Rules, approvals, history | [permissions](../../src/Daoris.Page/src/organisms/permissions.tsx) |
| One setting, its draft, a cast, a declaration, the scope | [setting/](../../src/Daoris.Page/src/organisms/setting/parts.tsx) |
| Extensions | its own organism ([109](109-extensions-at-work.md)), given the same store, view and search |

The library's `preferences` family gained the parts that any program's settings need: `SettingsShell`, `SettingsRow`,
`SettingsEntry`, `SettingsDraft`, `SettingsChoice` and `SettingsConfirm`. They hold no setting and save nothing.

## How a change goes

- **A choice is the change.** It shows at the press and says *Saved* beside itself. The arrows only move between the
  choices, because a save for each one passed would be written to the file.
- **Anything longer opens beside its value.** One draft is open at a time. While it holds words, the other editors wait and
  say so. Choices do not wait.
- **Why Save waits is written next to it.** A disabled button takes no focus, so a tip on it never reaches the keyboard.
- **A conflict shows the other value** under the draft. *Keep mine* saves over it. Nothing is replaced silently.
- **What lasts asks once more in place:** removing an account, deleting a role, giving an approval.
- Escape closes an editor nobody typed in, and never one with words in it. Ctrl or ⌘ with Enter saves.

## Wide and narrow

The sections stand at the side while the shell has 780 pixels, and become a strip above the page below that. The shell
measures itself, not the window, so a column beside it counts. [The way back](185-back-to-work.md) stands over the
sections and stays there while a narrow page is read down. *Wide* in General lets the page fill what is there.

## The parts that are still the page's

A receipt and an account's allowances are drawn by molecules that other pages share. They stand in `PageOwn`, which marks a
`data-page-slot` so that the page's sheets reach in again. A new part needs no slot when it is drawn with the library.

## Rejected

- A second state for the form: two places would disagree on what is unsaved.
- One long page with a Save at its foot: a refused value would hold back the others.
