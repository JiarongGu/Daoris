// Going back to before a turn: the conversation, and with it the files if the person wants. Orca saves the files before each
// turn and puts them back. What it does not do is say beforehand which ones that would change, theirs among them. So the
// workspace is saved once more as it is now, in the same way, and the two are compared.
import {
  captureGitCheckpoint,
  checkpointScopeRefPrefix,
  listPopulatedSubmodules,
  rewindCheckpointStorage,
  runCheckpointGit,
  type ConversationHost
} from '@daoris/refs/orca'
import { relative } from 'node:path'

export type FileChange = { path: string; change: 'overwritten' | 'deleted' | 'brought back' }
const CHANGES: Record<string, FileChange['change']> = { A: 'brought back', D: 'deleted' }

export type Preview =
  | { canRestoreFiles: false; reason: string }
  /** `seen` stands for the files as they are now. Going back wants it, and is refused when they have changed since. */
  | { canRestoreFiles: true; files: FileChange[]; seen: string }

/** What putting back the files from before the turn that `itemId` opened would change. */
export async function previewRewind(host: ConversationHost, sessionId: string, itemId: string): Promise<Preview> {
  const available = await host.checkRewindCheckpoint(sessionId, itemId)
  if (!available.canRestoreFiles) return available
  const point = await rewindCheckpointStorage(host.deps.journalDatabase).read({ kind: 'lookup', sessionId, itemId })
  if (!point) return { canRestoreFiles: false, reason: 'no-checkpoint' }
  const { cwd, wslDistro, checkpointRef } = point
  // Among the conversation's own points, so that it goes when they do.
  const now = `${checkpointScopeRefPrefix(sessionId)}now`
  await captureGitCheckpoint({ cwd, wslDistro }, now)

  const files: FileChange[] = []
  const seen: string[] = []
  for (const repository of [cwd, ...(await listPopulatedSubmodules({ cwd, wslDistro }))]) {
    const git = async (...args: string[]) => (await runCheckpointGit({ cwd: repository, wslDistro }, args)).stdout
    seen.push((await git('rev-parse', `${now}^{tree}`)).trim())
    // The workspace may be a folder inside a repository. Orca puts back only what is in it.
    const told = (await git('diff-tree', '-r', '--relative', '--no-renames', '--name-status', '-z', now, checkpointRef)).split('\0')
    const inside = relative(cwd, repository).replaceAll('\\', '/')
    for (let at = 0; at + 1 < told.length; at += 2) {
      files.push({ path: inside ? `${inside}/${told[at + 1]}` : told[at + 1]!, change: CHANGES[told[at]!] ?? 'overwritten' })
    }
  }
  return { canRestoreFiles: true, files, seen: seen.join() }
}
