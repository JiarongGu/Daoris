// Runs before anything from refs/ is loaded: their code reads these the moment it loads.
import { Console } from 'node:console'
import { mkdirSync } from 'node:fs'
import { isAbsolute, join } from 'node:path'
import { parseArgs } from 'node:util'

const { values } = parseArgs({ options: { data: { type: 'string' } } })
if (!values.data || !isAbsolute(values.data)) throw new Error('daoris-host --data <absolute folder>')

/** Everything the host keeps, and everything the agents it starts put in a temporary folder. */
export const DATA = values.data
export const STATE = join(DATA, 'state')
const TEMP = join(DATA, 'temp')
for (const folder of [STATE, TEMP]) mkdirSync(folder, { recursive: true })
Object.assign(process.env, { TEMP, TMP: TEMP, TMPDIR: TEMP })
// What an Orca that is installed says to the programs it starts is not meant for the one in here.
for (const name of Object.keys(process.env)) if (/^ORCA_/i.test(name)) delete process.env[name]
// Its Codex code finds the data folder here; unset, it is the installed Orca's.
process.env.ORCA_USER_DATA_PATH = STATE

// Standard output carries the protocol, so nothing may print there.
globalThis.console = new Console(process.stderr, process.stderr)
