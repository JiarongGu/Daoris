// Links, and links held as text: a path daoris writes is never written through one.
//
// Writing beside and renaming would replace a link with a copy of what it pointed at, and on a checkout without links
// (`core.symlinks=false`) a link is a text file holding its target, so appending to it is read by git as the link's new
// target. Refused, never guessed at: the refusal names both answers and leaves the choice to the repository.

import type { LinkProblem } from '../doctrine/records.ts';
import { existsSync, lstatSync, readFileSync } from 'node:fs';
import { join, posix } from 'node:path';
import { compareOrdinal } from '../platform/fsx.ts';
import { hasImport } from '../doctrine/region.ts';
import { isFile } from './layout.ts';

type Kind = 'link' | 'folder' | 'file' | 'none';

function kindOf(root: string, rel: string): Kind {
  try {
    const stat = lstatSync(join(root, rel));
    if (stat.isSymbolicLink()) return 'link';
    return stat.isDirectory() ? 'folder' : 'file';
  } catch {
    return 'none';
  }
}

/** A file's whole text when it is one path-like token, which is what a link checked out as text holds. */
function token(root: string, rel: string): string | null {
  let text: string;
  try {
    text = readFileSync(join(root, rel), 'utf8').replace(/^﻿/, '').trim();
  } catch {
    return null;
  }
  if (!text || text.length > 255 || /\s/.test(text) || /^[@#<>!\[\-*|`]/.test(text)) return null;
  return text;
}

function heldAsText(root: string, rel: string): boolean {
  const held = token(root, rel);
  if (held === null) return false;
  const name = posix.basename(rel);
  const partner = name === 'CLAUDE.md' ? 'AGENTS.md' : name === 'AGENTS.md' ? 'CLAUDE.md' : null;
  return held === partner || /^\.\.?\//.test(held) || existsSync(join(root, posix.dirname(rel), held));
}

const above = (rel: string): string[] => {
  const parts = rel.split('/');
  return parts.slice(0, -1).map((_, at) => parts.slice(0, at + 1).join('/'));
};

/**
 * The links among `files` (written), `folders` (written into) and `pairs` (files read as well as written), and every folder
 * above them: a link at a path, a file where a folder goes, or a link held as text.
 */
export function linkProblems(
  root: string,
  { files = [], folders = [], pairs = [] }:
  { files?: readonly string[]; folders?: readonly string[]; pairs?: readonly string[] },
): LinkProblem[] {
  const found = new Map<string, LinkProblem>();
  const flag = (path: string, kind: LinkProblem['kind']) => {
    if (!found.has(path)) found.set(path, { path, kind });
  };
  const folderAt = (rel: string) => {
    const kind = kindOf(root, rel);
    if (kind === 'link') flag(rel, 'link');
    else if (kind === 'file') flag(rel, token(root, rel) !== null && /[./]/.test(token(root, rel)!) ? 'text' : 'file');
  };

  for (const rel of [...files, ...folders, ...pairs]) for (const up of above(rel)) folderAt(up);
  for (const rel of folders) folderAt(rel);
  for (const rel of [...files, ...pairs]) if (kindOf(root, rel) === 'link') flag(rel, 'link');
  for (const rel of pairs) if (kindOf(root, rel) === 'file' && heldAsText(root, rel)) flag(rel, 'text');

  return [...found.values()].sort((a, b) => compareOrdinal(a.path, b.path));
}

/** `CLAUDE.md` when it holds text of its own and no import of AGENTS.md: Claude Code reads it and then not the brief. */
export function hiddenBrief(root: string): string | null {
  const file = join(root, 'CLAUDE.md');
  if (!isFile(file) || kindOf(root, 'CLAUDE.md') !== 'file' || heldAsText(root, 'CLAUDE.md')) return null;
  const text = readFileSync(file, 'utf8');
  return text.trim() && !hasImport(text, 'AGENTS.md') ? 'CLAUDE.md' : null;
}

/** A refusal's words for one problem. */
export function describeLink(problem: LinkProblem): string {
  const brief = posix.basename(problem.path) === 'CLAUDE.md';
  switch (problem.kind) {
    case 'link':
      return `${problem.path} is a link. daoris never writes through one: writing beside and renaming would replace it with a `
        + 'copy of what it points at, and git would record the link turned into a file. '
        + (brief ? 'Take it out, or make it a real file: Claude Code reads AGENTS.md where there is no CLAUDE.md'
          : 'A real file or a folder works on every checkout')
        + "; the choice is this repository's";
    case 'text':
      return `${problem.path} looks like a link checked out as text (core.symlinks=false); an agent that reads it reads a path`
        + (brief ? ', and a CLAUDE.md hides AGENTS.md from Claude Code. Take it out' : '. A real file or a folder works on every checkout')
        + " — the choice is this repository's";
    case 'file':
      return `${problem.path} is a file where daoris writes a folder. Move it aside; what goes there is this repository's choice`;
  }
}
