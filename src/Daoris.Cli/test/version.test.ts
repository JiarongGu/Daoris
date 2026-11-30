import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { readText } from '../src/platform/fsx.ts';
import { cliSource } from './_sources.ts';

// package.json and the sources are this package's; the canon, the manifest and
// the README belong to the workspace two levels up.
const cliRoot = dirname(dirname(fileURLToPath(import.meta.url)));
const repoRoot = dirname(dirname(cliRoot));
const read = (rel: string) => readText(join(repoRoot, rel));
const readCli = (rel: string) => readText(join(cliRoot, rel));
const version = () => JSON.parse(readCli('package.json')).version;

/** The name npm publishes the CLI under — what every shipped reference must name. */
const packageName = () => JSON.parse(readCli('package.json')).name;

/** The example family's manifests, discovered as release-prep discovers them. */
const exampleManifests = () =>
  readdirSync(join(repoRoot, 'examples'), { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => `examples/${entry.name}/daoris.json`)
    .filter((rel) => existsSync(join(repoRoot, rel)));

/**
 * The version appears in four live places, and a bump that misses one is
 * invisible until a consumer's provenance header disagrees with the canon that
 * wrote it. Dated design and plan documents are deliberately excluded: they are
 * records of a decision at its date, not statements about what ships now.
 */
test('the canon version tracks the package version', () => {
  assert.equal(JSON.parse(read('canon/canon.json')).version, version());
});

test("daoris's own manifest pins the version it is", () => {
  assert.equal(JSON.parse(read('daoris.json')).source, `${packageName()}@${version()}`);
});

test("the examples' manifests pin the version it is", () => {
  const manifests = exampleManifests();
  assert.ok(manifests.length >= 2, 'the example family should be found — this test is worthless if it is not');
  for (const rel of manifests) assert.equal(JSON.parse(read(rel)).source, `${packageName()}@${version()}`, rel);
});

test('the README install lines name the current version', () => {
  const lines = [...read('README.md').matchAll(/npx daoris@(\d+\.\d+\.\d+) [a-z]+/g)].map((m) => m[1]);
  assert.ok(lines.length >= 3, 'the README should show the pinned install lines');
  for (const ref of lines) assert.equal(ref, version());
  // And every other mention of the package at a version, the manifest example among them.
  for (const [, ref] of read('README.md').matchAll(/\bdaoris@(\d+\.\d+\.\d+)/g)) assert.equal(ref, version());
});

test('the version is a semver triple', () => {
  assert.match(version(), /^\d+\.\d+\.\d+$/);
});

/**
 * A consumer installs the CLI from npm, `daoris@<version>`. A git ref cannot run:
 * the repository's root package is a private workspace with no `bin`, and
 * no tag exists. So every shipped reference names the package npm publishes, and none the git ref —
 * a stale one would go on teaching a command that fails, and nothing would rewrite it.
 */
test('every shipped reference names the npm package, and none the git ref that cannot run', () => {
  assert.equal(packageName(), 'daoris', 'the published package is the one the references name');
  const GIT_REF = /github:[^\s"'`]*#v\d/;
  for (const rel of ['daoris.json', 'README.md', ...exampleManifests()]) {
    assert.equal(GIT_REF.test(read(rel)), false, `${rel} still names a git ref`);
  }
  assert.ok(read('README.md').includes(`npx daoris@${version()} init`));
  // By its name, in whichever module folder it sits.
  const init = readCli(`src/${cliSource('commands.ts')}`);
  assert.ok(init.includes('`daoris@${canon.version}`'), 'what init writes');
  assert.equal(GIT_REF.test(init), false, 'init must not write the git ref');
  assert.equal(/OWNER/.test(init), false, 'the placeholder must not ship');
});

