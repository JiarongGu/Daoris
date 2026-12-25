// npm run refs                                    bring both repositories back at their pinned commits, and check them
// npm run refs -- --borrow <folder>               the same, taking objects from full clones in <folder>/<name>
// npm run refs -- use <orca|deepseek-harness> <commit>    move one pin, take over its versions, build and test
import { spawnSync } from 'node:child_process'
import { existsSync, writeFileSync } from 'node:fs'
import { join, relative } from 'node:path'
import { REPOS, ROOT, readManifest, versionMismatches, wantedVersions, type Repo } from './repos.ts'

function run(program: string, args: string[], cwd = ROOT): void {
  const { status, error } = spawnSync(program, args, { cwd, stdio: 'inherit' })
  if (error || status !== 0) throw new Error(`${program} ${args.join(' ')} failed${error ? `: ${error.message}` : ` (${status})`}`)
}

function read(args: string[], cwd = ROOT): string {
  const { status, stdout, stderr } = spawnSync('git', args, { cwd, encoding: 'utf8' })
  if (status !== 0) throw new Error(`git ${args.join(' ')} failed: ${stderr}`)
  return stdout.trim()
}

const path = (repo: Repo) => relative(ROOT, repo.dir).replaceAll('\\', '/')
/** The commit this repository pins, from its own index. */
const pinned = (repo: Repo) => read(['ls-files', '--stage', path(repo)]).split(/\s+/)[1]
// Some of their paths pass 260 characters. Set in the submodule, so nothing else on the machine changes.
const LONG_PATHS = ['-c', 'core.longpaths=true']

function restore(borrow: string | undefined): void {
  for (const repo of REPOS) {
    const full = borrow && join(borrow, repo.name)
    const reference = full && existsSync(full) ? ['--reference', full] : []
    run('git', [...LONG_PATHS, 'submodule', 'update', '--init', '--depth', '1', ...reference, path(repo)])
    run('git', ['config', 'core.longpaths', 'true'], repo.dir)
  }
  const problems = REPOS.flatMap((repo) => {
    const at = read(['rev-parse', 'HEAD'], repo.dir)
    console.log(`${repo.name} ${at}`)
    return [
      ...(at === pinned(repo) ? [] : [`${repo.name} is at ${at}, pinned at ${pinned(repo)}`]),
      ...(read(['status', '--porcelain'], repo.dir) ? [`${repo.name} has local changes; it is read, never edited`] : []),
      ...versionMismatches(repo)
    ]
  })
  if (problems.length) throw new Error(problems.join('\n'))
}

function use(name: string | undefined, commit: string | undefined): void {
  const repo = REPOS.find((candidate) => candidate.name === name)
  if (!repo || !/^[0-9a-f]{40}$/.test(commit ?? '')) throw new Error('use <orca|deepseek-harness> <full commit>')
  // A borrowed clone may hold it already.
  if (spawnSync('git', ['cat-file', '-e', `${commit}^{tree}`], { cwd: repo.dir }).status !== 0) {
    run('git', ['fetch', '--depth', '1', 'origin', commit!], repo.dir)
  }
  run('git', ['checkout', '--quiet', '--detach', commit!], repo.dir)
  run('git', ['add', path(repo)])
  took('the repository is there')

  const manifest = readManifest(repo.deps)
  const wanted = wantedVersions(repo)
  for (const [dependency, ours] of Object.entries(manifest.dependencies ?? {})) {
    const theirs = wanted.get(dependency)
    // Gone, or its own packages disagree: the build names it and a person chooses.
    if (!theirs || theirs.has(ours) || theirs.size > 1) continue
    manifest.dependencies![dependency] = [...theirs][0]!
    console.log(`${dependency} ${ours} -> ${manifest.dependencies![dependency]}`)
  }
  writeFileSync(join(repo.deps, 'package.json'), `${JSON.stringify(manifest, null, 2)}\n`)

  const npm = process.env.npm_execpath
  if (!npm) throw new Error('run this through npm: npm run refs -- use ...')
  run(process.execPath, [npm, 'install', '--ignore-scripts', '--no-audit', '--no-fund'])
  took('its third-party packages are installed')
  run(process.execPath, [npm, 'run', 'check', '-w', '@daoris/host'])
  took('the host is built and its tests pass')
}

const took = (what: string) => console.log(`${what}, ${Math.round(performance.now() / 1000)} s`)

const args = process.argv.slice(2)
try {
  if (args[0] === 'use') use(args[1], args[2])
  else restore(args[0] === '--borrow' ? args[1] : undefined)
} catch (error) {
  console.error(error instanceof Error ? error.message : error)
  process.exitCode = 1
}
