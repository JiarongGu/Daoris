import type { Canon, IndexPlan, Lock, Manifest, PlannedWrite, SyncPlan } from './records.ts';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { readText, sha256 } from '../platform/fsx.ts';
import { parseFrontmatter, renderCanonFile, stripFrontmatter, stripHeader } from './document.ts';
import { resolveSelection } from './canon.ts';
import { keepStates } from './keep.ts';
import { lockIndex } from './config.ts';
import { indexInput } from './indexgen.ts';
import { INDEX_PATH, renderIndex, spanBody, structureLine, tierRuleBody } from './tierrender.ts';
import { findRegion } from './region.ts';
import { isFile, REGION, TARGET } from '../layout/layout.ts';
import { hiddenBrief, linkProblems } from '../layout/links.ts';
import { declaredPaths, documentLinks, present } from '../layout/documents.ts';
import { DaorisError } from '../platform/errors.ts';

const isRule = (target: string): boolean => target.startsWith(`${REGION.name}/`);

/**
 * What a sync would do, decided without touching the disk so it can be printed (--dry-run) or asserted. Only files the canon
 * selects are considered; anything else under the target is this repo's own and invisible to the tool.
 */
export function planSync(
  { root, manifest, canon, lock }: { root: string; manifest: Manifest; canon: Canon; lock: Lock | null },
): SyncPlan {
  const locked = lockIndex(lock);
  const selected = resolveSelection(canon, manifest.packs);
  const writes: PlannedWrite[] = [];
  const drifted: string[] = [];
  const collisions: string[] = [];
  const keeps = manifest.kept ?? {};

  let regionRead: string | undefined;
  const regionText = (): string => {
    regionRead ??= existsSync(join(root, REGION.file)) ? readText(join(root, REGION.file)) : '';
    return regionRead;
  };

  for (const file of selected) {
    const body = readText(join(canon.root, file.source));
    const keep = keeps[file.target];
    const entry = locked.get(file.target);

    if (isRule(file.target)) {
      // A span: `content` is the rule's BODY, hashed alone so drift and `upstream` stay per rule inside one region.
      const held = findRegion(regionText(), REGION.name);
      const onDisk = held.kind === 'present' ? tierRuleBody(held.body, `${file.pack}/${file.source}`) : null;
      const trimmed = stripFrontmatter(body);

      // A rule is read back out of the region by its provenance line, so one holding such a line of its own would be cut short.
      const structure = keep ? null : structureLine(trimmed);
      if (structure !== null) {
        throw new DaorisError(`the canon's ${file.source} holds a line the region reads as its own structure: ${structure}\n`
          + '  a rule is carried in the region whole, so no line of it may open with a daoris marker; the canon is at fault');
      }
      const { meta } = parseFrontmatter(body, []);
      const extra = { in: REGION.file, ...(meta ? { meta } : {}) };

      // Kept: the region is rebuilt with this repository's text of the rule, its lock entry carried; with no text, nothing.
      if (keep) {
        if (onDisk !== null) {
          const was = entry ?? { pack: file.pack, source: file.source, target: file.target, canonVersion: canon.version, sha256: sha256(onDisk), in: REGION.file };
          writes.push({ ...file, content: onDisk, sha256: was.sha256, state: 'unchanged', ...extra, kept: was });
        }
        continue;
      }

      let state: PlannedWrite['state'] = 'create';
      if (onDisk !== null) {
        state = onDisk === trimmed ? 'unchanged' : 'update';
        // Against the LOCK, not the canon: a body matching the canon is never drift (the state right after `upstream`).
        if (entry && sha256(onDisk) !== entry.sha256 && onDisk !== trimmed) drifted.push(file.target);
      }
      writes.push({ ...file, content: trimmed, sha256: sha256(trimmed), state, ...extra });
      continue;
    }

    const abs = join(root, TARGET, file.target);

    // Kept: nothing is written, `--force` included. A file the lock names keeps its entry; one it never named stays invisible.
    if (keep) {
      if (entry && isFile(abs)) writes.push({ ...file, content: readText(abs), sha256: entry.sha256, state: 'unchanged', kept: entry });
      continue;
    }

    const content = renderCanonFile(file, body, canon.version);
    const digest = sha256(content);
    let state: PlannedWrite['state'] = 'create';
    if (existsSync(abs)) {
      const onDisk = readText(abs);
      state = sha256(onDisk) === digest ? 'unchanged' : 'update';
      if (entry) {
        // Against what daoris last WROTE, so an upstream improvement is no edit; a body matching the canon is not drift either.
        if (sha256(onDisk) !== entry.sha256 && stripHeader(onDisk) !== body) drifted.push(file.target);
      } else if (sha256(onDisk) !== digest) {
        // Not in the lock: the repo wrote this file itself before it adopted daoris, and the tool has no claim to it.
        collisions.push(file.target);
      }
    }
    writes.push({ ...file, content, sha256: digest, state });
  }

  // A file that left the canon leaves every repo, but never one the repo has improved: the canonical file it belonged to is
  // gone, so `upstream` is no longer a way to save the edit. Read span-aware: a retired rule has no file at its target.
  const wanted = new Set(selected.map((file) => file.target));
  const deletes = [...locked.keys()].filter((target) => !wanted.has(target));
  const editedRetirements = deletes.filter((target) => {
    const entry = locked.get(target)!;
    const abs = join(root, TARGET, target);
    const was = entry.in ? spanBody(root, entry, () => regionText()) : existsSync(abs) ? readText(abs) : null;
    return was !== null && sha256(was) !== entry.sha256;
  });
  const leavesRegion = deletes.filter((target) => locked.get(target)?.in !== undefined);

  const index = planIndex({ root, lock, writes, deletes, locked });
  const links = linkProblems(root, {
    files: writes.filter((write) => !write.in).map((write) => `${TARGET}/${write.target}`),
    folders: [TARGET, `${TARGET}/knowledge`, `${TARGET}/skills`],
    pairs: [REGION.file, index.path],
  });

  // The declared documents are named in the region, never written: one that is a link refuses, and one that is absent is said
  // and not refused, since blocking every canon update on a record would hold the doctrine hostage to it.
  const documentLinksFound = documentLinks(root, manifest.documents);
  const documents = {
    links: documentLinksFound,
    missing: declaredPaths(manifest.documents)
      .filter((doc) => !documentLinksFound.some((link) => link.declared === doc.path) && present(root, doc.path) === null),
  };
  const { kept, dropped } = keepStates(root, manifest, canon, selected);
  return {
    writes, deletes, leavesRegion, drifted, collisions, editedRetirements, kept, keepsDropped: dropped, index, links, documents,
    hiddenBrief: hiddenBrief(root),
  };
}

