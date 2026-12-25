// The submodules of a checkout, each at the commit it pins. Nothing outside Node is needed, so this runs before an install.
import { spawnSync } from 'node:child_process'
import { existsSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { pathToFileURL } from 'node:url'

export function git(cwd: string, ...args: string[]): string {
  // Some of their paths pass 260 characters, and there are tens of thousands of files to write: with a writer for each core
  // that takes a third of the time. Said to one command, never kept on the machine.
  const all = ['-c', 'core.longpaths=true', '-c', 'checkout.workers=0', ...args]
  const { status, stdout, stderr } = spawnSync('git', all, { cwd, encoding: 'utf8', windowsHide: true, maxBuffer: 2 ** 28 })
  if (status !== 0) throw new Error(`git ${args.join(' ')} failed: ${stderr.trim()}`)
  return stdout.trim()
}

/** Git leaves an empty folder where a submodule has not been brought in. */
const isThere = (dir: string) => existsSync(join(dir, '.git'))
/** A commit is only of use with its files, which a copy without history may lack for any but its own. */
const holds = (dir: string, commit: string) =>
  isThere(dir) && spawnSync('git', ['cat-file', '-e', `${commit}^{tree}`], { cwd: dir, windowsHide: true }).status === 0
/** The commit a checkout pins, from its own index. */
const pinned = (root: string, path: string) => git(root, 'ls-files', '--stage', path).split(/\s+/)[1]!

/** The paths of a checkout's submodules. */
export function submodules(root: string): string[] {
  if (!existsSync(join(root, '.gitmodules'))) return []
  return git(root, 'config', '--file', '.gitmodules', '--get-regexp', '\\.path$').split('\n').map((line) => line.split(' ')[1]!)
}

/** What keeps the submodules from being used as they stand. */
export function notAsPinned(root: string): string[] {
  return submodules(root).flatMap((path) => {
    const dir = join(root, path)
    if (!isThere(dir)) return `${path} is not here`
    const at = git(dir, 'rev-parse', 'HEAD')
    if (at !== pinned(root, path)) return `${path} is at ${at}, and pinned at ${pinned(root, path)}`
    return git(dir, 'status', '--porcelain') ? `${path} has changes of its own; it is read, never edited` : []
  })
}

/** Gets `commit` into the submodule at `path`: from another copy on this machine that has it, or else by download. */
export function fetchCommit(root: string, path: string, commit: string): void {
  const dir = join(root, path)
  if (holds(dir, commit)) return
  const main = dirname(git(root, 'rev-parse', '--path-format=absolute', '--git-common-dir'))
  // The main checkout's own, or a full clone kept beside its other private files.
  const copy = [join(main, path), join(main, 'local', path)].find((other) => holds(other, commit))
  if (isThere(dir)) {
    git(dir, 'fetch', '--quiet', '--depth', '1', copy ? pathToFileURL(copy).href : 'origin', commit)
  } else if (copy) {
    const from = ['-c', 'protocol.file.allow=always', '-c', `submodule.${path}.url=${pathToFileURL(copy).href}`]
    git(root, ...from, 'submodule', '--quiet', 'update', '--init', '--depth', '1', path)
    git(root, 'submodule', '--quiet', 'sync', path)
  }
}

/** Brings every submodule to its pinned commit. */
export function restore(root: string): void {
  for (const path of submodules(root)) {
    fetchCommit(root, path, pinned(root, path))
    git(root, 'submodule', '--quiet', 'update', '--init', '--depth', '1', path)
    git(join(root, path), 'config', 'core.longpaths', 'true')
  }
}
