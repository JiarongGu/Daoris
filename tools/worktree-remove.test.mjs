/**
 * A worktree removed without reaching through its links:
 *
 *   node --test tools/worktree-remove.test.mjs
 *
 * Each worktree holds a junction (a directory symlink off Windows) to a scratch folder that stands for the main
 * checkout's `node_modules`.
 */
import assert from 'node:assert/strict';
import { existsSync, lstatSync, mkdirSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { commit, git, repository as fixture, withSubmodule } from './fixture.mjs';
import { removeWorktree } from './worktree-remove.mjs';
import { prepare } from './worktree-setup.mjs';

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

test('a dangling link is removed', () => {
  const { repo, tree, shared } = fixture();
  const gone = join(tree, '..', 'gone');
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
  const result = removeWorktree(repo, tree, { force: true, removeLink: () => { throw new Error('held'); } });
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
  assert.ok(!git(repo, 'worktree', 'list').includes(tree.replaceAll('\\', '/')));
});

test('a worktree with changes is kept unless forced, and a path that is none of the repository\'s worktrees, the main checkout among them, is refused naming those there are', () => {
  const { repo, tree, shared } = fixture();
  const stray = removeWorktree(repo, join(repo, 'side'));   // a branch's name where a worktree's path belongs
  assert.ok(!stray.ok && stray.why.replaceAll('\\', '/').includes(tree.replaceAll('\\', '/')), stray.why);
  link(shared, join(repo, 'node_modules'));
  const main = removeWorktree(tree, repo);   // `--repo <a worktree>`: the main checkout is still none of its worktrees, and nothing under it is touched
  assert.ok(!main.ok && lstatSync(join(repo, 'node_modules')).isSymbolicLink() && existsSync(join(repo, 'tracked.txt')), main.why);
  writeFileSync(join(tree, 'tracked.txt'), 'changed\n');
  link(shared, join(tree, 'node_modules'));
  const refused = removeWorktree(repo, tree);
  assert.match(refused.why, /tracked\.txt/);
  git(repo, 'worktree', 'lock', '--reason', 'in use', tree);
  assert.match(removeWorktree(repo, tree, { force: true }).why, /it is locked: in use/);
  git(repo, 'worktree', 'unlock', tree);
  assert.ok(!refused.ok && lstatSync(join(tree, 'node_modules')).isSymbolicLink(), 'one that is kept keeps its links');
  const forced = removeWorktree(repo, tree, { force: true });
  assert.deepEqual([forced.ok, existsSync(tree)], [true, false], forced.why);
});

test('a worktree with another one inside it is kept, forced or not, until that one is gone', () => {
  const { repo, tree } = fixture({ 'tracked.txt': 'kept\n', '.gitignore': '_fixtures/\n' });
  const inner = join(tree, '_fixtures', 'inner');
  git(repo, 'worktree', 'add', '-q', '-b', 'inner', inner);
  for (const force of [false, true]) assert.match(removeWorktree(repo, tree, { force }).why, /_fixtures.inner/);
  assert.ok(existsSync(join(inner, 'tracked.txt')));
  for (const path of [inner, tree]) assert.equal(removeWorktree(repo, path).ok, true);
});

test('a worktree with a submodule is removed whole, unless something in the submodule was changed or is nowhere else', () => {
  const { repo, tree } = withSubmodule();
  prepare(tree);
  const sub = join(tree, 'refs', 'x'), theirs = join(sub, 'theirs.txt'), loose = join(sub, 'loose.txt');
  const pin = git(sub, 'rev-parse', 'HEAD').trim();
  const kept = why => {
    const result = removeWorktree(repo, tree);
    assert.match(result.why, why);
    assert.ok(!result.ok && existsSync(theirs));
  };
  writeFileSync(theirs, 'changed');
  kept(/refs\/x/);
  git(sub, 'stash', '-q');
  kept(/refs\/x refs\/stash/);
  git(sub, 'stash', 'drop', '-q');
  git(sub, 'config', 'status.showUntrackedFiles', 'no');   // as a machine's own settings may say
  writeFileSync(loose, 'new');
  kept(/refs\/x/);
  rmSync(loose);
  git(sub, 'checkout', '-q', '-b', 'mine');
  commit(sub, 'on a branch');
  git(sub, 'checkout', '-q', '--detach', pin);
  kept(/refs\/x mine/);
  git(sub, 'branch', '-q', '-D', 'mine');
  commit(sub, 'pinned and nowhere else');
  commit(tree, 'pin it');
  kept(/refs\/x HEAD/);
  git(sub, 'checkout', '-q', '--detach', pin);
  commit(tree, 'pin what it was');
  const removed = removeWorktree(repo, tree);
  assert.deepEqual([removed.ok, existsSync(tree), existsSync(join(repo, '.git', 'worktrees'))], [true, false, false], removed.why);
  assert.equal(git(repo, 'status', '--porcelain'), '');
  assert.ok(existsSync(join(repo, 'refs', 'x', 'theirs.txt')));
});
