import { test } from 'node:test';
import assert from 'node:assert/strict';
import { rmSync } from 'node:fs';
import { join } from 'node:path';
import { makeRepo, rule } from './_fixture.ts';
import { runCli } from '../src/cli.ts';

async function synced(tag: string, inside = false) {
  const fx = makeRepo(tag, { packs: ['extra'] }, inside);
  assert.equal((await fx.run('sync')).code, 0);
  return fx;
}

test('help lists every command and exits 0; no words print it and exit 2; an unknown word is refused; --version prints the package version', async () => {
  const out: string[] = [];
  assert.equal(runCli(['--help'], process.cwd(), (line) => out.push(line)), 0);
  for (const command of ['analyze', 'init', 'sync', 'check', 'upstream', 'status', 'reconcile', 'doctor']) {
    assert.match(out.join('\n'), new RegExp(`\\n  ${command} `));
  }
  assert.equal(runCli([], process.cwd(), () => undefined), 2);
  const refused: string[] = [];
  assert.equal(runCli(['toString'], process.cwd(), (line) => refused.push(line)), 2);
  assert.match(refused.join('\n'), /`toString` is no daoris command/);
  const version: string[] = [];
  assert.equal(runCli(['--version'], process.cwd(), (line) => version.push(line)), 0);
  assert.match(version.join('\n'), /^\d+\.\d+\.\d+$/);
});

test('init writes a core-only manifest and a .gitattributes pinning LF, names the packs, and refuses a second run', async () => {
  const fx = makeRepo('init');
  try {
    rmSync(join(fx.repo.root, 'daoris.json'));
    const first = await fx.run('init');
    assert.equal(first.code, 0, first.out);
    assert.deepEqual(JSON.parse(fx.repo.read('daoris.json')), { source: 'daoris@0.1.0', packs: [], coreBudget: { words: 4500, fails: false } });
    assert.match(fx.repo.read('.gitattributes'), /^\* text=auto eol=lf$/m);
    assert.match(first.out, /extra\s+— One more rule\./);
    const second = await fx.run('init');
    assert.equal(second.code, 2);
    assert.match(second.out, /daoris\.json already exists/);
  } finally {
    fx.cleanup();
  }
});

test("init keeps a .gitattributes of the repository's own, and says when it pins no line endings", async () => {
  const fx = makeRepo('init-kept');
  try {
    rmSync(join(fx.repo.root, 'daoris.json'));
    fx.repo.write('.gitattributes', '*.png binary\n');
    const { code, out } = await fx.run('init');
    assert.equal(code, 0);
    assert.equal(fx.repo.read('.gitattributes'), '*.png binary\n');
    assert.match(out, /pins no line endings for every file/);
  } finally {
    fx.cleanup();
  }
});

test('status says what a newer canon would change, file by file, and --json says the same for an agent', async () => {
  const fx = await synced('status-update');
  try {
    fx.changeCanon('core/knowledge/storage.md', rule('storage', 'Body of storage, improved.'));
    const { code, out } = await fx.run('status');
    assert.equal(code, 0);
    assert.match(out, /update\s+canon 0\.2\.0 available; the lock is behind at 0\.1\.0 — run 'daoris sync'/);
    assert.match(out, /changed\s+knowledge\/storage\.md/);
    const json = JSON.parse((await fx.run('status', '--json')).out);
    assert.equal(json.update.available, '0.2.0');
    assert.deepEqual(json.update.changed, ['knowledge/storage.md']);
    await fx.run('sync');
    assert.equal(JSON.parse((await fx.run('status', '--json')).out).update, null);
  } finally {
    fx.cleanup();
  }
});

test('status names a lock a newer canon wrote and the daoris to run instead, offering no sync', async () => {
  const fx = await synced('status-newer');
  try {
    fx.repo.write('daoris.lock', fx.repo.read('daoris.lock').replace('"canonVersion": "0.1.0"', '"canonVersion": "9.0.0"'));
    const { code, out } = await fx.run('status');
    assert.equal(code, 0);
    assert.match(out, /newer lock\s+the lock is at canon 9\.0\.0/);
    assert.match(out, /run npx daoris@9\.0\.0/);
  } finally {
    fx.cleanup();
  }
});

