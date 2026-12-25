// The two repositories this package reads, and where each one's third-party versions are written down.
import { globSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { notAsPinned } from './restore.ts'

export const ROOT = join(import.meta.dirname, '..', '..', '..')

export type RepoName = 'orca' | 'deepseek-harness'
export type Repo = {
  name: RepoName
  /** The checkout, a git submodule. */
  dir: string
  /** Ours: which third-party packages its code needs, at its versions. */
  deps: string
  /** Its workspace packages, whose names its sources import. */
  members: readonly string[]
}

const repo = (name: RepoName, members: readonly string[]): Repo => ({
  name,
  dir: join(ROOT, 'refs', name),
  deps: join(ROOT, 'packages', 'refs', 'deps', name),
  members
})

export const REPOS: readonly Repo[] = [
  repo('orca', ['src/packages/*']),
  repo('deepseek-harness', ['vendor/*', 'vendor/im/*', 'packages/*/*', 'native/system'])
]

type Manifest = Record<'dependencies' | 'devDependencies' | 'optionalDependencies', Record<string, string> | undefined> & {
  name: string
}

export const readManifest = (dir: string): Manifest => JSON.parse(readFileSync(join(dir, 'package.json'), 'utf8'))

/** Its workspace packages by name. */
export function workspaceMembers({ dir, members }: Repo): Map<string, string> {
  const files = globSync(members.map((glob) => `${glob}/package.json`), { cwd: dir })
  return new Map(files.map((file) => join(dir, file, '..')).map((member) => [readManifest(member).name, member]))
}

/** Every version range the repository asks for, by package; several when its own packages disagree. */
export function wantedVersions(repo: Repo): Map<string, Set<string>> {
  const wanted = new Map<string, Set<string>>()
  for (const dir of [repo.dir, ...workspaceMembers(repo).values()]) {
    const { dependencies, devDependencies, optionalDependencies } = readManifest(dir)
    for (const [name, range] of Object.entries({ ...devDependencies, ...optionalDependencies, ...dependencies })) {
      wanted.set(name, (wanted.get(name) ?? new Set()).add(range))
    }
  }
  return wanted
}

/** Our list against its ranges: one line per package that no longer agrees. */
function versionMismatches(repo: Repo): string[] {
  const wanted = wantedVersions(repo)
  return Object.entries(readManifest(repo.deps).dependencies ?? {}).flatMap(([name, ours]) => {
    const theirs = wanted.get(name)
    if (!theirs) return [`${repo.name}: ${name} is ${ours} here, and it no longer uses it`]
    return theirs.has(ours) ? [] : [`${repo.name}: ${name} is ${ours} here, it asks for ${[...theirs].join(' or ')}`]
  })
}

/** Says what to run, or what to change, when the two repositories cannot be used as they stand. */
export function assertReady(): void {
  const away = notAsPinned(ROOT)
  if (away.length) throw new Error(`${away.join('\n')}\nBring both repositories to their pinned commits first: npm run refs`)
  const versions = REPOS.flatMap(versionMismatches)
  if (versions.length) throw new Error(`packages/refs/deps does not follow refs/:\n${versions.join('\n')}`)
}
