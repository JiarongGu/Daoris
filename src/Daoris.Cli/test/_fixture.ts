import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { runCli } from '../src/cli.ts';

const FIXTURE_ROOT = join(dirname(dirname(fileURLToPath(import.meta.url))), '_fixtures');

/** A scratch folder under `_fixtures/`, never OS temp. */
export interface Fixture {
  root: string;
  write(rel: string, text: string): string;
  read(rel: string): string;
  exists(rel: string): boolean;
  cleanup(): void;
}

export function makeFixture(name: string, at?: string): Fixture {
  const root = at ?? join(FIXTURE_ROOT, name);
  rmSync(root, { recursive: true, force: true, maxRetries: 20, retryDelay: 250 });
  mkdirSync(root, { recursive: true });
  return {
    root,
    write(rel, text) {
      const file = join(root, rel);
      mkdirSync(dirname(file), { recursive: true });
      writeFileSync(file, text, 'utf8');
      return file;
    },
    read: (rel) => readFileSync(join(root, rel), 'utf8'),
    exists: (rel) => existsSync(join(root, rel)),
    cleanup: () => rmSync(root, { recursive: true, force: true, maxRetries: 20, retryDelay: 250 }),
  };
}

const rule = (name: string, body = `Body of ${name}.`) => `---\nname: ${name}\napplies_when: w\nenforces: e\n---\n\n${body}\n`;
const skill = (name: string) => `---\nname: ${name}\ndescription: Use when ${name} is wanted.\n---\n\nSteps of ${name}.\n`;

/** A repository and a canon of its own (one rule, a knowledge document, a skill with a script, and a pack with one more rule). */
export interface Repo {
  canon: Fixture;
  repo: Fixture;
  /** Runs a command through the dispatcher in the repository, against the fixture canon. */
  run(...argv: string[]): Promise<{ code: number; out: string }>;
  /** Changes a canon file and bumps the canon's version. */
  changeCanon(rel: string, text: string, version?: string): void;
  cleanup(): void;
}

/** `inside` puts the canon in the repository, as the canon's own checkout has it. */
export function makeRepo(tag: string, manifest: Record<string, unknown> = {}, inside = false): Repo {
  const repo = makeFixture(`${tag}-repo`);
  const canon = makeFixture(`${tag}-canon`, inside ? join(repo.root, 'canon') : undefined);
  canon.write('canon.json', '{"version":"0.1.0"}');
  canon.write('core/rules/first.md', rule('first'));
  canon.write('core/knowledge/storage.md', rule('storage'));
  canon.write('core/skills/finder/SKILL.md', skill('finder'));
  canon.write('core/skills/finder/run.sh', '#!/bin/sh\necho finder\n');
  canon.write('packs/extra/pack.json', '{"name":"extra","description":"One more rule."}');
  canon.write('packs/extra/rules/second.md', rule('second'));
  canon.write('packs/extra/knowledge/more.md', rule('more'));
  repo.write('daoris.json', JSON.stringify({ source: 'daoris@0.1.0', packs: [], ...manifest }));
  return {
    canon,
    repo,
    async run(...argv) {
      const out: string[] = [];
      process.env.DAORIS_CANON = canon.root;
      const code = await runCli(argv, repo.root, (line) => out.push(line));
      return { code, out: out.join('\n') };
    },
    changeCanon(rel, text, version = '0.2.0') {
      canon.write(rel, text);
      canon.write('canon.json', JSON.stringify({ version }));
    },
    cleanup() {
      canon.cleanup();
      repo.cleanup();
    },
  };
}

export { rule, skill };
