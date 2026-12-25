// One host serves a folder, and whatever a host starts ends with it, even when it is ended without warning.
import { acquireOrcadInstanceLock, assignHostProcessToKillOnCloseJobWithNative } from '@daoris/refs/orca'

export class FolderInUse extends Error {}

/** Takes the folder for this process and says how to give it back. A folder whose host is gone is taken over. */
export function holdFolder(data: string, onLost: () => void): () => void {
  // On Windows, programs an agent starts outlive both the agent and the host unless they are in a job of the host's.
  assignHostProcessToKillOnCloseJobWithNative(() => null)
  try {
    const lock = acquireOrcadInstanceLock(data, {
      version: () => 'daoris',
      // The folder is the person's; who may read it stays as they set it.
      enforcePrivateDataRoot: false,
      onExclusivityLost: onLost
    })
    return () => lock.release()
  } catch (error) {
    if ((error as { code?: string }).code !== 'orcad_instance_lock_held') throw error
    throw new FolderInUse(`another Daoris host is using this folder. ${(error as Error).message}`)
  }
}
