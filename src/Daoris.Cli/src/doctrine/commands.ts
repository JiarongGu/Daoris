import type { CommandArgs } from '../platform/types.ts';
import type { ExitCode } from '../platform/errors.ts';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { listFiles, listMarkdown } from '../platform/fsx.ts';
import { canonDigest, readCanon, resolveCanonRoot, resolveSelection } from './canon.ts';
import { DEFAULT_CORE_BUDGET_WORDS, MANIFEST_FILE, lockIndex, lockedDigest, readLock, readManifest, writeManifest } from './config.ts';
import { planChanges } from './materialize.ts';
import { notesBetween } from './notes.ts';
import { newerLock } from './lockversion.ts';
import { inspect } from './drift.ts';
import { keepStates } from './keep.ts';
import { describeLink, linkProblems } from '../layout/links.ts';
import { REGION, SKILL_ENTRY, TARGET } from '../layout/layout.ts';
import { applyLineEndings, LINE_ENDINGS_RULE, planLineEndings } from './lineendings.ts';
import { DaorisError } from '../platform/errors.ts';

/** This repository's own knowledge and skills: everything under the target the lock does not claim. */
function localDocs(root: string): string[] {
  const locked = lockIndex(readLock(root));
  const knowledge = listMarkdown(join(root, TARGET, 'knowledge')).map((file) => `knowledge/${file}`);
  const skills = listFiles(join(root, TARGET, 'skills')).filter((file) => file.endsWith(`/${SKILL_ENTRY}`)).map((file) => `skills/${file}`);
  return [...knowledge, ...skills].filter((target) => !locked.has(target));
}

/**
 * Writes a core-only manifest and then REPORTS. It does not guess which packs a repo wants: a wrong guess installs the wrong
 * always-loaded core, the one thing that is expensive on every future session.
 */
export function commandInit({ root, write, packageRoot }: CommandArgs): ExitCode {
  if (existsSync(join(root, MANIFEST_FILE))) throw new DaorisError(`${MANIFEST_FILE} already exists — edit it, or delete it to start over`);
  const canon = readCanon(resolveCanonRoot(packageRoot));
  // Planned before anything is written and applied before the manifest: a failed run leaves a file a re-run keeps.
  const lineEndings = planLineEndings(root);
  applyLineEndings(root, lineEndings);

  // `source` is the npm package the canon ships in, at the canon's version: provenance, and the command to re-run.
  writeManifest(root, { source: `daoris@${canon.version}`, packs: [], coreBudget: { words: DEFAULT_CORE_BUDGET_WORDS, fails: false } });

  write(`daoris: wrote ${MANIFEST_FILE} (core only — add packs deliberately)`);
  if (lineEndings.state === 'create') write(`daoris: wrote ${lineEndings.path} (${LINE_ENDINGS_RULE} — every checkout keeps the LF sync writes)`);
  write('');
  write('  available packs:');
  for (const pack of [...canon.packs.values()].filter((entry) => entry.name !== 'core')) write(`    ${pack.name.padEnd(20)} — ${pack.description}`);

  const local = localDocs(root);
  if (local.length) {
    write('');
    write("  this repo's own docs (never synced, never touched):");
    for (const file of local) write(`    ${file}`);
  }
  // Said now, because `sync` will refuse it: the choice of what replaces it is the repository's.
  const links = linkProblems(root, { pairs: [REGION.file, 'CLAUDE.md'] });
  if (links.length) {
    write('');
    for (const problem of links) write(`  ${describeLink(problem)}`);
  }
  // The repository's own file, kept as it is: said, because a checkout with core.autocrlf holds CRLF.
  if (lineEndings.state === 'kept' && lineEndings.pinned === false) {
    write('');
    write(`  ${lineEndings.path} is this repo's own, left as it is: it pins no line endings for every file, so a`);
    write(`  machine with core.autocrlf checks out CRLF where sync wrote LF. \`${LINE_ENDINGS_RULE}\` pins them.`);
  }
  write('');
  write('  then: daoris sync');
  return 0;
}


