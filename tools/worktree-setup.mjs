#!/usr/bin/env node
/**
 * Sets up a worktree made with `git worktree add`, run from inside it: brings the private-name list along, which git
 * does not carry, and installs the packages.
 *
 *   node tools/worktree-setup.mjs
 *
 * A folder that is a link into another checkout is refused: git and an install follow it and empty what it names.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, lstatSync, mkdirSync, realpathSync } from 'node:fs';
import { dirname, join } from 'node:path';

export const LIST = 'local/sensitive-patterns.txt';

/** The main checkout a tree belongs to: the folder of the git folder every worktree shares. */
function homeOf(tree) {
  const common = spawnSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: tree, encoding: 'utf8', windowsHide: true });
  if (common.status !== 0) throw new Error(`git could not name the main checkout: ${String(common.stderr).trim()}`);
  return realpathSync.native(dirname(common.stdout.trim()));
}

/** All but the install. Says what became of the list. */
export function prepare(tree) {
  const home = homeOf(tree);
  if (home === realpathSync.native(tree)) throw new Error('this is the main checkout: `npm ci` is all it needs');
  for (const name of ['node_modules', 'local'])
    if (lstatSync(join(tree, name), { throwIfNoEntry: false })?.isSymbolicLink())
      throw new Error(`${name} is a link: remove the link (as a link, never its contents) and run the setup again`);
  if (!existsSync(join(home, LIST))) return `${LIST} is not in the main checkout: npm run check will say so`;
  mkdirSync(join(tree, dirname(LIST)), { recursive: true });
  copyFileSync(join(home, LIST), join(tree, LIST));
  return `carried ${LIST}`;
}

if (import.meta.main) {
  try {
    console.log(prepare(process.cwd()));
    process.exitCode = spawnSync('npm ci --no-audit --no-fund', { shell: true, stdio: 'inherit', windowsHide: true }).status ?? 1;
  } catch (error) {
    console.error(`worktree-setup: ${error.message}`);
    process.exitCode = 1;
  }
}
