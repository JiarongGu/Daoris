/**
 * A worktree removed without reaching through its links. Git (and a recursive delete) follows a Windows junction
 * a builder made to the main checkout's `node_modules`, and empties the target. So what would be lost
 * is looked for before anything is touched; then each link under the worktree is removed as a link, never followed; one
 * that cannot be removed stops the removal before git touches anything; and after git, the main checkout is checked for
 * tracked files that were not deleted before.
 *
 *   node tools/worktree-remove.mjs <worktree> [--force] [--repo <main checkout>]
 *
 * Exit 0 removed, 1 kept (the reason is printed), 2 tool error. Every removal of a worktree in this repository
 * goes through `removeWorktree`.
 */
import { existsSync, lstatSync, readdirSync, readFileSync, readlinkSync, rmdirSync, unlinkSync } from 'node:fs';
import { dirname, isAbsolute, join, relative, resolve, sep } from 'node:path';
import { spawnSync } from 'node:child_process';
import { submodules } from '../packages/refs/tools/restore.ts';

/** The links under `root`, found without following any and without entering `.git`. */
export function findLinks(root) {
  const found = [];
  const walk = (folder) => {
    let entries;
    try {
      entries = readdirSync(folder, { withFileTypes: true });
    } catch {
      return;
    }
    for (const entry of entries) {
      if (entry.name === '.git') continue;
      const path = join(folder, entry.name);
      let stat;
      try {
        stat = lstatSync(path);
      } catch {
        continue;
      }
      if (stat.isSymbolicLink()) found.push(path);
      else if (stat.isDirectory()) walk(path);
    }
  };
  walk(root);
  return found;
}

/** Removes the link itself: `unlink` takes a file link or a junction's reparse point; `rmdir` (never recursive) the rest. */
function removeLinkOnly(path) {
  try {
    unlinkSync(path);
  } catch (error) {
    if (!['EISDIR', 'EPERM', 'ENOTDIR', 'EACCES'].includes(error?.code)) throw error;
    rmdirSync(path);
  }
}

const samePath = (a, b) => (process.platform === 'win32' ? resolve(a).toLowerCase() === resolve(b).toLowerCase() : resolve(a) === resolve(b));

const entriesOf =(path) => {
  try {
    return readdirSync(path).length;
  } catch {
    return null;
  }
};

function targetOf(path) {
  try {
    const target = readlinkSync(path);
    return isAbsolute(target) ? target : resolve(dirname(path), target);
  } catch {
    return null;
  }
}

const longPath = (path) => (process.platform === 'win32' && !path.startsWith('\\\\?\\') ? `\\\\?\\${resolve(path)}` : path);

/** Removes what is left of `path` without following a link: each link as a link, each folder after its entries. */
function sweep(path) {
  const stat = lstatSyncSafe(path);
  if (!stat) return;
  if (stat.isSymbolicLink()) return removeLinkOnly(path);
  if (!stat.isDirectory()) return unlinkSync(path);
  for (const name of readdirSync(path)) sweep(join(path, name));
  rmdirSync(path);
}

