// The two native addons Orca's code cannot do without on Windows, compiled here once for each version of their sources.
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync } from 'node:fs'
import { createRequire } from 'node:module'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { REPOS, ROOT } from './repos.ts'

const orca = REPOS[0]!
const require = createRequire(join(orca.deps, 'package.json'))
const PROCESSES = '@vscode/windows-process-tree'
/** Built once, and kept. */
const CACHE = join(ROOT, '_fixtures', 'refs-native')

/** Puts both where Orca's code looks for them in `outdir`. Elsewhere than on Windows, nothing. */
export async function stageNativeAddons(outdir: string): Promise<void> {
  if (process.platform !== 'win32') return
  await stageProcessAddon(outdir)
  stageSecurityAddon(outdir)
}

type OrcaSteps = {
  WINDOWS_PROCESS_TREE_PATCH_PATH: string
  stageWindowsProcessTreeNodeAddonApiHeaders(packageDir: string, resolveFromDir: string): string
  nodeGypRebuildInvocation(arch: string, packageDir: string, nodeGyp: string): { args: string[]; cwd: string }
  windowsProcessTreeAddonDefect(addon: string, arch: string): string | null
}

/**
 * It proves when a process started, so a process is never mistaken for another that later got its number. Orca patches the
 * published package and compiles it; this does the same with Orca's patch, Orca's steps and Orca's check of the result.
 */
async function stageProcessAddon(outdir: string): Promise<void> {
  const steps: OrcaSteps = await import(
    pathToFileURL(join(orca.dir, 'config/scripts/native-build/windows/windows-process-tree-gyp-rebuild.mjs')).href
  )
  const patch = steps.WINDOWS_PROCESS_TREE_PATCH_PATH
  const built = join(CACHE, `${keyOf([patch])}-${process.arch}`)
  const addon = join(built, 'build', 'Release', 'windows_process_tree.node')

  if (steps.windowsProcessTreeAddonDefect(addon, process.arch) !== null) {
    const published = join(require.resolve(`${PROCESSES}/package.json`), '..')
    rmSync(built, { recursive: true, force: true })
    mkdirSync(built, { recursive: true })
    // Without the published binary, which is the unpatched one.
    cpSync(published, built, { recursive: true, filter: (path) => path !== join(published, 'build') })
    // The way Orca applies it: git must not find a repository here, or it silently skips every file.
    run('git', ['-c', 'core.autocrlf=input', 'apply', patch], built, { GIT_DIR: join(built, '.no-git') })
    steps.stageWindowsProcessTreeNodeAddonApiHeaders(built, published)
    compile(steps.nodeGypRebuildInvocation(process.arch, built, nodeGyp()))
    const defect = steps.windowsProcessTreeAddonDefect(addon, process.arch)
    if (defect) throw new Error(`${PROCESSES}: ${defect}`)
  }

  const staged = join(outdir, 'node_modules', PROCESSES)
  mkdirSync(join(staged, 'build', 'Release'), { recursive: true })
  for (const file of ['package.json', 'LICENSE', 'lib', join('build', 'Release', 'windows_process_tree.node')]) {
    if (existsSync(join(built, file))) cpSync(join(built, file), join(staged, file), { recursive: true })
  }
}

/**
 * It says where a drive letter leads. Orca puts no files back in a folder before it knows that. Its own script for this
 * compiles inside its repository, which is not ours to write in.
 */
function stageSecurityAddon(outdir: string): void {
  const source = join(orca.dir, 'native', 'windows-security')
  const files = ['binding.gyp', ...readdirSync(join(source, 'src')).map((file) => join('src', file))]
  const built = join(CACHE, `${keyOf(files.map((file) => join(source, file)))}-${process.arch}`)
  const addon = join(built, 'build', 'Release', 'orca_windows_security.node')
  if (!existsSync(addon)) {
    rmSync(built, { recursive: true, force: true })
    for (const file of files) cpSync(join(source, file), join(built, file))
    const headers = createRequire(require.resolve(`${PROCESSES}/package.json`)).resolve('node-addon-api/package.json')
    compile({ args: [nodeGyp(), 'rebuild', `--arch=${process.arch}`], cwd: built }, { NODE_PATH: join(headers, '..', '..') })
  }
  cpSync(addon, join(outdir, 'windows-security.node'))
}

const nodeGyp = () => join(require.resolve('node-gyp/package.json'), '..', 'bin', 'node-gyp.js')

function keyOf(files: string[]): string {
  const hash = createHash('sha256')
  for (const file of files) hash.update(readFileSync(file))
  return hash.digest('hex').slice(0, 12)
}

function compile({ args, cwd }: { args: string[]; cwd: string }, more?: Record<string, string>): void {
  run(process.execPath, [...args, `--devdir=${join(CACHE, 'node-gyp')}`], cwd, more)
}

function run(program: string, args: string[], cwd: string, more: Record<string, string> = {}): void {
  // The compiler's temporary files stay beside the rest, off the system drive.
  const temp = join(CACHE, 'temp')
  mkdirSync(temp, { recursive: true })
  const env = { ...process.env, TEMP: temp, TMP: temp, ...more }
  const { status, stdout, stderr, error } = spawnSync(program, args, { cwd, encoding: 'utf8', env })
  if (status !== 0) throw new Error(`${program} ${args.join(' ')} failed\n${error ?? ''}${stdout}${stderr}`)
}
