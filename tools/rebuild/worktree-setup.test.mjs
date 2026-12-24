import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, readFileSync, rmSync, symlinkSync } from 'node:fs';
import { join } from 'node:path';
import { copyCarried, setupCommands } from '../worktree-setup.mjs';
import { commit, fixture, repository, write } from './fixture.ts';

const tree = () => fixture('setup');
const link = (to, at) => symlinkSync(to, at, 'junction');

test('a linked root node_modules is refused, a linked page folder is accepted and not installed over', () => {
  const root = tree();
  const shared = tree();
  link(shared, join(root, 'node_modules'));
  assert.throws(() => setupCommands(root), /link/);

  const page = tree();
  mkdirSync(join(page, 'src', 'Daoris.Page'), { recursive: true });
  link(shared, join(page, 'src', 'Daoris.Page', 'node_modules'));
  assert.deepEqual(setupCommands(page).map((c) => c.label), ['restore']);
});

test('a stale local package link needs repair even when its version and npm lock did not change', () => {
  const root = tree(), name = 'node_modules/@daoris/documents', page = 'src/Daoris.Page/';
  const resolved = '../Packages/Daoris.Documents';
  const lock = JSON.stringify({ packages: { [name]: { resolved, link: true } } });
  write(root, { [page + 'package-lock.json']: lock, [page + 'node_modules/.package-lock.json']: lock,
    'src/Packages/Daoris.Documents/package.json': '{}' });
  const due = () => setupCommands(root).some(c => c.label === 'update the page');
  assert.equal(due(), true);
  mkdirSync(join(root, page, 'node_modules/@daoris'));
  link(join(root, page, resolved), join(root, page, name));
  assert.equal(due(), false);
});

test('a tree that is set up is left alone until its lock or a project changes, and only what changed is brought up to date', async () => {
  const lock = (version) => JSON.stringify({ packages: { '': { name: 'page' }, 'node_modules/a': { version }, 'node_modules/another-system': { version: '1', optional: true } } });
  const { tree } = (await repository({ '.gitignore': 'obj/\nnode_modules/\n', 'Daoris.Rebuild.slnx': '<Solution><Project Path="src/A/A.csproj" /></Solution>',
    'src/A/A.csproj': '<Project/>', 'src/A/Code.cs': 'one', 'src/Daoris.Page/package-lock.json': lock('1') }))();
  const due = () => setupCommands(tree).map((c) => c.label);
  assert.deepEqual(due(), ['install the page', 'restore']);
  write(tree, { 'src/Daoris.Page/node_modules/.package-lock.json': JSON.stringify({ packages: { 'node_modules/a': { version: '1' } } }), 'src/A/obj/project.assets.json': '{}' });
  setupCommands(tree)[0].done();
  write(tree, { 'src/A/Code.cs': 'two' });
  assert.deepEqual(due(), []);
  assert.deepEqual(setupCommands(tree, { build: true }).map((c) => c.label), ['build']);
  write(tree, { 'src/A/A.csproj': '<Project Sdk="another"/>' });
  assert.deepEqual(due(), ['restore']);
  write(tree, { 'src/A/A.csproj': '<Project/>', 'src/Daoris.Page/package-lock.json': lock('2') });
  assert.deepEqual(due(), ['update the page']);
  rmSync(join(tree, 'src/A/obj'), { recursive: true });
  assert.deepEqual(due(), ['update the page', 'restore']);
});

test('a declared file is carried only where git ignores and does not track it, inside the repository and through no link', async () => {
  const carry = ['local/names.txt', 'plain.txt', 'local/tracked.txt', 'local/missing.txt', '../outside.txt', 'linked/names.txt'];
  const { main, tree } = (await repository({ '.gitignore': 'linked\n', 'daoris.json': JSON.stringify({ copies: { carry } }), 'local/tracked.txt': 'the tree\'s' }))();
  await commit(tree, 'ignored from here on', { '.gitignore': 'local/\nlinked\n' });
  write(main, { 'local/names.txt': 'private', 'plain.txt': 'private', 'local/tracked.txt': 'private', '../outside.txt': 'private' });
  link(join(main, 'local'), join(main, 'linked'));
  assert.match(copyCarried(main, tree), /^carried local\/names\.txt\nplain\.txt: not ignored.*\nlocal\/tracked\.txt: not ignored, or tracked.*\nlocal\/missing\.txt is not in.*\n\.\.\/outside\.txt: outside.*\nlinked\/names\.txt: a link.*$/);
  assert.equal(readFileSync(join(tree, 'local/names.txt'), 'utf8'), 'private');
  assert.equal(readFileSync(join(tree, 'local/tracked.txt'), 'utf8'), 'the tree\'s');
  assert.ok(!existsSync(join(tree, 'plain.txt')) && !existsSync(join(tree, 'linked')));
});
