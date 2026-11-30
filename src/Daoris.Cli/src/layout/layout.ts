// Where a repository's doctrine sits: one layout, and the paths a manifest may declare.

import { existsSync, readdirSync, rmdirSync, statSync } from 'node:fs';
import { dirname, posix, resolve, sep, win32 } from 'node:path';
import { DaorisError } from '../platform/errors.ts';

/** The folder the on-demand tiers (knowledge, skills) and their index are written into. */
export const TARGET = '.claude';

/** The always-loaded rules are a marked region of this file, which every agent reads. */
export const REGION = { file: 'AGENTS.md', name: 'rules' } as const;

/** A skill is a folder whose entry file is this one; its frontmatter is what the agent matches on. */
export const SKILL_ENTRY = 'SKILL.md';

/**
 * The smallest limit an agent puts on a repository's instruction files: codex reads 32,768 bytes of the project chain, root
 * first. `check` reports against it and never fails on it: a size is a judgement.
 */
export const INSTRUCTION_LIMIT = 32768;

/** A declared path as the manifest and the lock spell it: forward slashes, no `./`, no trailing slash. */
export function declared(path: string): string {
  return path.replace(/\\/g, '/').replace(/^(\.\/)+/, '').replace(/\/+$/, '');
}

/** Whether a declared path leaves the repository: absolute on either platform, or climbing out. */
export function escapes(path: string): boolean {
  if (posix.isAbsolute(path) || win32.isAbsolute(path) || /^[A-Za-z]:/.test(path)) return true;
  const normal = posix.normalize(path);
  return normal === '..' || normal.startsWith('../');
}

/** Whether `child` is `parent` or sits below it, both declared paths. */
export const within = (child: string, parent: string): boolean => child === parent || child.startsWith(`${parent}/`);

/** The path a lock entry names, or a refusal: every write and delete resolves inside the folder that declares it. */
export function contained(root: string, base: string, rel: string): string {
  const inside = resolve(root, base);
  const full = resolve(root, base, rel);
  if (full !== inside && !full.startsWith(inside + sep)) {
    throw new DaorisError(`'${rel}' resolves outside ${base || '.'}/ — refusing to touch it.\n`
      + '  daoris only ever writes inside the folder it declares; a lock entry that escapes it means daoris.lock is corrupt '
      + 'or has been tampered with');
  }
  return full;
}

/** A file, and not a folder or nothing. */
export function isFile(abs: string): boolean {
  try {
    return statSync(abs).isFile();
  } catch {
    return false;
  }
}

/** Remove the folders a delete emptied, from the file's own up, never at or above the repository root. */
export function pruneEmpty(root: string, deleted: readonly string[]): void {
  const top = resolve(root);
  for (const file of deleted) {
    let dir = dirname(file);
    while (dir !== top && dir.startsWith(top + sep) && existsSync(dir) && !readdirSync(dir).length) {
      rmdirSync(dir);
      dir = dirname(dir);
    }
  }
}
