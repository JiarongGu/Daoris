// What goes inside the region: the always-loaded tier, rendered once, and the index of the on-demand tiers.
//
// Each rule file becomes one span, and three content decisions follow from concatenating:
//   1. FRONTMATTER IS STRIPPED: concatenated, it would put `---` blocks mid-document.
//   2. PROVENANCE STAYS, per rule file: it keeps drift and `upstream` per file inside one region.
//   3. THE REGION LISTS PLACES, THEN THE RULES IN FULL: where the records are, one line pointing at the index of the
//      knowledge and skills (read on demand), and the rules themselves.

import type { CanonFile, LockEntry } from './records.ts';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { firstHeading, frontmatterEnd, makeHeader, parseFrontmatter, SKILL_FIELDS, stripFrontmatter } from './document.ts';
import { readText } from '../platform/fsx.ts';
import { REGION, TARGET } from '../layout/layout.ts';
import { findRegion } from './region.ts';

/** One document on its way into the region or the index: where it came from, and what it says. */
export interface TierDocument {
  file: CanonFile;
  text: string;
  /** The frontmatter, when `text` no longer carries it: a span holds its body alone. */
  meta?: Record<string, string>;
  /** A document this repository wrote itself: listed in the index, never synced. */
  local?: boolean;
}

/** What the region renders: the rules, and where the manifest says the records are. */
export interface TierInput {
  rules: TierDocument[];
  version: string;
  /** Each declared document with a path, in the roles' order. */
  documents?: readonly { role: string; path: string }[];
}

export interface IndexInput {
  knowledge: TierDocument[];
  skills: TierDocument[];
}

const KNOWLEDGE_HEAD = '| Document | Applies when | Enforces |\n|---|---|---|';
const BARE_HEADING = '## Knowledge without frontmatter';
const BARE_HEAD = '| Document | Its first heading |\n|---|---|';
const SKILL_HEAD = '| Skill | Use when |\n|---|---|';

/** The heading the region's places start under, from which `check` compares the roster offline. */
export const WHERE_HEADING = '## Where things are';

/** The sentence above the declared places, rendered only when the manifest declares any. */
const DECLARED_LINE = 'Declared in `daoris.json`; look here before searching.';

/** The roles read by lookup and never to orient: one line, named the library. */
const LIBRARY: readonly string[] = ['decisions', 'archive', 'fixes'];

/** The roles whose line says more than its path. */
const NOTES: Readonly<Record<string, string>> = { gates: 'the checks, and what may run unasked' };

/** The generated index of the knowledge and skills, beside the tiers rather than inside one. */
export const INDEX_PATH = `${TARGET}/INDEX.md`;

function metaOf(document: TierDocument, required: readonly string[] = ['applies_when', 'enforces']) {
  if (document.meta) return required.every((field) => document.meta![field]) ? document.meta : null;
  return parseFrontmatter(document.text, required).meta;
}

/** A document with no frontmatter block at all: the index lists it by its first heading and `check` counts it. */
export const withoutFrontmatter = (document: TierDocument): boolean => !document.meta && frontmatterEnd(document.text) === -1;

/** The first sentence, capped: a skill's `description` is the agent's trigger text and long by design. */
function summarize(description: string, limit = 110): string {
  const text = description.trim();
  if (text.length <= limit) return text;
  const cut = text.lastIndexOf(' ', limit);
  return `${text.slice(0, cut > 40 ? cut : limit).trimEnd()}…`;
}

/** The region's body: the roster, then every always-loaded rule in full, in the canon's own order. */
export function renderTier(input: TierInput): string {
  return [renderRoster(input), ...renderRules(input)].join('\n');
}

/**
 * The roster half: the header, where the records are, and the pointer to the index. `check` rebuilds everything from
 * {@link WHERE_HEADING} to the first rule from the manifest, offline and with no canon, to tell whether the region has
 * gone stale. Nothing here grows with the repository's documents: the pointer carries no count.
 */