export function commandStatus({ root, argv, write, packageRoot }: CommandArgs): ExitCode {
  const manifest = readManifest(root);
  const lock = readLock(root);
  const canonRoot = resolveCanonRoot(packageRoot);
  const canonAvailable = existsSync(canonRoot);
  const inspection = lock ? inspect({ root, manifest, lock }) : null;
  const local = localDocs(root);
  const canon = canonAvailable ? readCanon(canonRoot) : null;

  // A summary reports a defect rather than dying of it: an unknown pack is `sync`'s refusal to make.
  let selected: ReturnType<typeof resolveSelection> | null = null;
  let selectionProblem: string | null = null;
  if (canon) {
    try {
      selected = resolveSelection(canon, manifest.packs);
    } catch (error) {
      if (!(error instanceof DaorisError)) throw error;
      selectionProblem = error.message;
    }
  }
  // The keeps: a kept file is never an update or drift, so it is named here alone, and again once its canon file moves.
  const keeps = canon && selected ? keepStates(root, manifest, canon, selected) : null;
  const kept = keeps?.kept ?? Object.entries(manifest.kept ?? {}).map(([target, keep]) => ({ target, ...keep, now: null, reopened: false, absentCore: false }));

  // A lock a newer canon wrote is no update: `sync` and `upstream` refuse it, so this names the tool at the lock's version.
  const behind = canon && lock ? newerLock(lock, canon.version) : null;

  // The sync's own plan runs whatever the versions say: only the version orders two canons, so files are behind only under an
  // older lock; an equal version over another canon is a difference whose side cannot be told, and sync is never offered for it.
  let update: {
    available: string; locked: string; direction: 'newer' | 'unknown'; digest: { carried: string; locked: string };
    changed: string[]; added: string[]; retired: string[]; versionOnly: boolean;
  } | null = null;
  let notes: ReturnType<typeof notesBetween> = [];
  if (canon && lock && !selectionProblem && !behind) {
    const newer = canon.version !== lock.canonVersion;
    const carried = canonDigest(canon);
    const locked = lockedDigest(lock);
    if (newer || locked !== carried) {
      const changes = planChanges({ root, manifest, canon, lock });
      const moved = changes.changed.length > 0 || changes.added.length > 0 || changes.retired.length > 0;
      if (newer || moved) {
        update = { available: canon.version, locked: lock.canonVersion, direction: newer ? 'newer' : 'unknown', digest: { carried, locked }, ...changes, versionOnly: !moved };
      }
      // Which files moved comes from the lock; whether it MATTERS is a sentence only the canon's author can write.
      if (newer) notes = notesBetween(canonRoot, lock.canonVersion, canon.version);
    }
  }

  if (argv.includes('--json')) {
    write(JSON.stringify({
      source: manifest.source,
      packs: ['core', ...manifest.packs],
      synced: lock !== null,
      canonVersion: lock?.canonVersion ?? null,
      files: lock?.entries.length ?? 0,
      coreBudget: manifest.coreBudget,
      // Everything `check` fails on, so "why is check red?" is answered here too.
      check: inspection,
      kept,
      keepsDropped: keeps?.dropped ?? [],
      selectionProblem,
      local,
      canonSourceAvailable: canonAvailable,
      update: update ? { ...update, notes } : null,
      newerLock: behind,
    }, null, 2));
    return 0;
  }

  write(`  source        ${manifest.source}`);
  write(`  packs         ${['core', ...manifest.packs].join(', ')}`);
  write(`  canon         ${lock ? `${lock.canonVersion} (${lock.entries.length} files)` : 'never synced'}`);
  if (inspection) {
    write(`  core budget   ${inspection.coreWords} / ${manifest.coreBudget.words} words`);
    if (inspection.drifted.length) write(`  drifted       ${inspection.drifted.join(', ')}`);
    if (inspection.missing.length) write(`  missing       ${inspection.missing.join(', ')}`);
    if (inspection.stalePacks.length) write(`  stale packs   ${inspection.stalePacks.join(', ')}`);
    if (inspection.indexStale) write(`  index         ${inspection.index} is out of date — run 'daoris sync'`);
    if (inspection.rosterStale) write("  roster        the doctrine region's places list is out of date — run 'daoris sync'");
    for (const problem of inspection.links) write(`  link          ${problem.path} — 'daoris check' says what it is`);
    for (const doc of inspection.documentsMissing) write(`  document      ${doc.path} (${doc.role}) — 'daoris check' says which`);
  }
  if (selectionProblem) write(`  selection     ${selectionProblem}`);
  for (const keep of kept) {
    write(`  kept          ${keep.target} — this repository's own text: ${keep.reason}`
      + (keep.reopened ? "; the canon's file moved since it was kept, and 'daoris reconcile' lists it" : '')
      + (keep.absentCore ? '; a core file with no text here, which sync refuses' : ''));
  }
  for (const target of keeps?.dropped ?? []) write(`  kept          ${target} — the canon no longer ships it here, so the keep is dropped; take it out of daoris.json`);
  if (local.length) write(`  local         ${local.join(', ')}`);

  if (!canonAvailable) {
    write(`  canon source  unavailable at '${canonRoot}' (check still works)`);
  } else if (behind) {
    write(`  newer lock    the lock is at canon ${behind.locked}, and this daoris carries ${behind.carried} — sync and upstream refuse; run ${behind.run}`);
  } else if (update?.direction === 'newer') {
    write(`  update        canon ${update.available} available; the lock is behind at ${update.locked} — run 'daoris sync'`);
    for (const target of update.changed) write(`                  changed  ${target}`);
    for (const target of update.added) write(`                  new      ${target}`);
    for (const target of update.retired) write(`                  retired  ${target}`);
    if (update.versionOnly) write('                  (version only — no document changed)');
  } else if (update) {
    // No side is named and sync is not offered: from the older of the two it would write the older text back.
    write(`  update        differs from this CLI's canon (newer or older cannot be told): both are canon ${update.available}`);
    write(`                  this CLI's canon  ${update.digest.carried.slice(0, 12)}`);
    write(`                  the lock's canon  ${update.digest.locked.slice(0, 12)}`);
    for (const target of update.changed) write(`                  differs           ${target}`);
    for (const target of update.added) write(`                  not in the lock   ${target}`);
    for (const target of update.retired) write(`                  not in this canon ${target}`);
    write("                'daoris sync' writes this CLI's canon over the lock's: run it from the daoris that carries the newer one");
  }

  // Set only for a newer canon: the versions between the lock's and this one's.
  for (const note of notes) {
    write('');
    write(`  why ${note.version}`);
    for (const line of note.body.split('\n')) write(line ? `    ${line}` : '');
  }
  return 0;
}
