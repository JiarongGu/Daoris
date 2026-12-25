// The one native addon Orca's code cannot run without on Windows: it proves when a process started, so a
// process is never mistaken for another that later got its number. Orca patches the published package and
// compiles it; this does the same with Orca's patch, Orca's steps and Orca's check of the result.
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync } from 'node:fs'
import { createRequire } from 'node:module'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { REPOS, ROOT } from './repos.ts'

const orca = REPOS[0]!
const PACKAGE = '@vscode/windows-process-tree'
/** Built once for each version of the patch, and kept. */
const CACHE = join(ROOT, '_fixtures', 'refs-native')

type OrcaSteps = {
  WINDOWS_PROCESS_TREE_PATCH_PATH: string
  stageWindowsProcessTreeNodeAddonApiHeaders(packageDir: string, resolveFromDir: string): string
  nodeGypRebuildInvocation(arch: string, packageDir: string, nodeGyp: string): { args: string[]; cwd: string }
  windowsProcessTreeAddonDefect(addon: string, arch: string): string | null
}

/** Puts the addon, as a package of its own name, into `outdir`/node_modules. Elsewhere than Windows, nothing. */
export async function stageProcessAddon(outdir: string): Promise<void> {
  if (process.platform !== 'win32') return
  const steps: OrcaSteps = await import(
    pathToFileURL(join(orca.dir, 'config/scripts/native-build/windows/windows-process-tree-gyp-rebuild.mjs')).href
  )
  const patch = steps.WINDOWS_PROCESS_TREE_PATCH_PATH
  const key = createHash('sha256').update(readFileSync(patch)).digest('hex').slice(0, 12)
  const built = join(CACHE, `${key}-${process.arch}`)
  const addon = join(built, 'build', 'Release', 'windows_process_tree.node')

  if (steps.windowsProcessTreeAddonDefect(addon, process.arch) !== null) {
    const require = createRequire(join(orca.deps, 'package.json'))
    const published = join(require.resolve(`${PACKAGE}/package.json`), '..')
    rmSync(built, { recursive: true, force: true })
    mkdirSync(built, { recursive: true })
    // Without the published binary, which is the unpatched one.
    cpSync(published, built, { recursive: true, filter: (path) => path !== join(published, 'build') })
    // The way Orca applies it: git must not find a repository here, or it silently skips every file.
    run('git', ['-c', 'core.autocrlf=input', 'apply', patch], built, { GIT_DIR: join(built, '.no-git') })
    steps.stageWindowsProcessTreeNodeAddonApiHeaders(built, published)
    const nodeGyp = join(require.resolve('node-gyp/package.json'), '..', 'bin', 'node-gyp.js')
    const { args, cwd } = steps.nodeGypRebuildInvocation(process.arch, built, nodeGyp)
    run(process.execPath, [...args, `--devdir=${join(CACHE, 'node-gyp')}`], cwd)
    const defect = steps.windowsProcessTreeAddonDefect(addon, process.arch)
    if (defect) throw new Error(`${PACKAGE}: ${defect}`)
  }

  const staged = join(outdir, 'node_modules', PACKAGE)
  mkdirSync(join(staged, 'build', 'Release'), { recursive: true })
  for (const file of ['package.json', 'LICENSE', 'lib', join('build', 'Release', 'windows_process_tree.node')]) {
    if (existsSync(join(built, file))) cpSync(join(built, file), join(staged, file), { recursive: true })
  }
}

function run(program: string, args: string[], cwd: string, more: Record<string, string> = {}): void {
  // The compiler's temporary files stay beside the rest, off the system drive.
  const temp = join(CACHE, 'temp')
  mkdirSync(temp, { recursive: true })
  const env = { ...process.env, TEMP: temp, TMP: temp, ...more }
  const { status, stdout, stderr, error } = spawnSync(program, args, { cwd, encoding: 'utf8', env })
  if (status !== 0) throw new Error(`${program} ${args.join(' ')} failed\n${error ?? ''}${stdout}${stderr}`)
}
