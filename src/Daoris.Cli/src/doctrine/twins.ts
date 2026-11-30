// Twins: this repository's own documents that restate a canonical one under another name, found by shared vocabulary.

import type { CommandArgs } from '../platform/types.ts';
import type { Lock, Twin } from './records.ts';
import type { ExitCode } from '../platform/errors.ts';
import { join } from 'node:path';
import { listMarkdown, readText } from '../platform/fsx.ts';
import { parseFrontmatter, stripHeader } from './document.ts';
import { lockIndex, readLock } from './config.ts';
import { spanBody } from './tierrender.ts';
import { SKILL_ENTRY, TARGET } from '../layout/layout.ts';

/** The on-demand tiers, as folders under the target. */
const TIERS = ['knowledge', 'skills'];

const STOPWORDS = new Set([
  'that', 'this', 'with', 'from', 'they', 'them', 'then', 'than', 'have', 'has', 'been', 'were',
  'when', 'what', 'which', 'while', 'where', 'because', 'into', 'onto', 'over', 'under', 'about',
  'there', 'their', 'would', 'could', 'should', 'must', 'never', 'always', 'every', 'each', 'only',
  'also', 'more', 'most', 'some', 'such', 'very', 'just', 'even', 'does', 'done', 'will', 'like',
  'apply', 'applies', 'rule', 'rules', 'name', 'enforces', 'when',
]);

/** The words of a document that carry its meaning: its body without header and frontmatter, lowercased, short and common words out. */
export function significantTokens(text: string): Set<string> {
  const body = stripHeader(text);
  const { body: withoutFrontmatter } = parseFrontmatter(body);
  const words = (withoutFrontmatter || body).toLowerCase().match(/[a-z][a-z-]{3,}/g) ?? [];
  return new Set(words.filter((word) => !STOPWORDS.has(word)));
}

/** A skill is read by its entry file; every other tier's files are documents. */
export const isEntry = (tier: string, file: string): boolean => tier !== 'skills' || file.endsWith(`/${SKILL_ENTRY}`);

/** The share of the smaller vocabulary that the other holds: restatement is containment, however long the other text is. */
export function containment(a: Set<string>, b: Set<string>): number {
  if (!a.size || !b.size) return 0;
  let shared = 0;
  for (const token of a) if (b.has(token)) shared += 1;
  return shared / Math.min(a.size, b.size);
}

export const THRESHOLD = 0.3;

/** This repository's own documents against the canonical ones it holds: each local document with its closest canonical twin. */
export function findTwins({ root, lock }: { root: string; lock: Lock | null }): Twin[] {
  const locked = lockIndex(lock);
  interface Candidate { tier: string; target: string; tokens: Set<string> }
  const canonical: Candidate[] = [];
  const local: Candidate[] = [];
  for (const tier of TIERS) {
    for (const file of listMarkdown(join(root, TARGET, tier))) {
      if (!isEntry(tier, file)) continue;
      const target = `${tier}/${file}`;
      (locked.has(target) ? canonical : local).push({ tier, target, tokens: significantTokens(readText(join(root, TARGET, tier, file))) });
    }
  }
  for (const entry of lock?.entries ?? []) {
    const body = entry.in ? spanBody(root, entry) : null;
    if (body !== null) canonical.push({ tier: entry.target.split('/')[0]!, target: entry.target, tokens: significantTokens(body) });
  }

  const twins: Twin[] = [];
  for (const candidate of local) {
    let best: Twin | null = null;
    for (const known of canonical) {
      if (known.tier !== candidate.tier) continue;
      const score = containment(candidate.tokens, known.tokens);
      if (score >= THRESHOLD && (!best || score > best.score)) best = { local: candidate.target, canonical: known.target, score };
    }
    if (best) twins.push(best);
  }
  return twins.sort((a, b) => b.score - a.score);
}

/** `daoris doctor`: advisory, never fails. */
export function commandDoctor({ root, write }: Pick<CommandArgs, 'root' | 'write'>): ExitCode {
  const twins = findTwins({ root, lock: readLock(root) });
  if (!twins.length) {
    write("daoris: no suspected duplicates between this repo's own documents and the canon");
    return 0;
  }
  write('daoris: suspected duplicates — advisory only, nothing is changed');
  write('');
  for (const twin of twins) {
    write(`  ${twin.local}`);
    write(`    looks like ${twin.canonical} (${Math.round(twin.score * 100)}% shared vocabulary)`);
  }
  write('');
  write('  If they are the same rule under two names, delete the local one and check whether');
  write("  this repo's entry document referenced it by name. If they genuinely differ, ignore this.");
  write('');
  write('  This finds restatement, not convergence: a document reaching the same principle in a');
  write('  different vocabulary scores like an unrelated one. Still worth a read-through by hand.');
  return 0;
}
