import type { CommandArgs } from '../platform/types.ts';
import type { DeclaredDocument, DriftReport, Lock, Manifest } from './records.ts';
import type { ExitCode } from '../platform/errors.ts';
import { existsSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { compareOrdinal, readText, sha256 } from '../platform/fsx.ts';
import { readLock, readManifest } from './config.ts';
import { indexInput } from './indexgen.ts';
import { findRegion, removeRegion } from './region.ts';
import { INDEX_PATH, renderIndex, renderRoster, spanBody, WHERE_HEADING, withoutFrontmatter as bare } from './tierrender.ts';
import { declaredPaths, documentLinks, present, RECORD_ROLES, wordCount } from '../layout/documents.ts';
import { INSTRUCTION_LIMIT, isFile, REGION, TARGET } from '../layout/layout.ts';
import { hiddenBrief, linkProblems, describeLink } from '../layout/links.ts';
import { describeDocumentLink } from '../layout/documents.ts';

/** The roster half `check` rebuilds: from the places heading to the first rule. */
function rosterHalf(text: string): string {
  const start = text.indexOf(`\n${WHERE_HEADING}\n`);
  if (start === -1) return '';
  const end = text.indexOf('\n<!-- daoris: ', start);
  return (end === -1 ? text.slice(start) : text.slice(start, end)).trim();
}

/** The region's largest rules by bytes, each measured from its provenance line to the next one. */
function largestRules(body: string, count: number): { name: string; bytes: number }[] {
  const lines = body.split('\n');
  const starts = lines.flatMap((line, at) => (line.startsWith('<!-- daoris: ') ? [at] : []));
  return starts
    .map((start, i) => {
      const source = /^<!-- daoris: (\S+) @/.exec(lines[start]!)?.[1] ?? 'rule';
      const text = lines.slice(start, starts[i + 1] ?? lines.length).join('\n');
      return { name: source.slice(source.lastIndexOf('/') + 1).replace(/\.md$/, ''), bytes: Buffer.byteLength(text, 'utf8') };
    })
    .sort((a, b) => b.bytes - a.bytes || compareOrdinal(a.name, b.name))
    .slice(0, count);
}

/** The text each declared ceiling measures: the root file for the brief, else the declared file or each markdown file of the folder. */
function measured(
  root: string, document: DeclaredDocument, regionFile: string | null, linked: ReadonlySet<string>,
): { label: string; text: string }[] {
  if (document.role === 'brief') return regionFile === null ? [] : [{ label: `the brief (${REGION.file})`, text: regionFile }];
  if (document.path === null || linked.has(document.path)) return [];
  const kind = present(root, document.path);
  if (kind === 'file') return [{ label: `${document.path} (${document.role})`, text: readText(join(root, document.path)) }];
  if (kind !== 'folder') return [];
  return readdirSync(join(root, document.path), { withFileTypes: true })
    .filter((entry) => entry.isFile() && entry.name.endsWith('.md')).map((entry) => entry.name).sort(compareOrdinal)
    .map((name) => ({ label: `${document.path}/${name} (${document.role})`, text: readText(join(root, document.path!, name)) }));
}

/**
 * Pure local hashing against the lock: no network, no canon, no package resolution. That is what lets `check` sit inside a
 * build gate in a repo that has no node dependencies of its own and may be building offline.
 */
export function inspect({ root, manifest, lock }: { root: string; manifest: Manifest; lock: Lock | null }): DriftReport {
  const drifted: string[] = [];
  const missing: string[] = [];

  // A file holding a span is read once, however many rules live in it.
  const files = new Map<string, string | null>();
  const fileText = (file: string): string | null => {
    if (!files.has(file)) files.set(file, existsSync(join(root, file)) ? readText(join(root, file)) : null);
    return files.get(file)!;
  };
  const regionText = fileText(REGION.file);
  const held = regionText === null ? null : findRegion(regionText, REGION.name);
  const regionBody = held?.kind === 'present' ? held.body : null;

  // A kept file is this repository's own text: its difference from the lock is a decision recorded, never drift.
  const keeps = manifest.kept ?? {};
  const kept = Object.entries(keeps).sort(([a], [b]) => compareOrdinal(a, b)).map(([target, keep]) => ({ target, reason: keep.reason }));

  for (const entry of lock?.entries ?? []) {
    // A rule in the region is hashed on its BODY, which keeps drift per rule inside one region.
    const text = entry.in ? spanBody(root, entry, fileText) : existsSync(join(root, TARGET, entry.target)) ? readText(join(root, TARGET, entry.target)) : null;
    if (text === null) missing.push(entry.target);
    else if (sha256(text) !== entry.sha256 && !keeps[entry.target]) drifted.push(entry.target);
  }

  const links = linkProblems(root, {
    files: (lock?.entries ?? []).filter((entry) => !entry.in).map((entry) => `${TARGET}/${entry.target}`),
    folders: [TARGET, `${TARGET}/knowledge`, `${TARGET}/skills`],
    pairs: [REGION.file, INDEX_PATH],
  });

  // Reported, never failed on: the root file against the smallest limit an agent reads. Worked out only over the limit.
  const agentsBytes = isFile(join(root, REGION.file)) ? statSync(join(root, REGION.file)).size : 0;
  let agentsOwnBytes = agentsBytes;
  let agentsRegionBytes = 0;
  let agentsLargestRules: { name: string; bytes: number }[] = [];
  if (agentsBytes > INSTRUCTION_LIMIT && regionText !== null && regionBody !== null) {
    agentsOwnBytes = Buffer.byteLength(removeRegion(regionText, REGION.name) ?? '', 'utf8');
    agentsRegionBytes = agentsBytes - agentsOwnBytes;
    agentsLargestRules = largestRules(regionBody, 3);
  }

  // Offline staleness: a pack the manifest asks for that the lock has never seen.
  const syncedPacks = new Set((lock?.entries ?? []).map((entry) => entry.pack));
  const stalePacks = manifest.packs.filter((pack) => !syncedPacks.has(pack));

  // The always-loaded footprint: a region has a word count exactly as a directory has.
  const coreWords = regionBody === null ? 0 : wordCount(regionBody);
  const overBudget = coreWords > manifest.coreBudget.words;

  // The index, rebuilt from disk and compared with the file: catches a local document added and the index never re-synced.
  const tiers = indexInput({ root, lock });
  const indexText = isFile(join(root, INDEX_PATH)) ? readText(join(root, INDEX_PATH)) : null;
  const indexStale = lock?.index !== INDEX_PATH || indexText !== renderIndex(tiers);
  // Reported, never failed on: the repository's own knowledge the index lists by its heading.
  const withoutFrontmatter = tiers.knowledge.filter((document) => document.local && bare(document)).length;

  // The region's roster (places and index pointer) rebuilt from the manifest. The rules themselves are covered per rule by the lock.
  const rosterStale = regionBody === null
    || rosterHalf(regionBody) !== rosterHalf(renderRoster({ documents: declaredPaths(manifest.documents) }));

  // The declared documents. Facts: one absent, or a link. Judgements, reported unless declared failing: a document over a
  // ceiling, and the canon's most-named records declared nowhere. A repository that declares nothing hears none of it.
  const documentLinksFound = documentLinks(root, manifest.documents);
  const linked = new Set(documentLinksFound.map((link) => link.declared));
  const documentsMissing = declaredPaths(manifest.documents).filter((doc) => !linked.has(doc.path) && present(root, doc.path) === null);
  const brief = regionText !== null && !links.some((problem) => problem.path === REGION.file) ? regionText : null;
  const documentsOver: DriftReport['documentsOver'] = [];
  for (const document of manifest.documents) {
    for (const { label, text } of measured(root, document, brief, linked)) {
      for (const [unit, ceiling, size] of [['words', document.words, wordCount(text)], ['bytes', document.bytes, Buffer.byteLength(text, 'utf8')]] as const) {
        if (ceiling !== null && size > ceiling) documentsOver.push({ label, measured: size, ceiling, unit, fails: document.fails });
      }
    }
  }
  const recordsUndeclared = manifest.documents.length
    ? RECORD_ROLES.filter((role) => !manifest.documents.some((doc) => doc.role === role && doc.path !== null))
    : [];

  // A size fails only where the repository declared its ceiling failing: everything else is a FACT the tool established.
  const hidden = hiddenBrief(root);
  const factsOk = !drifted.length && !missing.length && !stalePacks.length && !indexStale && !rosterStale && !links.length
    && hidden === null && !documentsMissing.length && !documentLinksFound.length;
  const sizeFails = documentsOver.some((over) => over.fails) || (overBudget && manifest.coreBudget.fails);
  return {
    factsOk, sizeFails, ok: factsOk && !sizeFails,
    drifted, missing, stalePacks, coreWords, overBudget, index: INDEX_PATH, indexStale, rosterStale, kept, links, hiddenBrief: hidden,
    agentsBytes, agentsOwnBytes, agentsRegionBytes, agentsLargestRules, withoutFrontmatter,
    documentsMissing, documentLinks: documentLinksFound, documentsOver, recordsUndeclared,
  };
}

export function commandCheck({ root, write }: Pick<CommandArgs, 'root' | 'write'>): ExitCode {
  const manifest = readManifest(root);
  const report = inspect({ root, manifest, lock: readLock(root) });

  for (const target of report.drifted) write(`  drifted   ${target}`);
  for (const target of report.missing) write(`  missing   ${target}`);
  for (const pack of report.stalePacks) write(`  stale     pack '${pack}' is in the manifest but not the lock`);
  // Every run, whatever else it finds: a keep is a decision the manifest records, never a surprise.
  for (const keep of report.kept) write(`  kept      ${keep.target} — this repository's own text: ${keep.reason}`);
  if (report.overBudget) {
    write(`  budget    the always-loaded doctrine is ${report.coreWords} of ${manifest.coreBudget.words} declared words — `
      + `${manifest.coreBudget.fails ? 'fails, as daoris.json declares' : 'advisory, not a gate'}: split principle from detail `
      + 'into the on-demand tier, or raise it deliberately in daoris.json');
  }
  if (report.indexStale) write(`  index     ${report.index} is ${isFile(join(root, report.index)) ? 'out of date' : 'absent'} — run 'daoris sync'`);
  if (report.rosterStale) write("  roster    the doctrine region's places list differs from daoris.json's documents — run 'daoris sync'");
  if (report.hiddenBrief) {
    write(`  hidden    ${report.hiddenBrief} holds text of its own and does not import AGENTS.md, so Claude Code reads it and not the brief — `
      + 'move its text into AGENTS.md and delete it, or add @AGENTS.md');
  }
  for (const problem of report.links) write(`  LINK      ${describeLink(problem)}`);
  if (report.agentsBytes > INSTRUCTION_LIMIT) {
    const split = report.agentsRegionBytes
      ? `; own part ${report.agentsOwnBytes} bytes, doctrine region ${report.agentsRegionBytes} bytes`
        + (report.agentsLargestRules.length ? `; largest rules: ${report.agentsLargestRules.map((rule) => `${rule.name} (${rule.bytes})`).join(', ')}` : '')
        + ' — shorten the own part, or split a large rule to the on-demand tier in the canon'
      : '';
    write(`  size      AGENTS.md is ${report.agentsBytes} bytes; codex reads ${INSTRUCTION_LIMIT} of a repository's instruction files and cuts `
      + `the rest, which is the region's last rules — over by ${report.agentsBytes - INSTRUCTION_LIMIT}${split} — advisory, not a gate`);
  }
  for (const doc of report.documentsMissing) write(`  document  ${doc.path} (${doc.role}) is declared in daoris.json, and absent`);
  for (const link of report.documentLinks) write(`  LINK      ${describeDocumentLink(link)}`);
  for (const over of report.documentsOver) {
    write(`  ${over.unit.padEnd(9)} ${over.label} is ${over.measured} ${over.unit} of ${over.ceiling} — over by ${over.measured - over.ceiling}; `
      + 'the read path has grown: move its history to its record, condense, then raise — '
      + `${over.fails ? 'fails, as daoris.json declares; at the ceiling a line in takes a line out' : 'advisory, not a gate'}`);
  }
  if (report.recordsUndeclared.length) {
    write(`  records   ${report.recordsUndeclared.map((role) => `no ${role}`).join(' and ')} declared in daoris.json's documents — `
      + "the canon's records have nowhere to point here (advisory)");
  }
  if (report.withoutFrontmatter) {
    const one = report.withoutFrontmatter === 1;
    write(`  frontmatter  ${report.withoutFrontmatter} knowledge ${one ? 'document has' : 'documents have'} none; `
      + `the index lists ${one ? 'it by its' : 'them by their'} first heading — advisory`);
  }

  if (report.ok) {
    const { words } = manifest.coreBudget;
    write(report.overBudget
      ? `daoris: no drift — always-loaded core is ${report.coreWords} of ${words} declared words, over by ${report.coreWords - words}`
      : `daoris: clean — ${report.coreWords} of ${words} words of always-loaded core`);
    return 0;
  }
  // A failing ceiling is no drift: the mend is this repository's own text, which no sync takes.
  if (report.sizeFails) write('daoris: over a ceiling daoris.json declares failing — cut the text named above');
  if (!report.factsOk) write("daoris: run 'daoris sync' to take the canon's text, or 'daoris reconcile' to decide each difference");
  return 1;
}
