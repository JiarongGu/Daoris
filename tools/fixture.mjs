/** Scratch repositories for the tests of these tools, in a folder of this checkout that git ignores and each test empties again. */
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { after } from 'node:test';
import { pathToFileURL } from 'node:url';

export function scratch(prefix) {
  const fixtures = join(import.meta.dirname, '..', '_fixtures');
  mkdirSync(fixtures, { recursive: true });
  const dir = mkdtempSync(join(fixtures, `${prefix}-`));
  after(() => rmSync(dir, { recursive: true, force: true, maxRetries: 3 }));
  return dir;
}

export function write(dir, files) {
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(dirname(join(dir, path)), { recursive: true });
    writeFileSync(join(dir, path), text);
  }
}

// Git reads this machine's settings no more than another machine's, here and in the tools under test.
const config = join(scratch('gitconfig'), 'gitconfig');
writeFileSync(config, '[user]\n\tname = t\n\temail = t@example.invalid\n[commit]\n\tgpgsign = false\n');
Object.assign(process.env, { GIT_CONFIG_GLOBAL: config, GIT_CONFIG_SYSTEM: config, GIT_CONFIG_NOSYSTEM: '1' });
for (const key of Object.keys(process.env)) if (/^GIT_(DIR|WORK_TREE|INDEX_FILE|COMMON_DIR)$/.test(key)) delete process.env[key];

export function git(cwd, ...args) {
  const run = spawnSync('git', args, { cwd, encoding: 'utf8', windowsHide: true, timeout: 60_000 });
  assert.equal(run.status, 0, `git ${args.join(' ')}: ${run.stderr}`);
  return run.stdout;
}

export function commit(dir, message, files = {}) {
  write(dir, files);
  git(dir, 'add', '-A');
  git(dir, 'commit', '-q', '--allow-empty', '-m', message);
}

/**
 * A main checkout of one commit, a worktree of it, and a folder with two files beside them for a link to point at.
 * @param {Record<string, string>} files
 */
export function repository(files = { 'tracked.txt': 'kept\n' }) {
  const base = scratch('case'), repo = join(base, 'main'), tree = join(base, 'tree'), shared = join(base, 'shared');
  mkdirSync(repo);
  git(repo, 'init', '-q', '-b', 'main');
  commit(repo, 'one', files);
  git(repo, 'worktree', 'add', '-q', '-b', 'side', tree);
  write(shared, { 'a.txt': 'a', 'deep/b.txt': 'b' });
  return { repo, tree, shared };
}

/** The same with a submodule at `refs/x`, brought into the main checkout alone. `first` is a commit of it that checkout does not have. */
export function withSubmodule() {
  const made = repository();
  const theirs = join(made.repo, '..', 'theirs');
  mkdirSync(theirs);
  git(theirs, 'init', '-q', '-b', 'main');
  commit(theirs, 'first', { 'theirs.txt': 'first' });
  const first = git(theirs, 'rev-parse', 'HEAD').trim();
  commit(theirs, 'second', { 'theirs.txt': 'theirs' });
  git(made.repo, '-c', 'protocol.file.allow=always', 'submodule', '--quiet', 'add', '--depth', '1', pathToFileURL(theirs).href, 'refs/x');
  commit(made.repo, 'pin');
  git(made.tree, 'merge', '-q', '--ff-only', 'main');
  return { ...made, theirs, first };
}