/**
 * The index of the on-demand tiers, decided over the tiers as the sync will leave them. A file the lock names is rewritten
 * whatever it says; one it does not name is the repository's own unless it is already what this sync would write.
 */
function planIndex(
  { root, lock, writes, deletes, locked }:
  { root: string; lock: Lock | null; writes: readonly PlannedWrite[]; deletes: readonly string[]; locked: ReadonlyMap<string, unknown> },
): IndexPlan {
  const recorded = lock?.index;
  if (recorded !== undefined && recorded !== INDEX_PATH) {
    throw new DaorisError(`daoris.lock records its index at '${recorded}', and daoris writes one only at ${INDEX_PATH} — refusing to touch it.\n`
      + '  daoris.lock is corrupt or has been tampered with');
  }
  const content = renderIndex(indexInput({
    root, lock,
    overlay: {
      writes: new Map(writes.filter((write) => !write.in).map((write) => [write.target, write.content])),
      deletes: new Set(deletes.filter((target) => locked.has(target))),
    },
  }));
  const abs = join(root, INDEX_PATH);
  const held = isFile(abs) ? readText(abs) : null;
  return {
    path: INDEX_PATH,
    content,
    state: held === null ? 'create' : held === content ? 'unchanged' : 'update',
    collision: recorded === undefined && held !== null && held !== content,
  };
}
