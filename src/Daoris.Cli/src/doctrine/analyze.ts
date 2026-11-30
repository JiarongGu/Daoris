// `daoris analyze`: what adopting would do here, before anything is written: what exists, what would collide, what already
// says the same thing under another name, and what the always-loaded budget becomes.

import type { CommandArgs } from '../platform/types.ts';
import type { Canon, CanonFile, LockEntry, Twin } from './records.ts';
import type { ExitCode } from '../platform/errors.ts';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { listFiles, listMarkdown, readText, sha256 } from '../platform/fsx.ts';
import { parseFrontmatter, renderCanonFile } from './document.ts';
import { findRegion } from './region.ts';
import { tierRuleBody } from './tierrender.ts';
import { readCanon, resolveCanonRoot, resolveSelection } from './canon.ts';
import { DEFAULT_CORE_BUDGET_WORDS, MANIFEST_FILE, lockIndex, readLock, readManifest } from './config.ts';
import { containment, isEntry, significantTokens, THRESHOLD } from './twins.ts';
import { wordCount } from '../layout/documents.ts';
import { REGION, SKILL_ENTRY, TARGET } from '../layout/layout.ts';

const isRule = (target: string): boolean => target.startsWith(`${REGION.name}/`);

/** The region's body as it stands, or null where there is none. */
function regionBody(root: string): string | null {
  const abs = join(root, REGION.file);
  const held = existsSync(abs) ? findRegion(readText(abs), REGION.name) : null;
  return held?.kind === 'present' ? held.body : null;
}

/** The repository's documents of its own that the canon would write over (collisions), and those it already owns (updates). */
function findCollisions(
  root: string, canon: Canon, selected: readonly CanonFile[], locked: Map<string, LockEntry>,
): { collisions: string[]; updates: string[] } {
  const collisions: string[] = [];
  const updates: string[] = [];
  const region = regionBody(root);
  for (const file of selected) {
    const body = readText(join(canon.root, file.source));
    let differs: boolean;
    if (isRule(file.target)) {
      const already = region === null ? null : tierRuleBody(region, `${file.pack}/${file.source}`);
      if (already === null) continue;
      const { meta, body: prose } = parseFrontmatter(body, []);
      differs = already !== (meta ? prose : body).trim();
    } else {
      const abs = join(root, TARGET, file.target);
      if (!existsSync(abs)) continue;
      differs = sha256(readText(abs)) !== sha256(renderCanonFile(file, body, canon.version));
    }
    if (differs) (locked.has(file.target) ? updates : collisions).push(file.target);
  }
  return { collisions, updates };
}

/** The always-loaded words now and after this canon's rules replace or join the repository's. */
function projectBudget(root: string, canon: Canon, selected: readonly CanonFile[], collisions: readonly string[]): { current: number; projected: number } {
  const held = regionBody(root);
  const current = held === null ? 0 : wordCount(held);
  let added = 0;
  for (const file of selected.filter((each) => isRule(each.target))) {
    const text = readText(join(canon.root, file.source));
    const inRegion = held === null ? null : tierRuleBody(held, `${file.pack}/${file.source}`);
    if (inRegion !== null) {
      const { meta, body } = parseFrontmatter(text, []);
      added += wordCount((meta ? body : text).trim()) - wordCount(inRegion);
    } else if (!collisions.includes(file.target)) {
      added += wordCount(text);
    }
  }
  return { current, projected: current + added };
}

/** The repository's own documents that look like a canonical one it does not hold. */
function findTwinsAgainstCanon(root: string, canon: Canon, selected: readonly CanonFile[]): Twin[] {
  const canonical = selected.filter((file) => file.target.endsWith('.md') && isEntry(file.target.split('/')[0]!, file.target.split('/').slice(1).join('/')))
    .map((file) => ({ tier: file.target.split('/')[0], target: file.target, tokens: significantTokens(readText(join(canon.root, file.source))) }));
  const twins: Twin[] = [];
  for (const tier of ['knowledge', 'skills']) {
    for (const file of listMarkdown(join(root, TARGET, tier))) {
      const local = `${tier}/${file}`;
      if (!isEntry(tier, file) || canonical.some((known) => known.target === local)) continue;
      const tokens = significantTokens(readText(join(root, TARGET, tier, file)));
      let best: Twin | null = null;
      for (const known of canonical) {
        const score = known.tier === tier ? containment(tokens, known.tokens) : 0;
        if (score >= THRESHOLD && (!best || score > best.score)) best = { local, canonical: known.target, score };
      }
      if (best) twins.push(best);
    }
  }
  return twins.sort((a, b) => b.score - a.score);
}

export function commandAnalyze({ root, argv, write, packageRoot }: CommandArgs): ExitCode {
  const canon = readCanon(resolveCanonRoot(packageRoot));
  const manifest = existsSync(join(root, MANIFEST_FILE)) ? readManifest(root) : null;
  const limit = manifest?.coreBudget.words ?? DEFAULT_CORE_BUDGET_WORDS;
  const requested = argv.filter((arg) => !arg.startsWith('--'));
  const packs = requested.length ? requested : (manifest?.packs ?? []);

  const selected = resolveSelection(canon, packs);
  const { collisions, updates } = findCollisions(root, canon, selected, lockIndex(readLock(root)));
  const existing = {
    rules: regionBody(root) === null ? 0 : 1,
    knowledge: listMarkdown(join(root, TARGET, 'knowledge')).length,
    skills: listFiles(join(root, TARGET, 'skills')).filter((file) => file.endsWith(`/${SKILL_ENTRY}`)).length,
  };
  const twins = findTwinsAgainstCanon(root, canon, selected);
  const budget = { ...projectBudget(root, canon, selected, collisions), limit };

  if (argv.includes('--json')) {
    write(JSON.stringify({ canonVersion: canon.version, packs, existing, collisions, updates, twins, budget }, null, 2));
    return 0;
  }

  write(`daoris: analysing '${root}' against canon ${canon.version}`);
  write('');
  write(`  already here    the doctrine region: ${existing.rules ? 'yes' : 'no'}; ${existing.knowledge} knowledge, ${existing.skills} skill(s)`);
  if (updates.length) {
    write('');
    write(`  ${updates.length} file(s) daoris already owns would be updated — no conflict.`);
  }
  if (collisions.length) {
    write('');
    write(`  ${collisions.length} collision(s) — this repo already owns these paths:`);
    for (const target of collisions) write(`    ${target}`);
    write('    sync refuses until each is moved aside or accepted with --force');
  }
  if (twins.length) {
    write('');
    write('  possible duplicates under another name — worth reading before adopting:');
    for (const twin of twins) {
      write(`    ${twin.local}`);
      write(`      looks like ${twin.canonical} (${Math.round(twin.score * 100)}% shared vocabulary)`);
    }
  }
  write('');
  const verdict = budget.projected > limit ? `OVER by ${budget.projected - limit} — advisory, not a gate` : `${limit - budget.projected} to spare`;
  write(`  always-loaded   ${budget.current} words now -> ~${budget.projected} after (limit ${limit}; ${verdict})`);
  write('');
  write(packs.length ? '  then: daoris init && daoris sync' : '  then: daoris init  (choose packs first)');
  return 0;
}
