#!/usr/bin/env node
/**
 * Sets a builder's worktree up to build and test the rebuild: the dependencies installed, the solution restored.
 *
 *   node tools/worktree-setup.mjs [--plan] [--build]
 *
 * - **Dependencies.** The page's `node_modules` (`src/Daoris.Page`; the root has no dependencies) is installed with `npm ci` where missing. A root `node_modules` that is a link
 *   is refused: git and an install follow a link and empty what it names.
 * - **Carried files.** The files the repository declares under `copies.carry` in `daoris.json` (the private-names list) are
 *   copied from the main checkout as files, by the rule the product's copies keep: inside the repository, through no link, ignored and
 *   untracked in the tree.
 * - **Restore.** `dotnet restore Daoris.Rebuild.slnx`; `--build` also builds it.
 *
 * `--plan` says what would run and runs nothing. Every step has a timeout. Exit codes: 0 done, 1 a step failed or a refusal.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, lstatSync, mkdirSync, readFileSync, realpathSync } from 'node:fs';
import { dirname, isAbsolute, join, relative, resolve } from 'node:path';

const STEP_TIMEOUT_MS = 600_000;

/** The commands the setup runs for a tree: the page's install where its `node_modules` is missing, then the restore and, with `build`, the build. */
export function setupCommands(tree, { build = false } = {}) {
  // The refusal stays on the root `node_modules`, where it always stood: a link there into another checkout is what a removal or install would empty.
  // The page's own folder is not refused: a link there was accepted before and is left as it is.
  const root = join(tree, 'node_modules');
  if (existsSync(root) && lstatSync(root).isSymbolicLink()) {
    throw new Error('node_modules is a link: remove the link (as a link, never its contents) and run the setup again');
  }
  const modules = join(tree, 'src', 'Daoris.Page', 'node_modules');
  const commands = [];
  if (!existsSync(modules)) commands.push({ label: 'install the page', command: 'npm ci --no-audit --no-fund --prefix src/Daoris.Page' });
  commands.push({ label: 'restore', command: 'dotnet restore Daoris.Rebuild.slnx' });
  if (build) commands.push({ label: 'build', command: 'dotnet build Daoris.Rebuild.slnx --disable-build-servers' });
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

/** The files every copy carries though git does not keep them: `copies.carry` in the main checkout's `daoris.json`. */
export function carriedFiles(home) {
  const path = join(home, 'daoris.json');
  if (!existsSync(path)) return [];
  let carry;
  try { carry = JSON.parse(readFileSync(path, 'utf8')).copies?.carry; } catch { return []; }
  return Array.isArray(carry) ? carry.filter((p) => typeof p === 'string') : [];
}

const git = (tree, args) => spawnSync('git', args, { cwd: tree, timeout: 60_000, windowsHide: true, stdio: 'ignore' }).status === 0;

/** Whether a link (a junction is one to node) stands anywhere on the path from the root to the file. */
function throughLink(root, path) {
  let at = root;
  for (const part of path.split('/')) {
    at = join(at, part);
    if (!existsSync(at)) return false;
    if (lstatSync(at).isSymbolicLink()) return true;
  }
  return false;
}

/** Copies each carried file from the main checkout into the tree, by the rule the product's copies keep (`docs/rebuild/49-layer-5.md`):
 * inside the repository, through no link on either side, ignored and untracked in the tree, so a carried file is never a change. */
export function copyCarried(home, tree) {
  const said = [];
  for (const declared of carriedFiles(home)) {
    const path = relative(home, resolve(home, declared)).replaceAll('\\', '/');
    if (path === '..' || path.startsWith('../') || isAbsolute(path)) { said.push(`${declared}: outside the repository, not carried`); continue; }
    if (!existsSync(join(home, path))) { said.push(`${path} is not in the main checkout: a check that needs it will say so`); continue; }
    if (throughLink(home, path) || throughLink(tree, path)) { said.push(`${path}: a link on its way, not carried`); continue; }
    if (!git(tree, ['check-ignore', '-q', '--no-index', path]) || git(tree, ['ls-files', '--error-unmatch', path])) { said.push(`${path}: not ignored, or tracked, in this tree; not carried`); continue; }
    mkdirSync(dirname(join(tree, path)), { recursive: true });
    copyFileSync(join(home, path), join(tree, path));
    said.push(`carried ${path}`);
  }
  return said.join('\n') || 'nothing to carry';
}

function main(argv) {
  const tree = realpathSync(process.cwd());
  const home = homeOf(tree);
  refuseHome(home, tree);
  const commands = setupCommands(tree, { build: argv.includes('--build') });
  if (!argv.includes('--plan')) console.log(copyCarried(home, tree));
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

if (import.meta.main) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(`worktree-setup: ${error.message}`);
    process.exitCode = 1;
  }
}
