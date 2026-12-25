import assert from 'node:assert/strict';
import { existsSync, readFileSync, rmSync, symlinkSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { git, repository, withSubmodule, write } from './fixture.mjs';
import { LIST, prepare } from './worktree-setup.mjs';

test('the private-name list comes along into a worktree, and its absence is said', () => {
  const { repo, tree } = repository();
  assert.match(prepare(tree), /not in the main checkout/);
  write(repo, { [LIST]: 'private' });
  assert.match(prepare(tree), /^carried/);
  assert.equal(readFileSync(join(tree, LIST), 'utf8'), 'private');
});

test('the main checkout is refused, and so is a tree whose packages or private folder are a link into another one', () => {
  const { repo, tree, shared } = repository();
  assert.throws(() => prepare(repo), /main checkout/);
  for (const name of ['node_modules', 'local']) {
    const { tree } = repository();
    symlinkSync(shared, join(tree, name), 'junction');
    assert.throws(() => prepare(tree), new RegExp(`${name} is a link`));
  }
  assert.ok(existsSync(join(shared, 'a.txt')) && !existsSync(join(tree, 'local')));
});

test('a submodule comes from the copy on this machine, at the commit the worktree pins, and still names where it is from', () => {
  const { repo, tree, theirs } = withSubmodule();
  const url = git(join(repo, 'refs', 'x'), 'remote', 'get-url', 'origin');
  rmSync(theirs, { recursive: true });   // nowhere to download it from
  prepare(tree);
  assert.equal(readFileSync(join(tree, 'refs', 'x', 'theirs.txt'), 'utf8'), 'theirs');
  assert.equal(git(join(tree, 'refs', 'x'), 'remote', 'get-url', 'origin'), url);
  assert.equal(git(tree, 'status', '--porcelain') + git(repo, 'status', '--porcelain'), '');
});

test('a submodule the main checkout has at another commit is downloaded, and the main checkout keeps its own', t => {
  const { repo, tree, first } = withSubmodule();
  process.env.GIT_ALLOW_PROTOCOL = 'file';   // here it is downloaded from a folder, which git allows no submodule by itself
  t.after(() => delete process.env.GIT_ALLOW_PROTOCOL);
  git(tree, 'update-index', '--cacheinfo', `160000,${first},refs/x`);
  prepare(tree);
  assert.equal(git(join(tree, 'refs', 'x'), 'rev-parse', 'HEAD').trim(), first);
  assert.equal(git(repo, 'status', '--porcelain'), '');
});
