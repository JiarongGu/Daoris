import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { makeRepo, rule } from './_fixture.ts';

/** A repository that has synced the fixture canon once, with the pack, and is clean. */
async function synced(tag: string, manifest: Record<string, unknown> = {}) {
  const fx = makeRepo(tag, { packs: ['extra'], ...manifest });
  assert.equal((await fx.run('sync')).code, 0);
  return fx;
}

test('a first sync writes the region, the on-demand files, the index and the lock, and check is then clean', async () => {
  const fx = await synced('sync-first');
  try {
    const agents = fx.repo.read('AGENTS.md');
    assert.match(agents, /<!-- daoris:rules/);
    assert.match(agents, /Body of first\./);
    assert.match(agents, /Body of second\./);
    assert.match(fx.repo.read('.claude/knowledge/storage.md'), /^---[\s\S]*<!-- daoris: core\/core\/knowledge\/storage\.md @ 0\.1\.0/);
    assert.ok(fx.repo.exists('.claude/skills/finder/run.sh'), 'a skill carries the files beside its SKILL.md');
    assert.match(fx.repo.read('.claude/INDEX.md'), /skills\/finder\/SKILL\.md/);
    const lock = JSON.parse(fx.repo.read('daoris.lock'));
    assert.deepEqual(lock.entries.map((entry: { target: string }) => entry.target).sort(), [
      'knowledge/more.md', 'knowledge/storage.md', 'rules/first.md', 'rules/second.md', 'skills/finder/SKILL.md', 'skills/finder/run.sh',
    ]);
    assert.equal((await fx.run('check')).code, 0);

    const before = [fx.repo.read('AGENTS.md'), fx.repo.read('daoris.lock')];
    assert.equal((await fx.run('sync')).code, 0);
    assert.deepEqual([fx.repo.read('AGENTS.md'), fx.repo.read('daoris.lock')], before, 'a second sync changes nothing');
  } finally {
    fx.cleanup();
  }
});

test('a dry run prints the plan and writes nothing', async () => {
  const fx = makeRepo('sync-dry');
  try {
    const { code, out } = await fx.run('sync', '--dry-run');
    assert.equal(code, 0);
    assert.match(out, /create\s+knowledge\/storage\.md/);
    assert.equal(fx.repo.exists('daoris.lock'), false);
    assert.equal(fx.repo.exists('AGENTS.md'), false);
  } finally {
    fx.cleanup();
  }
});

test('a vendored file edited here is drift: check fails, sync refuses it, and --force discards the edit', async () => {
  const fx = await synced('sync-drift');
  try {
    const original = fx.repo.read('.claude/knowledge/storage.md');
    fx.repo.write('.claude/knowledge/storage.md', `${original}\nan edit\n`);
    const check = await fx.run('check');
    assert.equal(check.code, 1);
    assert.match(check.out, /drifted\s+knowledge\/storage\.md/);
    const refused = await fx.run('sync');
    assert.equal(refused.code, 1);
    assert.match(refused.out, /edited locally: knowledge\/storage\.md/);
    assert.equal((await fx.run('sync', '--force')).code, 0);
    assert.equal(fx.repo.read('.claude/knowledge/storage.md'), original);
  } finally {
    fx.cleanup();
  }
});

test('a rule edited inside the region is drift per rule', async () => {
  const fx = await synced('sync-region');
  try {
    fx.repo.write('AGENTS.md', fx.repo.read('AGENTS.md').replace('Body of first.', 'Body of first, edited.'));
    const check = await fx.run('check');
    assert.equal(check.code, 1);
    assert.match(check.out, /drifted\s+rules\/first\.md/);
    assert.doesNotMatch(check.out, /rules\/second\.md/);
  } finally {
    fx.cleanup();
  }
});

