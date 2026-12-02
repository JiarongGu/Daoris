/**
 * A worktree removed without reaching through its links:
 *
 *   node --test tools/worktree-remove.test.mjs
 *
 * Scratch repositories live in a gitignored folder of this one. Each worktree holds a junction (a directory
 * symlink off Windows) to a scratch folder that stands for the main checkout's `node_modules`.
 */
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, lstatSync, mkdirSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { removeWorktree } from './worktree-remove.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const scratch = join(here, '..', '_fixtures', 'worktree-remove-test');
rmSync(scratch, { recursive: true, force: true });
mkdirSync(scratch, { recursive: true });
after(() => rmSync(scratch, { recursive: true, force: true }));

const env = { ...process.env, GIT_CONFIG_GLOBAL: join(scratch, 'gitconfig'), GIT_CONFIG_SYSTEM: join(scratch, 'gitconfig'), GIT_CONFIG_NOSYSTEM: '1' };
for (const key of Object.keys(env)) if (/^GIT_(DIR|WORK_TREE|INDEX_FILE|COMMON_DIR)$/.test(key)) delete env[key];
writeFileSync(join(scratch, 'gitconfig'), '[user]\n\tname = t\n\temail = t@example.invalid\n[commit]\n\tgpgsign = false\n');

function git(cwd, ...args) {
  const run = spawnSync('git', args, { cwd, env, encoding: 'utf8', windowsHide: true });
  assert.equal(run.status, 0, `git ${args.join(' ')}: ${run.stderr}`);
  return run.stdout;
}

let counter = 0;
/** A repository with one tracked file and a worktree of it; `shared` is a folder with two files the worktree links to. */
function fixture() {
  const base = join(scratch, `case${++counter}`);
  const repo = join(base, 'main');
  mkdirSync(repo, { recursive: true });
  git(repo, 'init', '-q', '-b', 'main');
  writeFileSync(join(repo, 'tracked.txt'), 'kept\n');
  git(repo, 'add', '-A');
  git(repo, 'commit', '-q', '-m', 'one');
  const tree = join(base, 'tree');
  git(repo, 'worktree', 'add', '-q', '-b', 'side', tree);
  const shared = join(base, 'shared');
  mkdirSync(join(shared, 'deep'), { recursive: true });
  writeFileSync(join(shared, 'a.txt'), 'a');
  writeFileSync(join(shared, 'deep', 'b.txt'), 'b');
  return { repo, tree, shared };
}

const link = (target, path) => symlinkSync(target, path, 'junction');

test('a worktree holding a link to a folder is removed and the folder keeps every file', () => {
  const { repo, tree, shared } = fixture();
  link(shared, join(tree, 'node_modules'));
  mkdirSync(join(tree, 'web'));
  link(shared, join(tree, 'web', 'node_modules'));
  const result = removeWorktree(repo, tree);
  assert.deepEqual([result.ok, result.links.length], [true, 2], result.why);
  assert.equal(existsSync(tree), false);
  assert.deepEqual(readdirSync(shared).sort(), ['a.txt', 'deep']);
  assert.equal(existsSync(join(shared, 'deep', 'b.txt')), true);
  assert.equal(existsSync(join(repo, 'tracked.txt')), true);
});

test('a plain forced git removal follows the same link and empties the folder, which is why the helper exists', (t) => {
  const { repo, tree, shared } = fixture();
  link(shared, join(tree, 'node_modules'));
  git(repo, 'worktree', 'remove', '--force', tree);
  // Newer git removes a link as a link; where it does not, the folder is emptied. Either way the helper's result is the one asserted above.
  if (existsSync(join(shared, 'a.txt'))) t.skip('this git does not follow links');
  assert.equal(existsSync(join(shared, 'a.txt')), false);
});

test('a dangling link is removed', () => {
  const { repo, tree, shared } = fixture();
  const gone = join(scratch, `gone${counter}`);
  mkdirSync(gone);
  link(gone, join(tree, 'node_modules'));
  rmSync(gone, { recursive: true });
  const result = removeWorktree(repo, tree);
  assert.deepEqual([result.ok, existsSync(tree), existsSync(join(shared, 'a.txt'))], [true, false, true], result.why);
});

