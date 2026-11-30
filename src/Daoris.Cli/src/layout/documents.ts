// The development documents a repository declares: roles bound to paths.
//
// The canon names its records by their job (the backlog, the decisions, the fix log) and never by their path, which is right
// for doctrine and costs every session in every adopter a search. A repository declares where each one is in its manifest's
// `documents`; `sync` renders that as the region's *Where things are* list, and `check` holds the list and the paths to the
// facts. A repository that declares nothing sees no change.

import type { DeclaredDocument, DocumentLinkProblem } from '../doctrine/records.ts';
import { statSync } from 'node:fs';
import { join, posix } from 'node:path';
import { declared, escapes, TARGET, within } from './layout.ts';
import { linkProblems } from './links.ts';
import { DaorisError } from '../platform/errors.ts';

/** The roles, in the order the list renders them. A `ceiling` role is a size limit on the brief and holds no path. */
export const ROLES: readonly { role: string; binding: 'path' | 'ceiling' }[] = [
  { role: 'brief', binding: 'ceiling' },
  { role: 'router', binding: 'path' },
  { role: 'index', binding: 'path' },
  { role: 'areas', binding: 'path' },
  { role: 'decisions', binding: 'path' },
  { role: 'backlog', binding: 'path' },
  { role: 'archive', binding: 'path' },
  { role: 'fixes', binding: 'path' },
  { role: 'changelog', binding: 'path' },
  { role: 'glossary', binding: 'path' },
  { role: 'gates', binding: 'path' },
];

/** The roles the canon's rules point at; a repository that declares documents and not these is told, never failed. */
export const RECORD_ROLES = ['backlog', 'decisions'] as const;

const FIELDS = new Set(['path', 'words', 'bytes', 'fails']);
const isObject = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

function ceilingOf(name: string, field: 'words' | 'bytes', value: unknown): number | null {
  if (value === undefined) return null;
  if (typeof value === 'number' && Number.isInteger(value) && value > 0) return value;
  throw new DaorisError(`${name} has ${field} ${JSON.stringify(value)} — a ceiling is a whole number of ${field} above zero`);
}

function checkPath(name: string, path: string): string {
  const normal = declared(path);
  if (escapes(normal)) throw new DaorisError(`${name} '${path}' leaves the repository — a document is a file or folder inside it`);
  const landed = posix.normalize(normal).replace(/\/+$/, '');
  if (landed === '' || landed === '.') throw new DaorisError(`${name} is the repository's root — a document is a file or folder inside it`);
  if (within(landed, TARGET)) throw new DaorisError(`${name} '${path}' sits inside ${TARGET}, where daoris writes the on-demand tiers`);
  return normal;
}

/** The manifest's `documents`, checked: a role nobody knows, a path that leaves, or a malformed ceiling is refused. */
export function checkDocuments(raw: unknown): DeclaredDocument[] {
  if (raw === undefined || raw === null) return [];
  if (!isObject(raw)) {
    throw new DaorisError(`daoris.json declares documents as ${JSON.stringify(raw)} — it is a map from a role to its path: `
      + '{ "decisions": "docs/DECISIONS.md", "backlog": { "path": "TASKS.md", "words": 5000 } }');
  }
  const known = ROLES.map((row) => row.role).join(', ');
  const found = new Map<string, DeclaredDocument>();
  for (const [role, value] of Object.entries(raw)) {
    const name = `daoris.json's documents.${role}`;
    const spec = ROLES.find((row) => row.role === role);
    if (!spec) throw new DaorisError(`daoris.json's documents names '${role}', which is not a role daoris knows — the roles are ${known}`);

    const shape = spec.binding === 'path' ? '{ "path": "<path>", "words": <ceiling> }' : '{ "words": <ceiling> }';
    if (spec.binding === 'ceiling' && (typeof value === 'string' || (isObject(value) && 'path' in value))) {
      throw new DaorisError(`${name} takes a ceiling and no path — the brief is this repository's own part of the root instruction file: ${shape}`);
    }
    if (typeof value === 'string') {
      found.set(role, { role, path: checkPath(name, value), words: null, bytes: null, fails: false });
      continue;
    }
    if (!isObject(value)) throw new DaorisError(`${name} is ${JSON.stringify(value)} — a document is its path, or ${shape}`);
    const extra = Object.keys(value).find((key) => !FIELDS.has(key));
    if (extra !== undefined) throw new DaorisError(`${name} has '${extra}', which is not a field — a document is its path, or ${shape}`);
    if (spec.binding === 'path' && typeof value.path !== 'string') throw new DaorisError(`${name} has no path — a document is its path, or ${shape}`);
    if (value.fails !== undefined && typeof value.fails !== 'boolean') throw new DaorisError(`${name} has fails ${JSON.stringify(value.fails)} — it is true or false`);
    found.set(role, {
      role,
      path: spec.binding === 'path' ? checkPath(name, value.path as string) : null,
      words: ceilingOf(name, 'words', value.words),
      bytes: ceilingOf(name, 'bytes', value.bytes),
      fails: value.fails === true,
    });
  }
  return ROLES.flatMap((row) => (found.has(row.role) ? [found.get(row.role)!] : []));
}

/** The declared documents that have a path, in the roles' order. */
export const declaredPaths = (documents: readonly DeclaredDocument[]): { role: string; path: string }[] =>
  documents.flatMap((doc) => (doc.path === null ? [] : [{ role: doc.role, path: doc.path }]));

export const wordCount = (text: string): number => text.split(/\s+/).filter(Boolean).length;

/** Declared documents the region would send every session through a link to, or hold as text. */
export function documentLinks(root: string, documents: readonly DeclaredDocument[]): DocumentLinkProblem[] {
  return declaredPaths(documents).flatMap(({ role, path }) =>
    linkProblems(root, { pairs: [path] }).map((problem) => ({ ...problem, role, declared: path })));
}

export function describeDocumentLink(link: DocumentLinkProblem): string {
  const head = `${link.declared}, declared as ${link.role},`;
  const where = link.path === link.declared ? '' : ` (at ${link.path})`;
  switch (link.kind) {
    case 'link':
      return `${head} is a link${where}: every session the region sends there reads through it. Declare the file it points at, or make it a file`;
    case 'text':
      return `${head} looks like a link checked out as text (core.symlinks=false)${where}: every session the region sends there reads a path. `
        + 'Declare the file itself, or make it one';
    case 'file':
      return `${head} sits below a file where a folder must be${where}. Move it aside, or declare where the document really is`;
  }
}

/** What a declared path is on disk. */
export function present(root: string, path: string): 'file' | 'folder' | null {
  try {
    const stat = statSync(join(root, path));
    return stat.isFile() ? 'file' : stat.isDirectory() ? 'folder' : null;
  } catch {
    return null;
  }
}