export function renderRoster(input: Pick<TierInput, 'documents'>): string {
  const lines: string[] = [
    '# Doctrine',
    '',
    'Generated from the shared canon; edit the canon, not this. `daoris reconcile` says how to keep a local edit.',
    '',
    WHERE_HEADING,
    '',
  ];
  const documents = input.documents ?? [];
  if (documents.length) {
    lines.push(DECLARED_LINE, '');
    const library = documents.filter((document) => LIBRARY.includes(document.role));
    for (const document of documents) {
      if (!LIBRARY.includes(document.role)) {
        const note = NOTES[document.role];
        lines.push(`- ${document.role} \`${document.path}\`${note ? `: ${note}` : ''}`);
      } else if (document === library[library.length - 1]) {
        lines.push(`- ${library.map((each) => `${each.role} \`${each.path}\``).join(', ')}: the library`);
      }
    }
  }
  lines.push(`- knowledge and skills, each with when it applies: \`${INDEX_PATH}\`, searched for your kind of change`);
  return lines.join('\n');
}

/**
 * The index: the knowledge and skills, each with when it applies. Every document is named by its path from the repository's
 * root as a code span, and a skill by its entry file. A function of the files and the lock alone, so `check` rebuilds it offline.
 */
export function renderIndex(input: IndexInput): string {
  const at = (document: TierDocument) => `\`${TARGET}/${document.file.target}\`${document.local ? ' _(local)_' : ''}`;
  const lines: string[] = [
    '# Index',
    '',
    'Generated by daoris from the files. Edit the documents, not this: `daoris sync` rewrites it, and'
    + ' `daoris check` fails when it is behind.',
    '',
    '## Knowledge',
    '',
    KNOWLEDGE_HEAD,
  ];
  const bare = input.knowledge.filter(withoutFrontmatter);
  for (const document of input.knowledge.filter((each) => !withoutFrontmatter(each))) {
    const meta = metaOf(document);
    lines.push(meta
      ? `| ${at(document)} | ${meta.applies_when} | ${meta.enforces} |`
      : `| ${at(document)} | ⚠ needs frontmatter | ⚠ needs frontmatter |`);
  }

  // A document with no frontmatter at all is listed by its own words, never a guessed "applies when".
  if (bare.length) {
    lines.push('', BARE_HEADING, '', BARE_HEAD);
    for (const document of bare) lines.push(`| ${at(document)} | ${firstHeading(document.text)?.replace(/\|/g, '\\|') ?? '—'} |`);
  }

  lines.push('', '## Skills', '', SKILL_HEAD);
  for (const document of input.skills) {
    const meta = parseFrontmatter(document.text, SKILL_FIELDS).meta;
    lines.push(`| ${at(document)} | ${meta?.description ? summarize(meta.description) : '⚠ needs frontmatter'} |`);
  }
  return `${lines.join('\n')}\n`;
}

/** Every rule in full, each behind its own provenance line; no separator rule, which would read as a frontmatter fence. */
export function renderRules(input: TierInput): string[] {
  return input.rules.flatMap((document) => ['', makeHeader(document.file.pack, document.file.source, input.version), '', stripFrontmatter(document.text)]);
}

/** The first line of a rule's text the region reads as its own structure (a provenance line or a marker), or null. */
export function structureLine(text: string): string | null {
  return text.split('\n').map((line) => line.replace(/\r$/, '')).find((line) => /^<!-- \/?daoris:/.test(line)) ?? null;
}

/**
 * One rule's body, read back out of a rendered region by its PROVENANCE line up to the next one: what keeps drift and
 * `upstream` per rule inside one span.
 *
 * @param source `<pack>/<source>`, exactly as the provenance header spells it.
 */
export function tierRuleBody(region: string, source: string): string | null {
  const lines = region.split('\n');
  const start = lines.findIndex((line) => line.startsWith(`<!-- daoris: ${source} @`));
  if (start === -1) return null;
  const next = lines.findIndex((line, at) => at > start && line.startsWith('<!-- daoris: '));
  return lines.slice(start + 1, next === -1 ? lines.length : next).join('\n').trim();
}

/**
 * A span's rule body as it stands on disk: the region its lock entry names, then the rule inside it. A caller reading many
 * spans passes a cached reader so each file is read once. Null when the file, region or rule is not there.
 */
export function spanBody(
  root: string,
  entry: LockEntry,
  read: (file: string) => string | null = (file) => {
    const abs = join(root, file);
    return existsSync(abs) ? readText(abs) : null;
  },
): string | null {
  if (entry.in !== REGION.file) return null;
  const text = read(entry.in);
  if (text === null) return null;
  const held = findRegion(text, REGION.name);
  return held.kind === 'present' ? tierRuleBody(held.body, `${entry.pack}/${entry.source}`) : null;
}
