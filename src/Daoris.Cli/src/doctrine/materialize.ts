import type { CommandArgs } from '../platform/types.ts';
import type { Canon, Lock, Manifest, SyncPlan } from './records.ts';
import type { ExitCode } from '../platform/errors.ts';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { readText, sha256 } from '../platform/fsx.ts';
import { stripFrontmatter, stripHeader } from './document.ts';
import { readCanon, resolveCanonRoot, resolveSelection } from './canon.ts';
import { lockIndex, readLock, readManifest } from './config.ts';
import { refuseNewerLock } from './lockversion.ts';
import { spanBody } from './tierrender.ts';
import { describeLink } from '../layout/links.ts';
import { TARGET } from '../layout/layout.ts';
import { describeDocumentLink } from '../layout/documents.ts';
import { planSync } from './syncplan.ts';
import { applySync, refuseWhatForceCannot, refuses } from './syncapply.ts';

export { planSync } from './syncplan.ts';

/**
 * What actually changed in the doctrine since this repo last synced, from the lock and the shipped canon alone: offline, no
 * version control. Bodies are compared with the provenance header stripped, since a version bump rewrites every header. A file
 * the repo has edited is skipped: that is drift, and it is reported as drift.
 */
export function planChanges(
  { root, manifest, canon, lock }: { root: string; manifest: Manifest; canon: Canon; lock: Lock | null },
): { added: string[]; changed: string[]; retired: string[] } {
  const locked = lockIndex(lock);
  const selected = resolveSelection(canon, manifest.packs);
  const added: string[] = [];
  const changed: string[] = [];
  const keeps = manifest.kept ?? {};

  for (const file of selected) {
    // A kept file is no update: `status` names it apart.
    if (keeps[file.target]) continue;
    const entry = locked.get(file.target);
    if (!entry) {
      added.push(file.target);
      continue;
    }
    const canonText = readText(join(canon.root, file.source));
    if (entry.in) {
      const body = spanBody(root, entry);
      if (body !== null && sha256(body) === entry.sha256 && body !== stripFrontmatter(canonText)) changed.push(file.target);
      continue;
    }
    const abs = join(root, TARGET, file.target);
    if (!existsSync(abs)) continue;
    const onDisk = readText(abs);
    if (sha256(onDisk) === entry.sha256 && stripHeader(onDisk) !== canonText) changed.push(file.target);
  }

  const wanted = new Set(selected.map((file) => file.target));
  return { added, changed, retired: [...locked.keys()].filter((target) => !wanted.has(target)) };
}

function describe(plan: SyncPlan, write: (line: string) => void): void {
  for (const entry of plan.writes) if (entry.state !== 'unchanged') write(`  ${entry.state.padEnd(9)} ${entry.target}`);
  for (const target of plan.deletes) write(`  retire    ${target}`);
  if (plan.index.state !== 'unchanged' && !plan.index.collision) write(`  ${plan.index.state.padEnd(9)} ${plan.index.path}`);
}

export function commandSync({ root, argv, write, packageRoot }: CommandArgs): ExitCode {
  const manifest = readManifest(root);
  const canon = readCanon(resolveCanonRoot(packageRoot));
  const lock = readLock(root);
  // Before anything is planned, for every mode: a dry run is how a person asks whether this would refuse.
  refuseNewerLock(lock, canon.version, ['sync', ...argv]);
  const plan = planSync({ root, manifest, canon, lock });

  // Never silent: each keep this sync passed over, `--force` included, and each it dropped; a record declared and absent.
  const sayTheRest = () => {
    for (const keep of plan.kept) {
      write(`  kept      ${keep.target} — this repository's own text: ${keep.reason}`
        + (keep.reopened ? "; the canon's file moved since it was kept, and 'daoris reconcile' lists it" : ''));
    }
    for (const target of plan.keepsDropped) write(`  dropped   the keep of ${target} — the canon no longer ships it here; take it out of daoris.json's kept`);
    if (plan.hiddenBrief) {
      write(`  hidden    ${plan.hiddenBrief} — holds text of its own and no import of AGENTS.md, so Claude Code reads it and not the brief; `
        + '`daoris check` fails until its text moves into AGENTS.md and it goes, or it imports @AGENTS.md');
    }
    for (const doc of plan.documents.missing) {
      write(`  document  ${doc.path} (${doc.role}) is declared in daoris.json, and absent — 'daoris check' fails until it is there`);
    }
  };

  if (argv.includes('--dry-run')) {
    describe(plan, write);
    sayTheRest();
    for (const keep of plan.kept.filter((each) => each.absentCore)) write(`  ABSENT    ${keep.target} (a core file kept, with no text here)`);
    for (const problem of plan.links) write(`  LINK      ${describeLink(problem)}`);
    for (const link of plan.documents.links) write(`  LINK      ${describeDocumentLink(link)}`);
    for (const target of plan.drifted) write(`  DRIFTED   ${target}`);
    for (const target of plan.collisions) write(`  COLLIDES  ${target} (this repo's own)`);
    if (plan.index.collision) write(`  COLLIDES  ${plan.index.path} (this repo's own)`);
    for (const target of plan.editedRetirements) write(`  AT RISK   ${target} (retired, but edited here)`);
    write(`daoris: ${plan.writes.length} file(s) selected, ${plan.deletes.length} to retire`);
    return refuses(plan) ? 1 : 0;
  }

  const force = argv.includes('--force');
  // Before the lines --force prints: none of these is an edit it could discard.
  refuseWhatForceCannot(plan);

  // --force is the only way to lose work with this tool: the override names what it destroys, as the refusal named what it protected.
  if (force) {
    for (const target of plan.drifted) write(`  overwrote ${target} (local edit discarded)`);
    for (const target of plan.collisions) write(`  overwrote ${target} (this repo's own file)`);
    if (plan.index.collision) write(`  overwrote ${plan.index.path} (this repo's own file)`);
    for (const target of plan.editedRetirements) write(`  discarded ${target} (retired, edited here)`);
  }

  applySync({ root, manifest, plan, canon, force });
  sayTheRest();
  write(`daoris: synced ${plan.writes.length} file(s); retired ${plan.deletes.length}`);
  return 0;
}
