#!/usr/bin/env node
/**
 * Sets a builder's worktree up to build and test the rebuild: the dependencies installed, the solution restored.
 *
 *   node tools/worktree-setup.mjs [--plan] [--build]
 *
 * - **Dependencies.** The root `node_modules` is installed with `npm ci` where it is missing. A `node_modules` that is a link
 *   is refused: git and an install follow a link and empty what it names.
 * - **Private names.** `local/sensitive-patterns.txt` is copied from the main checkout as a file, never linked; a `local/` that is a
 *   link is refused.
 * - **Restore.** `dotnet restore Daoris.Rebuild.slnx`; `--build` also builds it.
 *
 * `--plan` says what would run and runs nothing. Every step has a timeout. Exit codes: 0 done, 1 a step failed or a refusal.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, lstatSync, mkdirSync, realpathSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { isMain } from './fsx.mjs';

const STEP_TIMEOUT_MS = 600_000;

/** The commands the setup runs for a tree: an install where `node_modules` is missing, then the restore and, with `build`, the build. */
export function setupCommands(tree, { build = false } = {}) {
  const modules = join(tree, 'node_modules');
  if (existsSync(modules) && lstatSync(modules).isSymbolicLink()) {
    throw new Error('node_modules is a link: remove the link (as a link, never its contents) and run the setup again');
  }
  const commands = [];
  if (!existsSync(modules)) commands.push({ label: 'install', command: 'npm ci --no-audit --no-fund' });
  commands.push({ label: 'restore', command: 'dotnet restore Daoris.Rebuild.slnx' });
  if (build) commands.push({ label: 'build', command: 'dotnet build Daoris.Rebuild.slnx -nodeReuse:false' });
  return commands;
}

/** The main checkout is no builder's worktree: the setup is for a tree beside it. */
export function refuseHome(home, tree) {
  if (resolve(home) === resolve(tree)) throw new Error('this is the main checkout: the setup is for a builder\'s worktree, run from inside it');
}

/** The main checkout of the repository a tree belongs to: the folder of the git folder every worktree shares. */
export function homeOf(tree) {
  const common = spawnSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: tree, encoding: 'utf8', windowsHide: true, timeout: 60_000 });
  if (common.status !== 0) throw new Error(`git could not name the main checkout: ${String(common.stderr).trim()}`);
  return realpathSync(dirname(common.stdout.trim()));
}

/** The one local file the checks read: the private-names pattern list, copied as a file from the main checkout (never linked). */
export const PATTERNS_FILE = 'local/sensitive-patterns.txt';

export function copyPatterns(home, tree) {
  const from = join(home, PATTERNS_FILE);
  const to = join(tree, PATTERNS_FILE);
  if (existsSync(join(tree, 'local')) && lstatSync(join(tree, 'local')).isSymbolicLink()) {
    throw new Error('local is a link: remove the link (as a link, never its contents) and run the setup again');
  }
  if (!existsSync(from)) return `${PATTERNS_FILE} is not in the main checkout: the private-names check will say so`;
  mkdirSync(dirname(to), { recursive: true });
  copyFileSync(from, to);
  return `copied ${PATTERNS_FILE}`;
}

function main(argv) {
  const tree = realpathSync(process.cwd());
  const home = homeOf(tree);
  refuseHome(home, tree);
  const commands = setupCommands(tree, { build: argv.includes('--build') });
  if (!argv.includes('--plan')) console.log(copyPatterns(home, tree));
  for (const each of commands) {
    console.log(`${each.label}: ${each.command}`);
    if (argv.includes('--plan')) continue;
    const ran = spawnSync(each.command, { cwd: tree, shell: true, stdio: 'inherit', windowsHide: true, timeout: STEP_TIMEOUT_MS });
    if (ran.error || ran.status !== 0) {
      console.error(`worktree-setup: ${each.label} failed (${ran.error?.message ?? `exit ${ran.status}`})`);
      return 1;
    }
  }
  if (!argv.includes('--plan')) console.log('worktree-setup: done');
  return 0;
}

if (isMain(import.meta.url)) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(`worktree-setup: ${error.message}`);
    process.exitCode = 1;
  }
}
