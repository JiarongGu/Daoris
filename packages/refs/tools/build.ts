// How a Daoris program is bundled when it uses refs/: their sources, their aliases, their third-party versions.
import { build, type Plugin } from 'esbuild'
import { copyFileSync, mkdirSync, writeFileSync } from 'node:fs'
import { createRequire, isBuiltin } from 'node:module'
import { join, sep } from 'node:path'
import { pathToFileURL } from 'node:url'
import { stageProcessAddon } from './native.ts'
import { REPOS, readManifest, versionMismatches, wantedVersions, workspaceMembers, type Repo } from './repos.ts'

const [orca] = REPOS as [Repo, Repo]

/** Orca's own server build: its options, plugins and worker entries, taken as they are. */
type OrcaRecipe = {
  ORCAD_CHILD_ENTRY_POINTS: Record<string, string>
  ORCAD_COMMONJS_MODULE_OPTIONS: { banner: { js: string }; define: Record<string, string> }
  ORCAD_BUNDLE_PLUGINS: Plugin[]
  orcadChildOutputFilename(entry: string): string
}
const recipe: OrcaRecipe = await import(
  pathToFileURL(join(orca.dir, 'config/scripts/orcad-distribution/server-bundle/orcad-entry-build.mjs')).href
)

/** The workers Orca's code starts on the way we use it, by the names its recipe gives them. */
const WORKERS = ['journalSql', 'journalSqlReader', 'agentIdentityWorker', 'workerThreadChildProcess']
/** Native addons: loaded from node_modules when something asks for them, never bundled. */
const NATIVE = new Set(['node-pty', '@parcel/watcher', 'koffi', '@vscode/windows-process-tree'])
/** Packages that only send data out. The build has none of them; loading one says so. */
const LEFT_OUT = new Set(['posthog-node'])

/** A package may resolve its own name, so its members resolve from their own folder, by their own exports. */
const RESOLVED = Symbol('resolved')

/** `missing` collects the third-party packages their code asks for and our lists do not have. */
function refs(missing: Set<string>): Plugin {
  const members = new Map(REPOS.map((repo) => [repo, workspaceMembers(repo)]))
  return {
    name: 'refs',
    setup(bundle) {
      // Aliases a repository declares for itself (Orca's `#shared/*`, their tsconfig paths) esbuild already reads.
      bundle.onResolve({ filter: /^[@a-z]/i }, async (args) => {
        const { path, kind, importer } = args
        if (kind === 'entry-point' || args.pluginData === RESOLVED || isBuiltin(path) || /^[a-z]:/i.test(path)) return
        const name = path.split('/', path.startsWith('@') ? 2 : 1).join('/')

        const home = REPOS.flatMap((repo) => members.get(repo)!.get(name) ?? [])[0]
        if (home) return bundle.resolve(path, { kind, resolveDir: home, pluginData: RESOLVED })

        const repo = REPOS.find(({ dir }) => importer.startsWith(dir + sep))
        if (!repo) return
        if (LEFT_OUT.has(name)) return { path: name, namespace: 'left-out' }
        if (NATIVE.has(name)) return { path, external: true }
        if (!readManifest(repo.deps).dependencies?.[name]) {
          const wanted = [...(wantedVersions(repo).get(name) ?? ['no version'])].join(' or ')
          missing.add(`${repo.name}: its code uses ${name} (${wanted}), which packages/refs/deps/${repo.name} does not list`)
          return { path, external: true }
        }
        return bundle.resolve(path, { kind, resolveDir: repo.deps, pluginData: RESOLVED })
      })
      bundle.onLoad({ filter: /.*/, namespace: 'left-out' }, ({ path }) => ({
        contents: `throw new Error('Daoris is built without ${path}')`
      }))
    }
  }
}

/** The UMD build of jsonc-parser cannot be bundled. Orca's recipe says the same, for its own node_modules. */
const jsoncParser: Plugin = {
  name: 'jsonc-parser',
  setup(bundle) {
    const file = createRequire(join(orca.deps, 'package.json')).resolve('jsonc-parser/package.json')
    bundle.onResolve({ filter: /^jsonc-parser$/ }, () => ({ path: join(file, '..', 'lib', 'esm', 'main.js') }))
  }
}

export type Built = { files: number; bytes: number; packages: string[] }

/** Bundles `entry` and the workers it needs into `outdir`, with both licences beside them. */
export async function buildWithRefs({ entry, outdir }: { entry: string; outdir: string }): Promise<Built> {
  mkdirSync(join(outdir, 'licenses'), { recursive: true })
  const workers = WORKERS.map((name) => {
    const file = recipe.ORCAD_CHILD_ENTRY_POINTS[name]
    if (!file) throw new Error(`Orca's build no longer has the worker "${name}"`)
    return { in: join(orca.dir, file), out: recipe.orcadChildOutputFilename(file).replace(/\.js$/, '') }
  })
  const missing = new Set<string>()
  const { metafile } = await build({
    ...recipe.ORCAD_COMMONJS_MODULE_OPTIONS,
    entryPoints: [{ in: entry, out: 'main' }, ...workers],
    outdir,
    bundle: true,
    platform: 'node',
    target: 'node26',
    format: 'cjs',
    conditions: ['orca-source'],
    define: { ...recipe.ORCAD_COMMONJS_MODULE_OPTIONS.define, 'process.env.NODE_ENV': '"production"' },
    plugins: [refs(missing), jsoncParser, ...recipe.ORCAD_BUNDLE_PLUGINS],
    legalComments: 'eof',
    metafile: true,
    logLevel: 'error'
  })
  const problems = [...REPOS.flatMap(versionMismatches), ...missing]
  if (problems.length) throw new Error(`third-party packages do not follow refs/:\n  ${problems.join('\n  ')}`)
  // The bundle is CommonJS, as Orca builds its own server; the packages around it are not.
  writeFileSync(join(outdir, 'package.json'), `${JSON.stringify({ private: true, type: 'commonjs' })}\n`)
  for (const { name, dir } of REPOS) copyFileSync(join(dir, 'LICENSE'), join(outdir, 'licenses', `${name}.txt`))
  await stageProcessAddon(outdir)

  const inputs = Object.keys(metafile.inputs)
  return {
    files: inputs.length,
    bytes: Object.values(metafile.outputs).reduce((sum, { bytes }) => sum + bytes, 0),
    packages: [...new Set(inputs.flatMap((file) => /.*node_modules\/((?:@[^/]+\/)?[^/]+)/.exec(file)?.[1] ?? []))].sort()
  }
}
