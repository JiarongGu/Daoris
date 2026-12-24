# 110. Where new work starts

The person said that the repository and the folder to begin in should be theirs to choose, as in Codex and Claude. One
agent could only be given a folder, the team only a registered project, and each kept what the other had chosen out of sight.
Both have one control under the message box. It shows where the agent works. No place is required (D42).

## The three places

| Chosen | The team | One agent |
|---|---|---|
| A registered project | A copy from the project's main line, its checks, then its landing | The project's folder, with the project's settings |
| A folder on its own | The writer changes that folder itself. The reader sees the result and the files named with it | That folder |
| A named workspace | Its own room with the workspace's settings | A separate folder with those settings |
| None | An empty room, given back when the work is done | An empty folder of its own, under `conversations` in Daoris's home, which nothing clears |

The explanation follows the chosen place. When the chosen agent's account runs on another system of this computer, the
system is named first, and the list of agents has it too. The list holds the registered projects, the workspaces that work was in
without a folder, then the folders the person's work was in, the latest first. Its search takes a whole path
or a new project name. The system's own dialog opens from its foot.

## What keeps the place true

- **One meaning.** [where](../../src/Daoris.Page/src/core/where.ts) reads the draft against the registrations as they stand.
  A folder is a project only where one is registered at exactly that folder. One inside it, or one of the same name, is not.
- **Nothing left over.** Choosing sets every field of the place. A project that moved is worked on where it is now. One
  that is registered no more holds the words back and says so.
- **A guess stays a guess.** One agent begins where the person was last at work. That is not carried over to the team, and
  it does not come back once the person has said there is no folder.
- **Looked at first.** The host looks at a folder from the list, or a typed one, as it does at one from the dialog: `path` in
  the `folder` press of [HostWindow](../../src/Daoris.Host/HostWindow.cs). The console uses the same press. Until the
  answer, and after a refusal, the place stays as it was.

## How it reaches the agent

A start with no folder is given one by [the runtime](../../src/Daoris.Runtime/Preparation.cs), named by the conversation's id,
and records that it is its own. The list then puts the conversation under the assistant. A project named without its
folder is refused.

Work in a folder of the person's is ordinary work with no repository. Its empty room is still taken, because the room holds the
lease that restarts and hand-overs go by, and only the room goes back. The runtime accepts that lease outside its managed copies
from Work alone, and never for a reader. An agent that opens work cannot name a folder for it.

One folder has one writer at a time. A task for a folder in use says which conversation has it.

## Not done

- A project and a folder inside it cannot be chosen together. The folder is then a folder on its own.
- Parts handed out from work in a folder start in empty rooms with the files they are given.
- The dialog opens where the system last left it, not at the place chosen now.