test('a link that cannot be removed stops the removal before git removes anything', () => {
  const { repo, tree, shared } = fixture();
  link(shared, join(tree, 'node_modules'));
  writeFileSync(join(tree, 'untouched.txt'), 'x');
  const result = removeWorktree(repo, tree, { removeLink: () => { throw new Error('held'); } });
  assert.equal(result.ok, false);
  assert.match(result.why, /node_modules/);
  assert.equal(existsSync(join(tree, 'untouched.txt')), true);
  assert.equal(lstatSync(join(tree, 'node_modules')).isSymbolicLink(), true);
  assert.equal(existsSync(join(shared, 'a.txt')), true);
  assert.match(git(repo, 'worktree', 'list'), /tree/);
});

test('a tracked file of the main checkout deleted by the removal is reported', () => {
  const { repo, tree } = fixture();
  const result = removeWorktree(repo, tree, { afterRemove: () => rmSync(join(repo, 'tracked.txt')) });
  assert.equal(result.ok, false);
  assert.match(result.why, /tracked\.txt/);
});

test('removals in a row read the list of deleted files once each: what the last one left is the next one\'s before', () => {
  const { repo, tree } = fixture();
  const seen = {};
  assert.equal(removeWorktree(repo, tree, { seen }).ok, true);
  assert.deepEqual([...seen.deleted], []);
  const second = join(repo, '..', 'tree2');
  git(repo, 'worktree', 'add', '-q', '-b', 'side2', second);
  rmSync(join(repo, 'tracked.txt'));
  const handed = removeWorktree(repo, second, { seen });
  assert.equal(handed.ok, false, 'the list handed on is the before: a file deleted since it is the removal\'s to report');
  assert.match(handed.why, /tracked\.txt/);
});

test('a worktree holding a path past 260 characters is removed whole, its link as a link', () => {
  const { repo, tree, shared } = fixture();
  link(shared, join(tree, 'node_modules'));
  const long = process.platform === 'win32' ? (path) => `\\\\?\\${path}` : (path) => path;
  let deep = tree;
  for (let i = 0; i < 6; i++) deep = join(deep, `segment-${i}-${'x'.repeat(50)}`);
  assert.ok(deep.length > 260);
  mkdirSync(long(deep), { recursive: true });
  writeFileSync(long(join(deep, 'leaf.txt')), 'leaf');
  const result = removeWorktree(repo, tree, { force: true });
  assert.deepEqual([result.ok, result.links.length], [true, 1], result.why);
  assert.equal(existsSync(tree), false);
  assert.deepEqual(readdirSync(shared).sort(), ['a.txt', 'deep']);
  assert.equal(existsSync(join(shared, 'deep', 'b.txt')), true);
  assert.equal(existsSync(join(repo, 'tracked.txt')), true);
  assert.doesNotMatch(git(repo, 'worktree', 'list'), /case\d+\/tree/);
});

test('a worktree with changes is kept unless forced, and a path that is none of the repository\'s worktrees, the main checkout among them, is refused naming those there are', () => {
  const { repo, tree, shared } = fixture();
  const stray = removeWorktree(repo, join(repo, 'side'));   // a branch's name where a worktree's path belongs
  assert.ok(!stray.ok && /case\d+[\\/]tree/.test(stray.why), stray.why);
  link(shared, join(repo, 'node_modules'));
  const main = removeWorktree(tree, repo);   // `--repo <a worktree>`: the main checkout is still none of its worktrees, and nothing under it is touched
  assert.ok(!main.ok && lstatSync(join(repo, 'node_modules')).isSymbolicLink() && existsSync(join(repo, 'tracked.txt')), main.why);
  writeFileSync(join(tree, 'tracked.txt'), 'changed\n');
  const refused = removeWorktree(repo, tree);
  assert.deepEqual([refused.ok, existsSync(tree)], [false, true]);
  const forced = removeWorktree(repo, tree, { force: true });
  assert.deepEqual([forced.ok, existsSync(tree)], [true, false], forced.why);
});
