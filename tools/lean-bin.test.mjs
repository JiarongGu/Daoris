// src/LeanBin.props: a development build on Windows keeps only this machine's runtime assets, English satellites and hard-links
// what it copies. The environment a Daoris copy builds in is a session's account env, which has no `OS` variable (Hal offers
// `SystemRoot` and the host's profile and program folders, docs/rebuild/46-thin-window.md), so the setting must not read it.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const project = join(root, 'src', 'Daoris.Kernel', 'Daoris.Kernel.csproj');
const isWindows = process.platform === 'win32';

function evaluate(env, ...extra) {
  const names = ['DaorisLeanBin', 'SatelliteResourceLanguages', 'CreateHardLinksForCopyLocalIfPossible',
    'CreateHardLinksForCopyFilesToOutputDirectoryIfPossible', 'CreateHardLinksForCopyAdditionalFilesIfPossible'];
  const out = execFileSync('dotnet', ['msbuild', project, '--disable-build-servers', '-nologo',
    `-getProperty:${names.join(',')}`, ...extra], { env, encoding: 'utf8', cwd: root });
  return JSON.parse(out).Properties;
}

function environment(drop) {
  const env = { ...process.env };
  for (const key of Object.keys(env)) {
    if (drop.includes(key.toUpperCase())) delete env[key];
  }
  return env;
}

test('a development build on Windows is lean when the environment has no OS variable', { skip: !isWindows }, () => {
  const properties = evaluate(environment(['OS', 'CI']));
  assert.equal(properties.DaorisLeanBin, 'true');
  assert.equal(properties.SatelliteResourceLanguages, 'en');
  assert.equal(properties.CreateHardLinksForCopyLocalIfPossible, 'true');
  assert.equal(properties.CreateHardLinksForCopyFilesToOutputDirectoryIfPossible, 'true');
  assert.equal(properties.CreateHardLinksForCopyAdditionalFilesIfPossible, 'true');
});

test('a development build is lean with the OS variable a desktop has', { skip: !isWindows }, () => {
  const env = { ...environment(['OS', 'CI']), OS: 'Windows_NT' };
  assert.equal(evaluate(env).DaorisLeanBin, 'true');
});

test('a stamp, a full-bin request and a CI run take every asset', { skip: !isWindows }, () => {
  const env = environment(['OS', 'CI']);
  assert.notEqual(evaluate(env, '-p:DaorisStamp=true').DaorisLeanBin, 'true');
  assert.notEqual(evaluate(env, '-p:DaorisFullBin=true').DaorisLeanBin, 'true');
  assert.notEqual(evaluate({ ...env, CI: 'true' }).DaorisLeanBin, 'true');
});

// A hard link needs one volume, and a package's files come from the NuGet cache, which can sit on another one (a copy under D: with
// the cache under C:), so each such file would be copied whole into every project's output. The build stages them once on the
// tree's own volume and its copy links from there.
test('a package file from another volume is copied from the tree, where a link can be made', { skip: !isWindows }, () => {
  const capture = join(root, 'src', 'Daoris.Capture', 'Daoris.Capture.csproj');
  const out = execFileSync('dotnet', ['msbuild', capture, '--disable-build-servers', '-nologo', '-restore',
    '-t:ResolveAssemblyReferences;DaorisLeanStage', '-getItem:ReferenceCopyLocalPaths'],
  { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 26 });
  const paths = JSON.parse(out).Items.ReferenceCopyLocalPaths.map((item) => item.FullPath);
  assert.ok(paths.some((path) => path.endsWith('e_sqlite3.dll')), 'the native SQLite library is a copy-local file');
  const volume = (path) => resolve(path).slice(0, 2).toUpperCase();
  assert.deepEqual(paths.filter((path) => volume(path) !== volume(root)), []);
});
