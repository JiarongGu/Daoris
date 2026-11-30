import type { CommandArgs } from '../platform/types.ts';
import type { Lock, Manifest } from './records.ts';
import type { ExitCode } from '../platform/errors.ts';
import { existsSync } from 'node:fs';
import { isAbsolute, join, relative, resolve, sep } from 'node:path';
import { readText, sha256, writeTextAtomic } from '../platform/fsx.ts';
import { frontmatterEnd, stripHeader } from './document.ts';
import { resolveCanonRoot } from './canon.ts';
import { lockIndex, readLock, readManifest } from './config.ts';
import { canonVersionAt, refuseNewerLock } from './lockversion.ts';
import { spanBody } from './tierrender.ts';
import { declared, TARGET } from '../layout/layout.ts';
import { DaorisError } from '../platform/errors.ts';

/** A canonical file's edit, ready to go back: the canon file it belongs to, and the body this repository holds. */
interface Promotion {
  target: string;
  source: string;
  body: string;
  /** The body came out of the region, so it carries no frontmatter of its own. */
  span: boolean;
}

/** Writes a promotion into the canon, keeping the canon file's own frontmatter where the body came out of the region. */
function writePromotion(canonRoot: string, { source, body, span }: Promotion): void {
  if (!existsSync(canonRoot)) throw new DaorisError(`no canon at '${canonRoot}'`);
  const canonFile = canonPath(canonRoot, source);
  if (!span) {
    writeTextAtomic(canonFile, body);
    return;
  }
  const held = existsSync(canonFile) ? readText(canonFile) : '';
  const end = frontmatterEnd(held);
  writeTextAtomic(canonFile, `${end === -1 ? '' : `${held.slice(0, end)}\n`}${body}\n`);
}

/** The promotion of one file, named by its path under the target, its canonical target, or the target's own. */
function promotionOf({ root, lock, file }: { root: string; lock: Lock | null; file: string }): Promotion {
  const locked = lockIndex(lock);
  const path = declared(file);
  const normalized = path.startsWith(`${TARGET}/`) ? path.slice(TARGET.length + 1) : path;
  const named = locked.has(normalized)
    ? [locked.get(normalized)!]
    : [...locked.values()].filter((candidate) => candidate.target.endsWith(`/${normalized}`));
  if (named.length > 1) {
    throw new DaorisError(`'${file}' names more than one canonical file: ${named.map((candidate) => candidate.target).join(', ')} — `
      + 'give the path of the one to upstream');
  }
  const entry = named[0];
  if (!entry) throw new DaorisError(`'${file}' is not canonical in this repo — it is local, so there is nothing to upstream`);
  canonPath(resolve(sep, 'canon'), entry.source);

  if (entry.in) {
    const body = spanBody(root, entry);
    if (body === null) {
      throw new DaorisError(`'${file}' is canonical here but is not in the doctrine region of ${entry.in} —\n`
        + "  run 'daoris sync' to put it back, then edit it there.");
    }
    return { target: entry.target, source: entry.source, body, span: true };
  }
  const copy = join(root, TARGET, entry.target);
  if (!existsSync(copy)) {
    throw new DaorisError(`${entry.target} is canonical here but absent from ${TARGET}/ — run 'daoris sync' to put it back, then edit it there.`);
  }
  return { target: entry.target, source: entry.source, body: stripHeader(readText(copy)), span: false };
}

/** A lock's `source` resolved inside the canon, or a refusal: a crafted entry must not reach a file outside it. */
function canonPath(canonRoot: string, source: string): string {
  const base = resolve(canonRoot);
  const canonFile = resolve(base, source);
  if (!canonFile.startsWith(base + sep)) {
    throw new DaorisError(`'${source}' resolves outside the canon — refusing to write it.\n`
      + '  a lock entry whose source escapes the canon means daoris.lock is corrupt or has been tampered with');
  }
  return canonFile;
}

