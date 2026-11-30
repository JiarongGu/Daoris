import { test } from 'node:test';
import assert from 'node:assert/strict';
import { rmSync } from 'node:fs';
import { join } from 'node:path';
import { makeRepo } from './_fixture.ts';

async function synced(tag: string, manifest: Record<string, unknown> = {}) {
  const fx = makeRepo(tag, { packs: ['extra'], ...manifest });
  assert.equal((await fx.run('sync')).code, 0);
  return fx;
}

test('check is clean after a sync and says the core it holds; a file gone is missing', async () => {
  const fx = await synced('check-clean');
  try {
    const clean = await fx.run('check');
    assert.equal(clean.code, 0);
    assert.match(clean.out, /daoris: clean — \d+ of 4500 words of always-loaded core/);
    rmSync(join(fx.repo.root, '.claude/knowledge/storage.md'));
    const missing = await fx.run('check');
    assert.equal(missing.code, 1);
    assert.match(missing.out, /missing\s+knowledge\/storage\.md/);
  } finally {
    fx.cleanup();
  }
});

test("a document of the repository's own added after the sync makes the index stale until the next sync", async () => {
  const fx = await synced('check-index');
  try {
    fx.repo.write('.claude/knowledge/ours.md', '# Our notes\n');
    const stale = await fx.run('check');
    assert.equal(stale.code, 1);
    assert.match(stale.out, /index\s+\.claude\/INDEX\.md is out of date/);
    await fx.run('sync');
    const clean = await fx.run('check');
    assert.equal(clean.code, 0);
    assert.match(clean.out, /1 knowledge document has none/, 'a document with no frontmatter is counted, never failed');
    assert.match(fx.repo.read('.claude/INDEX.md'), /ours\.md.*local/);
  } finally {
    fx.cleanup();
  }
});

test('a pack in the manifest the lock has never seen is stale', async () => {
  const fx = await synced('check-pack');
  try {
    fx.repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: ['extra', 'other'] }));
    const { code, out } = await fx.run('check');
    assert.equal(code, 1);
    assert.match(out, /stale\s+pack 'other' is in the manifest but not the lock/);
  } finally {
    fx.cleanup();
  }
});

test('a CLAUDE.md with text of its own and no import hides the brief, and the import mends it', async () => {
  const fx = await synced('check-hidden');
  try {
    fx.repo.write('CLAUDE.md', 'Our own notes for Claude.\n');
    const hidden = await fx.run('check');
    assert.equal(hidden.code, 1);
    assert.match(hidden.out, /hidden\s+CLAUDE\.md/);
    fx.repo.write('CLAUDE.md', '@AGENTS.md\n\nOur own notes for Claude.\n');
    assert.equal((await fx.run('check')).code, 0);
  } finally {
    fx.cleanup();
  }
});

test('declared documents: one absent fails, and a ceiling fails only where the manifest says so', async () => {
  const fx = await synced('check-documents', { documents: { backlog: 'TASKS.md', brief: { words: 5 } } });
  try {
    await fx.run('sync');
    fx.repo.write('TASKS.md', '# Tasks\n');
    const advisory = await fx.run('check');
    assert.equal(advisory.code, 0, advisory.out);
    assert.match(advisory.out, /words\s+the brief \(AGENTS\.md\) is \d+ words of 5/);
    assert.match(advisory.out, /advisory, not a gate/);

    fx.repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: ['extra'], documents: { backlog: 'TASKS.md', brief: { words: 5, fails: true } } }));
    await fx.run('sync');
    assert.equal((await fx.run('check')).code, 1);

    rmSync(join(fx.repo.root, 'TASKS.md'));
    const absent = await fx.run('check');
    assert.match(absent.out, /document\s+TASKS\.md \(backlog\) is declared in daoris\.json, and absent/);
  } finally {
    fx.cleanup();
  }
});

test('the core budget is reported and fails only where declared failing', async () => {
  const fx = await synced('check-budget', { coreBudget: { words: 5 } });
  try {
    const advisory = await fx.run('check');
    assert.equal(advisory.code, 0);
    assert.match(advisory.out, /budget\s+the always-loaded doctrine is \d+ of 5 declared words — advisory, not a gate/);
    fx.repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: ['extra'], coreBudget: { words: 5, fails: true } }));
    assert.equal((await fx.run('check')).code, 1);
  } finally {
    fx.cleanup();
  }
});

test('a manifest key no daoris reads now is refused, and a corrupt one is a tool error, never a policy failure', async () => {
  const fx = makeRepo('check-manifest', { harness: 'agents' });
  try {
    const retired = await fx.run('check');
    assert.equal(retired.code, 2);
    assert.match(retired.out, /has 'harness', which no daoris reads now/);
    fx.repo.write('daoris.json', '{ not json');
    const corrupt = await fx.run('check');
    assert.equal(corrupt.code, 2);
    assert.match(corrupt.out, /^daoris: .*is not valid JSON/);
  } finally {
    fx.cleanup();
  }
});
