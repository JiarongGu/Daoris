import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { compareOrdinal, readText, writeTextAtomic } from '../platform/fsx.ts';
import { DaorisError } from '../platform/errors.ts';
import { TARGET } from '../layout/layout.ts';
import { checkDocuments } from '../layout/documents.ts';
import type { Lock, Manifest } from './records.ts';

export const MANIFEST_FILE = 'daoris.json';
const LOCK_FILE = 'daoris.lock';
const LOCK_VERSION = 1;

/**
 * `coreBudget.words` is what a repository is willing to pay, in always-loaded doctrine, on every task: the region's words,
 * which `check` measures. It reports; a repository that declares `"fails": true` holds it.
 */
export const DEFAULT_CORE_BUDGET_WORDS = 4500;

/** Keys earlier builds wrote or read, which nothing reads now: refused, so a setting never silently stops applying. */
const RETIRED = ['harness', 'rooms', 'switchedOff', 'domain', 'remote', 'coreBudgetBytes'];

function parseJson<T>(file: string, text: string): T {
  try {
    return JSON.parse(text) as T;
  } catch (error) {
    throw new DaorisError(`${file} is not valid JSON — ${(error as Error).message}`);
  }
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

function checkCoreBudget(value: unknown): Manifest['coreBudget'] {
  if (value === undefined) return { words: DEFAULT_CORE_BUDGET_WORDS, fails: false };
  const { words, fails } = isRecord(value) ? value : ({} as Record<string, unknown>);
  if (!isRecord(value) || Object.keys(value).some((key) => key !== 'words' && key !== 'fails')
    || !(typeof words === 'number' && Number.isInteger(words) && words > 0) || (fails !== undefined && typeof fails !== 'boolean')) {
    throw new DaorisError(`${MANIFEST_FILE}'s coreBudget is ${JSON.stringify(value)} — it is { "words": <a whole number above zero>, "fails": true or false }`);
  }
  return { words, fails: fails === true };
}

/** A keep is a reason and the canon file's digest it is judged against; one without either is refused, never honoured half. */
function checkKept(declared: unknown): Manifest['kept'] {
  if (declared === undefined || declared === null) return undefined;
  const isKeep = (keep: unknown): boolean => {
    const { reason, canon } = (isRecord(keep) ? keep : {}) as Record<string, unknown>;
    return typeof reason === 'string' && reason.trim() !== '' && typeof canon === 'string' && /^[0-9a-f]{64}$/.test(canon);
  };
  if (!isRecord(declared) || !Object.values(declared).every(isKeep)) {
    throw new DaorisError(`${MANIFEST_FILE} declares kept as ${JSON.stringify(declared)} — it is a map from a canonical file to why this `
      + "repository keeps its own text and the canon file's digest it was judged against: "
      + '{ "rules/<name>.md": { "reason": "<why>", "canon": "<sha256>" } }, as \'daoris reconcile\' gives it');
  }
  return declared as Manifest['kept'];
}

export function readManifest(root: string): Manifest {
  const file = join(root, MANIFEST_FILE);
  if (!existsSync(file)) throw new DaorisError(`no ${MANIFEST_FILE} in '${root}' — run 'daoris init' first`);
  const parsed = parseJson<Record<string, unknown>>(file, readText(file));
  if (!isRecord(parsed)) throw new DaorisError(`${MANIFEST_FILE} is not a JSON object`);
  const retired = RETIRED.find((key) => key in parsed);
  if (retired) throw new DaorisError(`${MANIFEST_FILE} has '${retired}', which no daoris reads now: take it out`);
  if (parsed.target !== undefined && parsed.target !== TARGET) {
    throw new DaorisError(`${MANIFEST_FILE}'s target is ${JSON.stringify(parsed.target)}, and daoris writes into ${TARGET} only: take it out`);
  }
  if (typeof parsed.source !== 'string' || !parsed.source) throw new DaorisError(`${MANIFEST_FILE} has no 'source'`);
  const packs = parsed.packs ?? [];
  if (!Array.isArray(packs) || packs.some((pack) => typeof pack !== 'string')) {
    throw new DaorisError(`${MANIFEST_FILE}'s packs is ${JSON.stringify(packs)} — it is a list of pack names`);
  }
  const kept = checkKept(parsed.kept);
  return {
    source: parsed.source,
    packs: packs as string[],
    coreBudget: checkCoreBudget(parsed.coreBudget),
    ...(kept ? { kept } : {}),
    documents: checkDocuments(parsed.documents),
  };
}

export function writeManifest(root: string, manifest: Record<string, unknown>): void {
  writeTextAtomic(join(root, MANIFEST_FILE), `${JSON.stringify(manifest, null, 2)}\n`);
}

export function readLock(root: string): Lock | null {
  const file = join(root, LOCK_FILE);
  if (!existsSync(file)) return null;
  const lock = parseJson<Partial<Lock> | null>(file, readText(file));
  if (!isRecord(lock)) throw new DaorisError(`${LOCK_FILE} is not a lock — it is not a JSON object`);
  // Read as version 1, a lock of another version would be checked and rewritten by rules it does not follow.
  if (lock.version !== LOCK_VERSION) {
    const said = lock.version === undefined ? 'no version' : `version ${JSON.stringify(lock.version)}`;
    throw new DaorisError(`${LOCK_FILE} has ${said}, and this daoris reads only version ${LOCK_VERSION} — nothing was changed.\n`
      + "  Run the daoris that wrote it (its manifest's 'source' names it).", 1);
  }
  if (!Array.isArray(lock.entries)) throw new DaorisError(`${LOCK_FILE} has no 'entries' list — it is damaged; 'daoris sync' writes it again`);
  return lock as Lock;
}

/** The canon digest a lock names, or a refusal: a lock with none is in front of this daoris, and `sync` writes one. */
export function lockedDigest(lock: Lock): string {
  const digest = (lock as Partial<Lock>).canonDigest;
  if (typeof digest !== 'string' || digest.length === 0) throw new DaorisError(`${LOCK_FILE}: the lock predates its digest: run daoris sync`, 1);
  return digest;
}

/** Entries sorted by target and the shape fixed, so the lock diffs cleanly: a reviewer sees what moved, not a reshuffle. */
export function writeLock(root: string, lock: Lock): void {
  const sorted = {
    version: LOCK_VERSION,
    canonVersion: lock.canonVersion,
    canonDigest: lock.canonDigest,
    source: lock.source,
    entries: [...lock.entries].sort((a, b) => compareOrdinal(a.target, b.target)),
    index: lock.index,
  };
  writeTextAtomic(join(root, LOCK_FILE), `${JSON.stringify(sorted, null, 2)}\n`);
}

/** The lock is the authority on what is canonical: anything absent here is local. */
export function lockIndex<T extends { target: string }>(lock: { entries: readonly T[] } | null | undefined): Map<string, T> {
  return new Map((lock?.entries ?? []).map((entry) => [entry.target, entry] as const));
}