function git(cwd, args) {
  // The second for a submodule, which git looks at for itself and by the machine's own settings.
  args = ['-c', 'core.longpaths=true', '-c', 'status.showUntrackedFiles=all', ...args];
  const run = spawnSync('git', args, { windowsHide: true, cwd, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  return { status: run.status, out: (run.stdout ?? '').trimEnd(), err: (run.stderr ?? run.error?.message ?? '').trim() };
}

const deletedIn = (repo) => new Set(git(repo, ['ls-files', '--deleted']).out.split('\n').filter(Boolean));

const some = (files) => `${files.slice(0, 10).join(', ')}${files.length > 10 ? ` and ${files.length - 10} more` : ''}`;

/** What would be lost with the worktree at `path`: files changed or not in git, in it and in its submodules. What a link leads to is not. */
function changesIn(path, links) {
  const status = git(path, ['status', '--porcelain', '-z', '--no-renames', '--untracked-files=all', '--ignore-submodules=none']);
  if (status.status !== 0) return [`git could not say (${status.err})`];
  const files = status.out.split('\0').filter(Boolean).map((line) => line.slice(3));
  return files.filter((file) => !links.some((link) => `${join(path, file)}${sep}`.startsWith(`${link}${sep}`)));
}

/** What only the submodules of the worktree at `tree` have, which goes with them: a commit on a branch, in the stash or checked out that they did not fetch. */
function onlyHere(tree) {
  return submodules(tree).flatMap((path) => {
    const dir = join(tree, path);
    if (!existsSync(join(dir, '.git'))) return [];
    const log = git(dir, ['log', '--format=%H %S', 'HEAD', '--branches', '--glob=refs/stas[h]', '--not', '--remotes']);
    if (log.status !== 0) return [`${path} (git could not say: ${log.err})`];
    // A commit fetched without its history is listed here, and one made here never is.
    const list = resolve(dir, git(dir, ['rev-parse', '--git-path', 'shallow']).out);
    const fetched = new Set(existsSync(list) ? readFileSync(list, 'utf8').split('\n') : []);
    const found = new Map();
    for (const [commit, from] of log.out.split('\n').filter(Boolean).map((line) => line.split(' '))) if (!fetched.has(commit) && !found.has(from)) found.set(from, commit);
    return [...found].map(([from, commit]) => `${path} ${from} ${commit.slice(0, 10)}`);
  });
}

/**
 * Removes the worktree at `path` of the repository at `repo`. One with something to lose is kept as it was, links and all,
 * unless `force`; one that is locked, or has another worktree inside it, always.
 * `removeLink` and `afterRemove` are seams for tests; `seen` hands the deleted-files list on to the next removal. Returns `{ ok, why, links }`.
 */
export function removeWorktree(repo, path, { force = false, removeLink = removeLinkOnly, afterRemove = () => {}, seen = {} } = {}) {
  const links = [];
  // Porcelain lists the main checkout first, whichever of the repository's checkouts `repo` names: it is never one to remove.
  const trees = git(repo, ['worktree', 'list', '--porcelain']).out.split('\n\n').slice(1).map((entry) => entry.split('\n').map((line) => line.replace(/^worktree /, '')));
  const tree = trees.find(([at]) => samePath(at, path));
  if (!tree) return { ok: false, links, why: `${path} is none of this repository's worktrees: ${trees.map(([at]) => at).join(', ') || 'it has none'}` };
  const locked = tree.find((line) => /^locked\b/.test(line));
  if (locked) return { ok: false, links, why: `it is ${locked.replace(' ', ': ')}` };
  const inside = trees.map(([at]) => at).filter((at) => existsSync(at) && !samePath(at, path) && !/^\.\.|^\w:/.test(relative(path, at)));
  if (inside.length) return { ok: false, links, why: `another worktree is inside it, to be removed first: ${inside.join(', ')}` };
  if (lstatSyncSafe(path)) {
    const present = findLinks(path);
    const changed = force ? [] : changesIn(path, present);
    if (changed.length) return { ok: false, links, why: `it has changes: ${some(changed)}; --force removes them with it` };
    const own = force ? [] : onlyHere(path);
    if (own.length) return { ok: false, links, why: `these commits are nowhere else: ${some(own)}; push them, or --force removes them with it` };
    for (const link of present) {
      const target = targetOf(link);
      const before = target ? entriesOf(target) : null;
      try {
        removeLink(link);
      } catch (error) {
        return { ok: false, links, why: `link ${link} could not be removed (${error?.code ?? error?.message}); nothing was removed` };
      }
      const after = target ? entriesOf(target) : null;
      if (before !== after) {
        return { ok: false, links, why: `removing link ${link} changed its target (${before} entries, then ${after}); nothing more was removed` };
      }
      links.push(link);
    }
  }
  const deletedBefore = seen.deleted ?? deletedIn(repo);
  // Forced, since git refuses any worktree with a submodule, and the changes were looked for above.
  const run = git(repo, ['worktree', 'remove', '--force', path]);
  // Git can drop the registration yet leave the folder where a delete failed; what it left goes by the link-safe walk.
  const registered = run.status === 0 && !lstatSyncSafe(path)
    ? false
    : git(repo, ['worktree', 'list', '--porcelain']).out.split('\n').some((line) => samePath(line.replace(/^worktree /, ''), path));
  let leftover = '';
  if (!registered && lstatSyncSafe(path)) {
    const longRoot = longPath(path);
    try {
      for (const link of findLinks(longRoot)) removeLink(link);
      sweep(longRoot);
    } catch (error) {
      leftover = `what git left of ${path} could not be removed (${error?.code ?? error?.message})`;
    }
  }
  afterRemove();
  const deletedNow = deletedIn(repo);
  seen.deleted = deletedNow;
  const lost = [...deletedNow].filter((file) => !deletedBefore.has(file));
  if (lost.length) {
    return { ok: false, links, why: `the main checkout lost tracked files: ${some(lost)}; restore them with git checkout` };
  }
  if (leftover) return { ok: false, links, why: leftover };
  if (run.status !== 0 && (registered || lstatSyncSafe(path))) return { ok: false, links, why: run.err || run.out || 'git refused to remove the worktree' };
  return { ok: true, links, why: '' };
}

function lstatSyncSafe(path) {
  try {
    return lstatSync(path);
  } catch {
    return null;
  }
}

function main(argv) {
  const args = [...argv];
  const take = (flag) => {
    const at = args.indexOf(flag);
    if (at < 0) return null;
    const [, value] = args.splice(at, 2);
    return value ?? null;
  };
  const force = args.includes('--force');
  const given = take('--repo');
  const rest = args.filter((arg) => arg !== '--force');
  if (rest.length !== 1) {
    console.error('usage: node tools/worktree-remove.mjs <worktree> [--force] [--repo <main checkout>]');
    return 2;
  }
  const path = resolve(rest[0]);
  let repo = given ? resolve(given) : null;
  if (!repo) {
    const common = git(existsSync(path) ? path : process.cwd(), ['rev-parse', '--path-format=absolute', '--git-common-dir']);
    if (common.status !== 0) {
      console.error(`could not find the main checkout: ${common.err}`);
      return 2;
    }
    repo = dirname(common.out);
  }
  const result = removeWorktree(repo, path, { force });
  if (!result.ok) {
    console.error(`kept ${path}: ${result.why}`);
    return 1;
  }
  console.log(`removed ${path}${result.links.length ? ` (${result.links.length} link${result.links.length === 1 ? '' : 's'} removed as links)` : ''}`);
  return 0;
}

if (import.meta.main) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(error?.message ?? error);
    process.exitCode = 2;
  }
}