test("a file of the repository's own where the canon writes is a collision: refused, then overwritten by --force", async () => {
  const fx = makeRepo('sync-collision');
  try {
    fx.repo.write('.claude/knowledge/storage.md', 'my own storage notes\n');
    const refused = await fx.run('sync');
    assert.equal(refused.code, 1);
    assert.match(refused.out, /already has its own knowledge\/storage\.md/);
    assert.equal(fx.repo.read('.claude/knowledge/storage.md'), 'my own storage notes\n');
    assert.equal((await fx.run('sync', '--force')).code, 0);
    assert.match(fx.repo.read('.claude/knowledge/storage.md'), /Body of storage\./);
  } finally {
    fx.cleanup();
  }
});

test('a pack taken out of the manifest retires its files, and refuses to retire one edited here until --force', async () => {
  const fx = await synced('sync-retire');
  try {
    fx.repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: [] }));
    fx.repo.write('.claude/knowledge/more.md', `${fx.repo.read('.claude/knowledge/more.md')}\nmy edit\n`);
    const refused = await fx.run('sync');
    assert.equal(refused.code, 1);
    assert.match(refused.out, /retired upstream, but edited here: knowledge\/more\.md/);
    assert.ok(fx.repo.exists('.claude/knowledge/more.md'));
    assert.equal((await fx.run('sync', '--force')).code, 0);
    assert.equal(fx.repo.exists('.claude/knowledge/more.md'), false);
    assert.doesNotMatch(fx.repo.read('AGENTS.md'), /Body of second\./, 'a retired rule leaves the region');
    assert.equal((await fx.run('check')).code, 0);
  } finally {
    fx.cleanup();
  }
});

test('a kept file is never written, never drift, and said on every run', async () => {
  const fx = makeRepo('sync-kept');
  try {
    const canon = createHash('sha256').update(readFileSync(join(fx.canon.root, 'core/knowledge/storage.md'))).digest('hex');
    fx.repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: [], kept: { 'knowledge/storage.md': { reason: 'our own storage rules', canon } } }));
    fx.repo.write('.claude/knowledge/storage.md', 'ours\n');
    const sync = await fx.run('sync');
    assert.equal(sync.code, 0, sync.out);
    assert.match(sync.out, /kept\s+knowledge\/storage\.md — this repository's own text: our own storage rules/);
    assert.equal(fx.repo.read('.claude/knowledge/storage.md'), 'ours\n');
    fx.repo.write('.claude/knowledge/storage.md', 'ours, edited again\n');
    const check = await fx.run('check');
    assert.equal(check.code, 0, check.out);
    assert.match(check.out, /kept\s+knowledge\/storage\.md/);
  } finally {
    fx.cleanup();
  }
});

test('a path daoris writes that is a link held as text is refused, --force included', async () => {
  const fx = makeRepo('sync-link');
  try {
    fx.repo.write('AGENTS.md', 'CLAUDE.md');
    for (const args of [['sync'], ['sync', '--force']]) {
      const { code, out } = await fx.run(...args);
      assert.equal(code, 1);
      assert.match(out, /AGENTS\.md looks like a link checked out as text/);
    }
    assert.equal(fx.repo.exists('daoris.lock'), false);
  } finally {
    fx.cleanup();
  }
});

test('a lock written by a newer canon is refused by sync, naming the daoris to run', async () => {
  const fx = await synced('sync-newer');
  try {
    fx.repo.write('daoris.lock', fx.repo.read('daoris.lock').replace('"canonVersion": "0.1.0"', '"canonVersion": "9.0.0"'));
    const { code, out } = await fx.run('sync');
    assert.equal(code, 1);
    assert.match(out, /written by canon 9\.0\.0/);
    assert.match(out, /npx daoris@9\.0\.0 sync/);
  } finally {
    fx.cleanup();
  }
});

test('a rule that holds a region marker of its own is refused: the canon is at fault', async () => {
  const fx = makeRepo('sync-marker');
  try {
    fx.canon.write('core/rules/first.md', rule('first', '<!-- daoris: x/y @ 1 -->\nbody'));
    const { code, out } = await fx.run('sync');
    assert.equal(code, 2);
    assert.match(out, /holds a line the region reads as its own structure/);
  } finally {
    fx.cleanup();
  }
});