/** Every canonical file whose text here differs from what the lock says was written. */
function promotionsAll({ root, lock }: { root: string; lock: Lock | null }): Promotion[] {
  const promoted: Promotion[] = [];
  for (const entry of lock?.entries ?? []) {
    const abs = join(root, TARGET, entry.target);
    const text = entry.in ? spanBody(root, entry) : existsSync(abs) ? readText(abs) : null;
    if (text !== null && sha256(text) !== entry.sha256) promoted.push(promotionOf({ root, lock, file: entry.target }));
  }
  return promoted;
}

/** Whether the canon is inside this repository (the canon's own checkout) rather than an installed package. */
function insideCanon(root: string, canonRoot: string): boolean {
  const rel = relative(resolve(root), resolve(canonRoot));
  const parts = rel.split(/[\\/]/);
  return rel !== '' && parts[0] !== '..' && !isAbsolute(rel) && !parts.includes('node_modules');
}

/** The request's words, for the repository that keeps the shared doctrine. */
function composeRequest({ manifest, lock, promotions }: { manifest: Manifest; lock: Lock | null; promotions: readonly Promotion[] }): string {
  const title = promotions.length === 1
    ? `Take this repository's text of \`${promotions[0]!.source}\` into the shared doctrine`
    : `Take this repository's text of ${promotions.length} files into the shared doctrine`;
  const from = lock ? `\`${lock.source}\`, canon ${lock.canonVersion}` : `\`${manifest.source}\``;
  const lines = [
    title,
    '',
    `A repository that took up the shared doctrine (from ${from}) holds its own text of the canon's `
      + `${promotions.length === 1 ? 'file' : 'files'} below, and proposes it: it was found where the doctrine is used. `
      + 'Judge each as that: take it, take part of it, or decline with the reason. A rule held in an instruction file '
      + "carries its body alone, so the canon's own frontmatter stays as it is.",
    '',
  ];
  for (const promotion of promotions) {
    lines.push(`**\`${promotion.source}\`**, its \`${promotion.target}\` there:`, '', '~~~~markdown', promotion.body.trimEnd(), '~~~~', '');
  }
  lines.push('Why it was changed there: <say what was found that this text answers>');
  return `${lines.join('\n')}\n`;
}

/**
 * `daoris upstream <file> | --all`. Outside the canon's own checkout it prints the request's words and writes nothing; inside
 * that checkout it writes the edit into `canon/`.
 */
export function commandUpstream({ root, argv, write, packageRoot }: CommandArgs): ExitCode {
  const canonRoot = resolveCanonRoot(packageRoot);
  const lock = readLock(root);
  const carried = canonVersionAt(canonRoot);
  if (carried !== null) refuseNewerLock(lock, carried, ['upstream', ...argv]);

  const all = argv.includes('--all');
  const file = argv.find((arg) => !arg.startsWith('--'));
  if (!all && !file) throw new DaorisError('usage: daoris upstream <file> | daoris upstream --all');
  const manifest = readManifest(root);
  const promotions = all ? promotionsAll({ root, lock }) : [promotionOf({ root, lock, file: file! })];
  if (!promotions.length) {
    write('daoris: nothing to upstream — no canonical file differs from the lock');
    return 0;
  }

  if (!insideCanon(root, canonRoot)) {
    write('daoris: nothing was written; the request below is for the repository that keeps the shared doctrine '
      + `(${lock?.source ?? manifest.source}) — publish it there, or hand it to its owner`);
    write('');
    write(composeRequest({ manifest, lock, promotions }).trimEnd());
    return 0;
  }

  for (const promotion of promotions) writePromotion(canonRoot, promotion);
  for (const result of promotions) write(`  ${result.target} -> canon ${result.source}`);
  write(`daoris: promoted ${promotions.length} file(s)`);
  write("daoris: review and commit them in the canon repo, then 'daoris sync' here");
  return 0;
}
