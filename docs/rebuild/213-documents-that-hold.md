# 213. Starting from what is written

Somebody new clones Daoris and wants the window open. A developer takes one package and wants to stop a program through it. An agent
asks what is built before it designs the next thing. Each of them goes by a document, and on 24 December 2026 each would have been
stopped or misled. This serves goals 5, 10 and 11 of [the purpose](../purpose.md).

## What was wrong

| Read | What happened | Now |
| --- | --- | --- |
| The README's first command, `node tools/worktree-setup.mjs`, in a plain clone | It refused: a clone is the main checkout, and the command is for a worktree beside it. The second command alone never installs the page's packages | [Two commands](../../README.md#open-the-desktop-on-windows) that work there. The worktree command stands with work on Daoris itself |
| `daoris-host serve` in a terminal | No installer puts it on the search path | The README runs the one that [the archive](232-desktop-distribution.md) brings and says what to write in a checkout, as do [the examples](../../examples/README.md) |
| [Note 38](38-hal-service.md), which is also the README of two packages | It taught `group.cap@1`, `group.stop@1`, `group.kill@1`, `proc.stop@1`, `proc.kill@1` and `file.write@1`. None exists. A service written from it could not have stopped a program and would have believed in a memory limit | The acts, faults and events of the code, how long a program is given to end, and a program to copy |
| [Note 37](37-platform.md) | Limits on a group and the room of a volume, both gone | What the contract gives |
| [Note 80](80-effective.md) | A draft of a design, still naming a hook for Grok that was not built | The contract drivers and the runtime keep today |
| [The index](../README.md) | It said it lists every current note and left out fifteen | All of them |
| [The glossary](../areas/glossary.md) | Six rows gave names from the product before the rebuild | The names in the code. Rows for things that are gone have left |
| [The roadmap](../../ROADMAP.md), the board and [the archive](../task-archive.md) | They ended with note 74. More than a hundred later notes were built and nowhere said to be | What landed, what is on trial, and the three responsibilities that come next |
| [Note 49](49-layer-5.md) | It promised a fact, `task.woken@1`, that nothing writes. A plugin that waited for it would have waited for ever | Waking is worked out from the settlement |

## Where each thing is said

- **What an act of Hal means** is note 38's. The board and the roadmap no longer repeat it. The three had come apart.
- **Whether something has landed** is the archive's. A note describes the tree it is in and says nothing of `main`.
- **What comes next** is the roadmap's.
- **Which package needs which** is the table in [note 140](140-packages.md), held against the projects' own references.

## Tried

- The sources as they were staged, copied to an empty folder. `npm ci --prefix src/Daoris.Page` took 6 seconds with a filled npm cache, and
  `dotnet build src/Daoris.Desktop` two and a half minutes with the machine busy. Both programs and the page were there. The window was not opened.
- From that folder, with an empty `DAORIS_HOME`, `extension list` and a console session of `help` and `quit`.
- The programs in notes [38](38-hal-service.md#use-it-in-another-host) and [146](146-repositories.md#use-it-in-another-host), compiled against
  this tree's packages and run on Windows. The first ran Git in a group and read what the group had used. The second read the branch and commit of a new repository.
- A script that compares the index with the notes, the package table with the project files, the kinds and faults in note 38 with
  the protocol, the glossary's names with the code, and every relative link and heading. It was red on six of its lines before and on none after.

## Not chosen

- **Letting the worktree command accept a clone.** Its refusal protects the main checkout, whose files it would copy onto themselves. Somebody who only
  wants the window needs one of its steps.
- **A second guide for the packages.** Two texts about one act are how this began. The note is the guide, so it starts with how to use it.
- **Marking every note as trial or landed.** More than a hundred lines would have to change on the day it lands.

## Follow-up

- [The guide checks](../../tools/rebuild/guides.test.ts) hold the index, the HAL contract and the package table against their sources.
  The full link and glossary comparison remains a one-off reading.
- Packing now prints the labels and repository paths of relative links as text. The doctrine package carries
  [its area guide](../areas/doctrine.md). The guides from four local packages were compared with the source documents.
- The behaviour of notes 100 to 208 was not compared with the code sentence by sentence.
