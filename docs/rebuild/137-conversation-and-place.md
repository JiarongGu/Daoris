# 137. A conversation and its place

The person asking two projects for help can keep reading while both work. Their question, each
answer and the material that comes back belong together whether anyone has a repository or not.
See [the purpose](../purpose.md) and [following work across projects](136-following-work.md).

## From the list to the answer

The list already groups conversations by project and room. Its counts now use those same rows
and filters. A question takes the place of a generic waiting label. The assistant entry brings
its own group into view. A running mark can stand beside the title without a second line.

A conversation keeps its speaker while the agent delegates. The line for the part stays in
place as it comes back. Its details open there, a failure stays visible, and earlier progress
and replies can fold into the account of how the final answer came about. The [answer and its
files](115-what-a-reply-hands-over.md) use the task and the session that produced the result.
The view derives this pair from existing events. Nothing depends on matching answer text, room
name or arrival order. A jump to the source paints the highlight behind the text.

The reply box can put one icon beside a short question. A longer draft or a choice of scope gets
the wider arrangement. The line under it and the environment panel share one description of the
place. A room shows its project, a private conversation folder has a readable name, and the full
path remains available to inspect and copy. A branch appears only when known. The model and
effort stay beside the context gauge.

## Where changes happen

The [platform](37-platform.md) already delivers a change, a request to look again or an end.
The [map](33-map.md) already listens for branch movement. A Windows directory, including one
edited through a Windows drive mounted in Linux, uses the Windows watch. A network share uses
the same watch and depends on the server reporting changes.

Windows accepted a read through the distribution's network path and then ended its watch with
an incorrect-function error. The Windows implementation resolves the owner of that path and
uses the existing [WSL program launcher](102-execution.md) there. Python 3 calls Linux inotify
and is needed only for this source of events. The listener watches a directory before reading
its children and confirms readiness before the caller can write. A moved-in tree calls for a
fresh look under its new name. A kernel overflow rebuilds the watch and reports a rescan.
Closing the input releases the listener. There is no timer that walks the tree.

The listener stays alive while the folder is watched. A reconnect can start the distribution
again. For files on a Windows drive use the Windows path. A mount inside a distribution that
receives changes from another system cannot report those changes through Linux alone.

## Evidence

On Windows, edits from Linux on a mounted drive, edits in a distribution's own home and edits
on a remote SMB share reached the platform. The network runs used a drive letter and the share
name. With a queue of four, a burst of 32 files in a subfolder produced a root rescan on the
share and in the distribution. A further write in the subfolder was reported after that rescan.

Two successive external commits reached the map in each location without a refresh request.
Windows Git refused ownership of both the Linux directory and the remote share in the default
environment. Those two commit runs supplied an isolated Git profile naming only the generated
repository. File notifications worked independently. [The follow-up run](138-chosen-folders-and-conversations.md)
repeated the refresh without that profile. The desktop names the exact checkout for the process in
[its existing Git environment](../decisions/D41.md).

Two tasks in the same room returned the same words across a host restart. The view kept their
identities separate. In the browser both the conversation and task shelf led back to the right
part for each answer and file. The host exercise used a test provider.
