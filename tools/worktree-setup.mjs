#!/usr/bin/env node
/**
 * Sets a builder's worktree up to build and test the rebuild: the dependencies installed, the solution restored. A worktree in use again keeps
 * what it holds: only what its lock or its projects changed since is brought up to date.
 *
 *   node tools/worktree-setup.mjs [--plan] [--build]
 *
 * - **Dependencies.** The page's `node_modules` (`src/Daoris.Page`; the root has no dependencies) is installed with `npm ci` where missing. One that holds what the page's lock
 *   names is left alone, and one that does not is brought to it in place. A root `node_modules` that is a link is refused: git and an install follow a link and empty what it names.
 * - **Carried files.** The files the repository declares under `copies.carry` in `daoris.json` (the private-names list) are
 *   copied from the main checkout as files, by the rule the product's copies keep: inside the repository, through no link, ignored and
 *   untracked in the tree.
 * - **Restore.** `dotnet restore Daoris.Rebuild.slnx`, unless this setup restored these very projects here before; `--build` also builds it.
 *
 * `--plan` says what would run and runs nothing. Every step has a timeout. Exit codes: 0 done, 1 a step failed or a refusal.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, lstatSync, mkdirSync, readFileSync, realpathSync, writeFileSync } from 'node:fs';
import { dirname, isAbsolute, join, relative, resolve } from 'node:path';
import { contentHash, hash } from './receipt.ts';

const STEP_TIMEOUT_MS = 600_000;
const slnx = 'Daoris.Rebuild.slnx';

/** Whether the page's packages are the ones its lock names: npm keeps a lock of what it installed. A package for another system is in the page's own lock alone. */
function installed(page) {
  const packages = (path) => ({ ...JSON.parse(readFileSync(join(page, path), 'utf8')).packages, '': undefined });
  try {
    const wanted = packages('package-lock.json'), held = packages('node_modules/.package-lock.json');
    return Object.keys({ ...wanted, ...held }).every((name) => {
      const target = wanted[name], present = held[name];
      // Local packages have no version on the link itself. Copies of a tree can keep npm's lock and lose the link.
      if (target?.link) return present?.link && realpathSync(join(page, name)) === realpathSync(resolve(page, target.resolved));
      return target?.version === present?.version || (target?.optional && !present);
    });
  } catch { return false; }
}

/** What a restore of this tree answers for: where it stands, its solution, its projects and the shared files they are read with. None where git lists none. */
function restoreKey(tree) {
  const listed = spawnSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard', '--', '*.slnx', '*.csproj', '*.props', '*.targets', '*global.json', ':(icase)*nuget.config'],
    { cwd: tree, encoding: 'utf8', timeout: 60_000, windowsHide: true });
  const files = (listed.stdout ?? '').split('\0').filter((path) => path && existsSync(join(tree, path)));
  return listed.status === 0 && files.length ? hash(tree, ...files.map((path) => `${path} ${contentHash(join(tree, path))}`)) : null;
}

/** Whether every project of the solution still holds what a restore leaves in it. A package missing from the machine's cache is the build's own restore to fetch. */
const holdsRestore = (tree) => [...readFileSync(join(tree, slnx), 'utf8').matchAll(/<Project\s+Path="([^"]+)"/g)]
  .every(([, path]) => existsSync(join(tree, dirname(path), 'obj', 'project.assets.json')));

/** The commands a tree still needs: the page's install where its packages are missing or not its lock's, the restore where its projects changed since
 * the last one and, with `build`, the build. `done` keeps what a command that succeeded proved. */
export function setupCommands(tree, { build = false } = {}) {
  // The refusal stays on the root `node_modules`, where it always stood: a link there into another checkout is what a removal or install would empty.
  // The page's own folder is not refused: a link there was accepted before and is left as it is.
  const root = join(tree, 'node_modules');
  if (existsSync(root) && lstatSync(root).isSymbolicLink()) {
    throw new Error('node_modules is a link: remove the link (as a link, never its contents) and run the setup again');
  }
  const page = join(tree, 'src', 'Daoris.Page'), modules = join(page, 'node_modules');
  const commands = [];
  if (!existsSync(modules)) commands.push({ label: 'install the page', command: 'npm ci --no-audit --no-fund --prefix src/Daoris.Page' });
  // `npm ci` would empty the folder first. This keeps every package the lock still names, and writes neither the lock nor package.json.
  else if (!lstatSync(modules).isSymbolicLink() && !installed(page)) commands.push({ label: 'update the page', command: 'npm install --no-save --no-audit --no-fund --prefix src/Daoris.Page' });
  const key = restoreKey(tree), stamp = join(tree, 'obj', 'restored');
  if (!key || !existsSync(stamp) || readFileSync(stamp, 'utf8') !== key || !holdsRestore(tree))
    commands.push({ label: 'restore', command: `dotnet restore ${slnx}`, done() { if (key) { mkdirSync(dirname(stamp), { recursive: true }); writeFileSync(stamp, key); } } });
  if (build) commands.push({ label: 'build', command: `dotnet build ${slnx} --disable-build-servers` });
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

const ignored = (tree, path) => spawnSync('git', ['check-ignore', '-q', path], { cwd: tree, timeout: 60_000, windowsHide: true, stdio: 'ignore' }).status === 0;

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
    // Git does not call a file ignored that it tracks.
    if (!ignored(tree, path)) { said.push(`${path}: not ignored, or tracked, in this tree; not carried`); continue; }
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
  if (!commands.length) console.log('the page\'s packages and the restore are up to date');
  for (const each of commands) {
    console.log(`${each.label}: ${each.command}`);
    if (argv.includes('--plan')) continue;
    const ran = spawnSync(each.command, { cwd: tree, shell: true, stdio: 'inherit', windowsHide: true, timeout: STEP_TIMEOUT_MS });
    if (ran.error || ran.status !== 0) {
      console.error(`worktree-setup: ${each.label} failed (${ran.error?.message ?? `exit ${ran.status}`})`);
      return 1;
    }
    each.done?.();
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
