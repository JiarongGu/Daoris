import type { LockLike } from './records.ts';
import type { IndexInput, TierDocument } from './tierrender.ts';
import { join } from 'node:path';
import { listMarkdown, readText } from '../platform/fsx.ts';
import { stripHeader } from './document.ts';
import { lockIndex } from './config.ts';
import { SKILL_ENTRY, TARGET } from '../layout/layout.ts';

/**
 * What a sync is about to do to the tiers, by canon target: the bytes it writes and what it deletes. Laid over the disk it is
 * the tier as the sync will leave it, which decides whether an index already on disk is what would be written.
 */
export interface TierOverlay {
  writes: ReadonlyMap<string, string>;
  deletes: ReadonlySet<string>;
}

/**
 * One on-demand tier as it is on disk, or as a sync will leave it with `overlay`: read from disk rather than from the canon,
 * because a repository's OWN documents are listed beside the canonical ones, marked local, and the canon has never seen them.
 * Offline and canon-free, which lets `check` rebuild the index inside a build gate.
 */
function readTier(
  { root, tier, entryFile, lock, overlay }:
  { root: string; tier: string; entryFile?: string; lock: LockLike | null; overlay?: TierOverlay },
): TierDocument[] {
  const owned = overlay ? new Set(overlay.writes.keys()) : new Set(lockIndex(lock).keys());
  const files = new Set(listMarkdown(join(root, TARGET, tier)));
  const prefix = `${tier}/`;
  for (const deleted of overlay?.deletes ?? []) if (deleted.startsWith(prefix)) files.delete(deleted.slice(prefix.length));
  for (const written of overlay?.writes.keys() ?? []) {
    if (written.startsWith(prefix) && written.endsWith('.md')) files.add(written.slice(prefix.length));
  }

  const documents: TierDocument[] = [];
  // Sorted as `listMarkdown` sorts, so a planned index and one rebuilt from the disk agree byte for byte.
  for (const file of [...files].sort()) {
    if (entryFile && !file.endsWith(`/${entryFile}`)) continue;
    const relative = `${tier}/${file}`;
    documents.push({
      file: { pack: owned.has(relative) ? 'canon' : 'local', source: relative, target: relative },
      text: stripHeader(overlay?.writes.get(relative) ?? readText(join(root, TARGET, tier, file))),
      local: !owned.has(relative),
    });
  }
  return documents;
}

/** The knowledge and skills under the target, for `renderIndex`. */
export function indexInput({ root, lock, overlay }: { root: string; lock: LockLike | null; overlay?: TierOverlay }): IndexInput {
  const extra = overlay ? { overlay } : {};
  return {
    knowledge: readTier({ root, tier: 'knowledge', lock, ...extra }),
    skills: readTier({ root, tier: 'skills', entryFile: SKILL_ENTRY, lock, ...extra }),
  };
}
