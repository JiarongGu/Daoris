// npm run refs                                    bring both repositories to their pinned commits, and check them
// npm run refs -- check                           only check them
// npm run refs -- use <orca|deepseek-harness> <commit>    move one pin, take over its versions, build and test
import { spawnSync } from 'node:child_process'
import { writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { assertReady, REPOS, ROOT, readManifest, wantedVersions } from './repos.ts'
import { fetchCommit, git, restore } from './restore.ts'

const npm = (...args: string[]) => {
  const cli = process.env.npm_execpath
  if (!cli) throw new Error('run this through npm: npm run refs -- use ...')
  const { status } = spawnSync(process.execPath, [cli, ...args], { cwd: ROOT, stdio: 'inherit' })
  if (status !== 0) throw new Error(`npm ${args.join(' ')} failed (${status})`)
}

function use(name: string | undefined, commit: string | undefined): void {
  const repo = REPOS.find((candidate) => candidate.name === name)
  if (!repo || !commit || !/^[0-9a-f]{40}$/.test(commit)) throw new Error('use <orca|deepseek-harness> <full commit>')
  const path = `refs/${repo.name}`
  fetchCommit(ROOT, path, commit)
  git(repo.dir, 'checkout', '--quiet', '--detach', commit)
  git(ROOT, 'add', path)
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

  npm('install', '--no-audit', '--no-fund')
  took('its third-party packages are installed')
  npm('test', '-w', '@daoris/host')
  took('the host is built and its tests pass')
}

const took = (what: string) => console.log(`${what}, ${Math.round(performance.now() / 1000)} s`)

const [command, ...args] = process.argv.slice(2)
try {
  if (command === 'use') use(args[0], args[1])
  else {
    if (command !== 'check') restore(ROOT)
    assertReady()
    for (const { name, dir } of REPOS) console.log(`${name} ${git(dir, 'rev-parse', 'HEAD')}`)
  }
} catch (error) {
  console.error(error instanceof Error ? error.message : error)
  process.exitCode = 1
}