test('upstream outside the canon prints the request and writes nothing; inside the canon it writes the edit, keeping the frontmatter', async () => {
  const outside = await synced('upstream-outside');
  try {
    outside.repo.write('.claude/knowledge/storage.md', `${outside.repo.read('.claude/knowledge/storage.md')}\nAn improvement.\n`);
    const before = outside.canon.read('core/knowledge/storage.md');
    const { code, out } = await outside.run('upstream', 'knowledge/storage.md');
    assert.equal(code, 0);
    assert.match(out, /nothing was written; the request below is for the repository that keeps the shared doctrine/);
    assert.match(out, /An improvement\./);
    assert.equal(outside.canon.read('core/knowledge/storage.md'), before);
  } finally {
    outside.cleanup();
  }

  const inside = await synced('upstream-inside', true);
  try {
    inside.repo.write('AGENTS.md', inside.repo.read('AGENTS.md').replace('Body of first.', 'Body of first, improved.'));
    const { code, out } = await inside.run('upstream', 'rules/first.md');
    assert.equal(code, 0, out);
    assert.match(out, /rules\/first\.md -> canon core\/rules\/first\.md/);
    assert.equal(inside.canon.read('core/rules/first.md'), rule('first', 'Body of first, improved.'));
  } finally {
    inside.cleanup();
  }
});

test('upstream refuses a local file, and with nothing edited says so', async () => {
  const fx = await synced('upstream-local');
  try {
    fx.repo.write('.claude/knowledge/ours.md', '# Ours\n');
    const local = await fx.run('upstream', 'knowledge/ours.md');
    assert.equal(local.code, 2);
    assert.match(local.out, /is not canonical in this repo/);
    const none = await fx.run('upstream', '--all');
    assert.equal(none.code, 0);
    assert.match(none.out, /nothing to upstream/);
  } finally {
    fx.cleanup();
  }
});

test('reconcile briefs each difference with the keep line, and is silent about a repository that holds the canon', async () => {
  const fx = makeRepo('reconcile');
  try {
    const unsynced = await fx.run('reconcile');
    assert.equal(unsynced.code, 1);
    assert.match(unsynced.out, /nothing to reconcile/);
    await fx.run('sync');
    assert.match((await fx.run('reconcile')).out, /nothing to reconcile/);

    fx.repo.write('.claude/knowledge/storage.md', `${fx.repo.read('.claude/knowledge/storage.md')}\nlocal edit\n`);
    fx.changeCanon('core/skills/finder/SKILL.md', `${fx.canon.read('core/skills/finder/SKILL.md')}\nMore steps.\n`);
    const { code, out } = await fx.run('reconcile');
    assert.equal(code, 0);
    assert.match(out, /`knowledge\/storage\.md` — edited here/);
    assert.match(out, /`skills\/finder\/SKILL\.md` — the canon changed it, and the copy here is untouched/);
    assert.match(out, /To keep it: "knowledge\/storage\.md": \{ "reason": "<why>", "canon": "[0-9a-f]{64}" \}/);
  } finally {
    fx.cleanup();
  }
});

test('analyze reports a collision and the budget before anything is written, and doctor a restated document', async () => {
  const fx = makeRepo('analyze');
  try {
    fx.repo.write('.claude/knowledge/storage.md', 'my own storage notes\n');
    fx.repo.write('.claude/knowledge/restated.md', '# Restated\n\nBody of storage. Body of storage notes, storage storage.\n');
    const analyze = await fx.run('analyze', 'extra');
    assert.equal(analyze.code, 0);
    assert.match(analyze.out, /1 collision\(s\) — this repo already owns these paths:\n\s+knowledge\/storage\.md/);
    assert.match(analyze.out, /always-loaded\s+0 words now -> ~\d+ after \(limit 4500/);
    assert.equal(fx.repo.exists('daoris.lock'), false);

    await fx.run('sync', '--force');
    const doctor = await fx.run('doctor');
    assert.equal(doctor.code, 0);
    assert.match(doctor.out, /knowledge\/restated\.md\n\s+looks like knowledge\/storage\.md/);
  } finally {
    fx.cleanup();
  }
});
