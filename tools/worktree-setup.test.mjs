import assert from 'node:assert/strict';
import { existsSync, readFileSync, symlinkSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { repository, write } from './fixture.mjs';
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
