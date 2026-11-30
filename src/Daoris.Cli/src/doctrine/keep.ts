// Keeps: a file this repository holds its own text of, recorded in the manifest with its reason and the canon file's digest it
// was judged against, so a later change to that canon file brings the decision back.

import type { Canon, CanonFile, KeepState, Manifest } from './records.ts';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { compareOrdinal, digestBytes, readText } from '../platform/fsx.ts';
import { findRegion } from './region.ts';
import { tierRuleBody } from './tierrender.ts';
import { REGION, TARGET } from '../layout/layout.ts';

/** Whether this repository holds text for a canon file: its rule in the region, or its file under the target. */
export function holds(root: string, file: CanonFile): boolean {
  if (!file.target.startsWith(`${REGION.name}/`)) return existsSync(join(root, TARGET, file.target));
  const abs = join(root, REGION.file);
  const held = existsSync(abs) ? findRegion(readText(abs), REGION.name) : null;
  return held?.kind === 'present' && tierRuleBody(held.body, `${file.pack}/${file.source}`) !== null;
}

export function canonFileDigest(canon: Pick<Canon, 'root'>, file: Pick<CanonFile, 'source'>): string {
  return digestBytes(readFileSync(join(canon.root, file.source)));
}

/**
 * Each keep against the canon as selected: whether its canon file moved since the judgement, and whether a core file is kept
 * with no text here. A keep for a file the canon no longer ships is `dropped`.
 */
export function keepStates(
  root: string, manifest: Pick<Manifest, 'kept'>, canon: Pick<Canon, 'root'>, selected: readonly CanonFile[],
): { kept: KeepState[]; dropped: string[] } {
  const byTarget = new Map(selected.map((file) => [file.target, file]));
  const kept: KeepState[] = [];
  const dropped: string[] = [];
  for (const [target, keep] of Object.entries(manifest.kept ?? {}).sort(([a], [b]) => compareOrdinal(a, b))) {
    const file = byTarget.get(target);
    if (!file) {
      dropped.push(target);
      continue;
    }
    const now = canonFileDigest(canon, file);
    kept.push({ target, reason: keep.reason, canon: keep.canon, now, reopened: now !== keep.canon, absentCore: file.pack === 'core' && !holds(root, file) });
  }
  return { kept, dropped };
}
