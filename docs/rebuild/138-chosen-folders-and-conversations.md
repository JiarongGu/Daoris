# 138. A chosen folder and a conversation that stays in place

One person may ask an agent for a reply, give the work to a team or send a part to another
project. The place, the person doing the work and the reply should stay identifiable through
each change. [The purpose](../purpose.md) also covers a conversation with no folder at all.

## A checkout another system owns

[The watch](137-conversation-and-place.md) delivered a change from a share but Windows Git
refused to read the branch. A mapped drive also exposed two names for the same checkout.
Copies already owns the Git calls that read the map, inspect changes and make worktrees. It now
uses the resolved name from the platform both for Git's ownership check and when matching a
new worktree to its registration. The lease keeps the spelling chosen by the person.

The choice applies to the exact folder, including a local folder, for the lifetime of the
programs doing this work. Choosing a subfolder does not choose the enclosing repository.
The same account may own a folder on one machine and appear as a different owner on another.
An allowlist of network path spellings would miss a local checkout whose Git directory is on
a share. No wildcard, global setting or repository setting is needed.

- Copies tells Git the working folder on the command line. During creation it also names the
  new checkout for its checkout hook. The built-in local delivery names the receiving Git
  directory separately because the receiving process starts with its own settings.
- Setup, checks, custom delivery commands and programs in a session may start Git themselves.
  They get an additional Git configuration entry in their environment, after the entries
  already there. The host supplies the folder variables to Runtime. Copies supplies the Git
  rule, using the path as the program's system sees it. The kernel and platform have no Git policy.
  A custom command that starts its own receiver is responsible for that receiver.

The starter keeps the variables it supplied with the local start result. They never enter a HAL
message back to the driver. [Codex](45-codex-driver.md) uses them when its own shell policy would
separate the count from the settings. Asking Git again would require an extra program at each open
and would mix the folder's configuration with settings already known to the caller.

An ownership check presupposes that Git can find the repository. A Windows worktree can point
to an administration directory by an absolute Windows path that Linux Git cannot follow. The
original checkout still works at the Linux execution site. Setting a fixed Git directory for the
whole session would send commands in a second repository back to the first. A private mount
tested on WSL changed what other programs in the session could do. Neither is part of this change.
For new checkouts see [how both systems find the same registration](139-wsl.md).

## Reading the work

The existing draft owns the destination and the role. The sender can choose the team or a
single agent beside Send, and see the project, room or folder below the message. Changing
the recipient preserves an explicit choice. The introduction appears on the empty desk.

The header counts participating conversations. Two sessions of one model can have different
assignments. A name that could mean either opens the participant list. This is the overview's
own list in the same column, with each assignment and a preview of its latest words. It can
open even when the person normally hides that section, leaving their preferences intact.

A delayed handoff can arrive after the next answer. It stays visible without folding that
answer into the account of work behind it. The output list counts returns, groups their
files and shows the source on a separate line where space is short. The reader keeps the
request in view. Returning restores the position in the list. Search in that column looks
in the text as well as the names. Elsewhere the conversation still owns Find.

The [context panel](126-context-beside-the-model.md) separates counts from estimates.
The reader can open more entries and see the text behind one. After compaction, the change
in size describes conversation content. It cannot tell how many tokens a provider's own
prompt and tools still occupy.

## What ran

Two external commits reached the map without an explicit refresh on a mounted Windows drive,
both Windows names of a distribution's filesystem, a mapped network drive and its share name.
On the four share paths Windows Git also read a candidate, wrote a commit in a working copy,
delivered it locally and returned the copy. An unrelated draft and the repository configuration
survived. Linux Git through the Windows execution site read and committed in the original
checkout under both distribution names and on a mounted drive with a forced owner mismatch.
With a local model stand-in, the installed Codex opened and resumed threads under six shell
policies. Git ran under five and still refused a different owner under an explicit Git exclusion.

In a desktop window a direct conversation with replies from two projects and a task with
nested parts opened their participant lists in place. The results led to the expected project
even when the same role worked in both. The narrow view kept a single readable column.
