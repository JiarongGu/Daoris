import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdirSync, symlinkSync } from 'node:fs';
import { join } from 'node:path';
import { setupCommands } from '../worktree-setup.mjs';
import { fixture } from './fixture.ts';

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
