import type { Canon, Lock, Manifest, PlannedWrite, SyncPlan } from './records.ts';
import { existsSync, readFileSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { writeTextAtomic } from '../platform/fsx.ts';
import { writeLock } from './config.ts';
import { canonDigest } from './canon.ts';
import { renderTier } from './tierrender.ts';
import { writeRegion } from './region.ts';
import { contained, pruneEmpty, REGION, TARGET } from '../layout/layout.ts';
import { describeLink } from '../layout/links.ts';
import { declaredPaths, describeDocumentLink } from '../layout/documents.ts';
import { DaorisError } from '../platform/errors.ts';

/**
 * The refusals `--force` never overrides. Each is a choice only the repository can make: what to put where a link stands, and
 * which file a declared record really is. `--force` discards an EDIT; none of these is one.
 */
export function refuseWhatForceCannot(plan: SyncPlan): void {
  if (plan.links.length) {
    throw new DaorisError(`${plan.links.length} path(s) daoris writes are not a plain file or folder, and daoris will not write through them:\n`
      + plan.links.map((problem) => `  ${describeLink(problem)}`).join('\n'), 1);
  }
  if (plan.documents.links.length) {
    throw new DaorisError(`${plan.documents.links.length} declared document(s) the region would send every session through a link to:\n`
      + `${plan.documents.links.map((link) => `  ${describeDocumentLink(link)}`).join('\n')}\n  then 'daoris sync'`, 1);
  }
  // A keep is this repository's own text of a rule, never a core rule's absence.
  const absentCore = plan.kept.filter((keep) => keep.absentCore).map((keep) => keep.target);
  if (absentCore.length) {
    throw new DaorisError(`${absentCore.length} core file(s) kept in daoris.json and absent here: ${absentCore.join(', ')}\n`
      + "  a keep is this repository's own text of a file, never a core file's absence: write its text, or take the keep\n"
      + "  out of daoris.json's kept, then 'daoris sync'", 1);
  }
}

/** Whether applying this plan refuses without `--force`: the dry run's exit code. */
export function refuses(plan: SyncPlan): boolean {
  return plan.index.collision || plan.kept.some((keep) => keep.absentCore)
    || [plan.links, plan.documents.links, plan.drifted, plan.collisions, plan.editedRetirements].some((list) => list.length > 0);
}

export function applySync(
  { root, manifest, plan, canon, force }: { root: string; manifest: Manifest; plan: SyncPlan; canon: Canon; force?: boolean },
): Lock {
  refuseWhatForceCannot(plan);

  if ((plan.collisions.length || plan.index.collision) && !force) {
    const lines = [
      ...(plan.collisions.length ? [`this repo already has its own ${plan.collisions.join(', ')}`] : []),
      ...(plan.index.collision ? [`${plan.index.path} is this repo's own, where daoris writes the index of the knowledge and skills`] : []),
    ];
    throw new DaorisError(`${lines.join('\n')}\n`
      + '  daoris did not write those files and will not overwrite them. Move each aside\n'
      + "  (or fold anything worth keeping into the canon), then 'daoris sync' — or accept\n"
      + "  the canonical version with 'daoris sync --force'", 1);
  }
  if (plan.drifted.length && !force) {
    throw new DaorisError(`${plan.drifted.length} vendored file(s) edited locally: ${plan.drifted.join(', ')}\n`
      + "  promote the edit with 'daoris upstream <file>', or discard it with 'daoris sync --force'", 1);
  }
  if (plan.editedRetirements.length && !force) {
    throw new DaorisError(`${plan.editedRetirements.length} file(s) retired upstream, but edited here: ${plan.editedRetirements.join(', ')}\n`
      + "  these are leaving the canon, so 'daoris upstream' cannot save the edit. Copy each\n"
      + "  aside to keep it as this repo's own document, then 'daoris sync' — or accept the\n"
      + "  retirement and lose the edit with 'daoris sync --force'", 1);
  }

  // Resolve every path BEFORE touching anything, so a bad lock entry aborts the whole apply rather than half-applying it.
  const writes = plan.writes.filter((write) => !write.in).map((write) => ({ write, abs: contained(root, TARGET, write.target) }));
  // Never a span's old path: what sits there now is the repository's own file.
  const leaving = new Set(plan.leavesRegion);
  const deletes = plan.deletes.filter((target) => !leaving.has(target)).map((target) => contained(root, TARGET, target));
  const indexAt = contained(root, '', plan.index.path);

  for (const { write, abs } of writes) {
    if (!write.kept && (write.state !== 'unchanged' || force)) writeTextAtomic(abs, write.content);
  }
  for (const abs of deletes) rmSync(abs, { force: true });
  // The index, after the tiers it lists are on disk.
  if (plan.index.state !== 'unchanged' || force) writeTextAtomic(indexAt, plan.index.content);
  pruneEmpty(root, deletes);

  const lock: Lock = {
    canonVersion: canon.version,
    // Which canon of that version: `status` tells two apart by it, and never orders them by it.
    canonDigest: canonDigest(canon),
    source: manifest.source,
    // A kept file's entry unchanged: the disk against it stays what this repository changed.
    entries: plan.writes.map(({ pack, source, target, sha256: digest, in: within, kept }) => kept ? { ...kept } : ({
      pack, source, target, canonVersion: canon.version, sha256: digest, ...(within ? { in: within } : {}),
    })),
    index: plan.index.path,
  };

  // The region LAST: its pointer to the index names the index this sync just wrote.
  writeSpans({ root, manifest, writes: plan.writes, canonVersion: canon.version });
  writeLock(root, lock);
  return lock;
}

/** Assemble every span into the region: one write per file, never one per rule. */
function writeSpans({ root, manifest, writes, canonVersion }: { root: string; manifest: Manifest; writes: PlannedWrite[]; canonVersion: string }): void {
  const spans = writes.filter((write) => write.in);
  if (!spans.length) return;
  const body = renderTier({
    rules: spans.map((write) => ({
      file: { pack: write.pack, source: write.source, target: write.target },
      text: write.content,
      // Carried from `planSync`, where the canon is in hand: a span holds its body alone.
      ...(write.meta ? { meta: write.meta } : {}),
    })),
    version: canonVersion,
    documents: declaredPaths(manifest.documents),
  });
  // The RAW bytes: `writeRegion` keeps everything outside the region byte for byte and takes the file's own line ending.
  const abs = join(root, REGION.file);
  writeTextAtomic(abs, writeRegion(existsSync(abs) ? readFileSync(abs, 'utf8') : '', REGION.name, body));
}
