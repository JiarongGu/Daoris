import { buildWithRefs } from '@daoris/refs/build'
import { join } from 'node:path'

const started = performance.now()
const { files, bytes, packages } = await buildWithRefs({
  entry: join(import.meta.dirname, 'src', 'main.ts'),
  outdir: join(import.meta.dirname, 'dist')
}).catch((error) => {
  console.error(error.message)
  process.exit(1)
})
const seconds = ((performance.now() - started) / 1000).toFixed(1)
console.log(`${files} source files and ${packages.length} third-party packages, ${(bytes / 1e6).toFixed(1)} MB, ${seconds} s`)
