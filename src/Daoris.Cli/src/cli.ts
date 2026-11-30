import { basename, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { readText } from './platform/fsx.ts';
import { DaorisError, type ExitCode } from './platform/errors.ts';
import type { CliCommand } from './platform/types.ts';
import { commandAnalyze } from './doctrine/analyze.ts';
import { commandCheck } from './doctrine/drift.ts';
import { commandInit, commandStatus } from './doctrine/commands.ts';
import { commandSync } from './doctrine/materialize.ts';
import { commandUpstream } from './doctrine/upstream.ts';
import { commandReconcile } from './doctrine/reconcile.ts';
import { commandDoctor } from './doctrine/twins.ts';

/** The package's folder, found from this module's own URL: its `src/` or its built `dist/` sits directly under it. */
const here = dirname(fileURLToPath(import.meta.url));
export const packageRoot = ['src', 'dist'].includes(basename(here)) ? dirname(here) : here;

/** The doctrine commands, in the order `daoris --help` prints them: the one table, every row offline. */
const COMMANDS: readonly CliCommand[] = [
  { name: 'analyze', run: commandAnalyze, usage: 'what adopting would do here: collisions, duplicates, budget; writes nothing, --json for an agent' },
  { name: 'init', run: commandInit, usage: 'write daoris.json (core only) and a .gitattributes if none; names the packs available' },
  { name: 'sync', run: commandSync, usage: "materialize the manifest's packs, write daoris.lock; --force overwrites drifted files, --dry-run prints the plan" },
  { name: 'check', run: commandCheck, usage: 'drift, staleness, index freshness (offline); exit 1 on a failure, the core budget is reported, never enforced' },
  { name: 'upstream', run: commandUpstream, usage: '<file> | --all: propose a locally-edited canonical file to the canon' },
  { name: 'status', run: commandStatus, usage: 'packs, drift, local files and any pending canon update; --json for an agent' },
  { name: 'reconcile', run: commandReconcile, usage: "a brief of every difference from the canon, for this repository's session to adopt, keep or propose upstream" },
  { name: 'doctor', run: commandDoctor, usage: 'report local documents that look like canonical ones under a different name (advisory)' },
];

const USAGE = [
  'daoris <command> [options]',
  '',
  ...COMMANDS.map((command) => `  ${command.name.padEnd(10)} ${command.usage}`),
  '',
  '  Every command is offline. --help, --version',
].join('\n');

export function runCli(argv: string[], cwd: string, write: (line: string) => void = console.log): ExitCode | Promise<ExitCode> {
  try {
    const command = argv[0];
    if (command === undefined) {
      write(USAGE);
      return 2;
    }
    if (argv.includes('--help')) {
      write(USAGE);
      return 0;
    }
    if (command === '--version') {
      write(JSON.parse(readText(join(packageRoot, 'package.json'))).version as string);
      return 0;
    }
    // By the table's own verbs: an object lookup would answer for `toString` and run it.
    const handler = COMMANDS.find((entry) => entry.name === command)?.run;
    if (!handler) throw new DaorisError(`\`${command}\` is no daoris command; \`daoris --help\` names each.`);

    const result = handler({ root: cwd, argv: argv.slice(1), write, packageRoot });
    // A rejected promise escapes a `try`: report an async command's failure the same way.
    return result instanceof Promise ? result.catch(report) : result;
  } catch (error) {
    return report(error);
  }

  function report(error: unknown): ExitCode {
    write(`daoris: ${error instanceof Error ? error.message : String(error)}`);
    // Exit 1 is policy (drift, stale); anything nobody anticipated is a tool error, 2, never a stack trace.
    return error instanceof DaorisError ? error.exitCode : 2;
  }
}
