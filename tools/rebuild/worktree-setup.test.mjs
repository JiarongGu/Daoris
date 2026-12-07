import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, symlinkSync } from 'node:fs';
import { join } from 'node:path';
import { setupCommands } from '../worktree-setup.mjs';

const fixtures = join(import.meta.dirname, '..', '..', '_fixtures');
const tree = () => { mkdirSync(fixtures, { recursive: true }); return mkdtempSync(join(fixtures, 'setup-')); };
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
