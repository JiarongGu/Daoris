# 162. A face for a companion

A person works with a [companion](151-companions.md) for months and knows them by name. A list of names and letters does not look
like the people in it. The person can now give each of them a picture and see them by it in the window. This serves goals 5 and 6
in [the purpose](../purpose.md).

## What it is

A companion's entry in the person's own file takes one more key, `avatar`: a picture as a data URL.

```json
"companions": {
  "3f9c21ab": { "name": "Wren", "instructions": "Listens first and answers in a few plain words.", "avatar": "data:image/webp;base64,UklGR…" },
  "7b04e6d2": { "name": "Moss", "instructions": "Starts with the answer." }
}
```

The key can be left out. The window then shows the letters of the name on a colour. The colour goes with the id, so it stays through a
new name and is the one a chat already marks them with. A picture that cannot be drawn falls back the same way.

- **What is taken.** A base64 PNG, JPEG, WebP or GIF. Anything else is refused with a sentence that names the key and
  does not repeat the picture. As with any refused file, the last good settings stay in force.
- **What an older build does.** It refuses the key, and nothing converts between the two.

## Choosing one

In *Settings › Companions*, choose either the picture or the name to open the card. *Edit* has the name, the words and the picture in one draft, with one Save.

1. *Choose a picture* or *Replace* takes any picture the window can draw.
2. The person moves a square over the part that shows, in the library's [Cropper](../../src/Daoris.UI/src/media/Cropper.tsx).
3. The card shows the new picture at once, in both of its sizes. Nothing is written before Save, and *Discard* brings the old one back.
4. *Remove picture* takes the key out of the file. The name and the words stay.

The picker draws the square as a WebP of at most 320 pixels a side. A file supplied directly can hold an original of any size. An animated GIF
stays animated only where it was written into the file by hand.

## Where a picture goes, and where it does not

| | |
|---|---|
| The person's file, the settings the window reads | the picture |
| *All settings*, a conflict, the search | its kind and size, such as `image/webp, 18 KB`. Only the editor of the entry holds it whole |
| What an agent is told of itself or of [a colleague](156-usual-companions.md) | nothing |
| Lessons, tasks, conversations and what a reader is given | nothing. They keep the id |

A reading and a save of the settings carry the file, and both stay in the record, so a picture that was removed is still in what was recorded before.
That is why the picker keeps a thumbnail, and why a value that is only looked at does not carry it again.

## Drawing someone

Any part of the page draws a companion with [CompanionAvatar](../../src/Daoris.Page/src/atoms/CompanionAvatar.tsx):

```tsx
<CompanionAvatar person={companion} size={32} />
```

`person` is a `Companion` of the settings view, or anything with its `id`, `name` and `avatar`. The name usually stands beside it, so a screen reader
skips the picture. Where no name does, `label` has it read. Where only an id is known, find the companion in `settings.companions`
first: a chat or a task on record does not carry the picture.

## What was not chosen

- **A file of its own, named by a path.** The person's companions would be spread over a file and a folder, and a copy of the settings would lose
  their faces.
- **A link to a picture on the web.** The window loads nothing from outside, and a picture would change or go without the person.
- **SVG in the file.** It is a document and not only a picture. One that is chosen in Settings is drawn into a WebP like any other.
- **Pictures that come with Daoris.** Whom someone works with, and how they look, is theirs to say.

## Where it is held

[Companion](../../src/Daoris.Configuration/Companion.cs) says what a picture is and how a value names it, and
[SettingsFile](../../src/Daoris.Configuration/SettingsFile.cs) reads it. The page has
[the settings](../../src/Daoris.Page/src/organisms/companions.tsx).

[The host test](../../tests/Daoris.Host.Tests/CompanionTests.cs) saves one from the window, restarts, reads it back and looks at what two agents were
given. [The page test](../../src/Daoris.Page/settings.test.ts) keeps it through a new name and takes it away. The gallery's `settings-companion`
[check](../../src/Daoris.Page/src/gallery/interactions.ts) chooses, frames, saves and removes one in a browser.
