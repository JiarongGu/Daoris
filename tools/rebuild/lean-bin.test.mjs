// src/LeanBin.props: a development build on Windows keeps only this machine's runtime assets, English satellites and hard-links
// what it copies. A copy Daoris builds in has the environment of a session's account (or, for a check, of a program the repository
// declares, the host supplying the environment), and neither is promised an `OS` variable (docs/rebuild/46-thin-window.md), so the setting must not read it. The opt-outs
// tested here are the stamp, a full-bin request and a CI run.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { lstatSync, readdirSync } from 'node:fs';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { fixture } from './fixture.ts';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const project = join(root, 'src', 'Daoris.Kernel', 'Daoris.Kernel.csproj');
const isWindows = process.platform === 'win32';
const volume = (path) => resolve(path).slice(0, 2).toUpperCase();

function evaluate(env, ...extra) {
  const names = ['DaorisLeanBin', 'SatelliteResourceLanguages', 'CreateHardLinksForCopyLocalIfPossible',
    'CreateHardLinksForCopyFilesToOutputDirectoryIfPossible', 'CreateHardLinksForAdditionalFilesIfPossible', 'NETCoreSdkRuntimeIdentifier'];
  const out = execFileSync('dotnet', ['msbuild', project, '--disable-build-servers', '-nologo',
    `-getProperty:${names.join(',')}`, ...extra], { env, encoding: 'utf8', cwd: root });
  return JSON.parse(out).Properties;
}

function items(csproj, targets, kinds, extra = []) {
  const out = execFileSync('dotnet', ['msbuild', join(root, csproj), '--disable-build-servers', '-nologo', '-restore',
    `-t:${targets}`, `-getItem:${kinds.join(',')}`, ...extra], { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 27 });
  return JSON.parse(out).Items;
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
  // The SDK's copy of a Content or None item (PreserveNewest) reads this one, not CopyAdditionalFiles.
  assert.equal(properties.CreateHardLinksForAdditionalFilesIfPossible, 'true');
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
// the cache under C:). The build stages them once on the tree's own volume, from its own copy step, so a build's output links them.
// The build goes into a fresh artifacts folder, so what is judged is what this invocation made: not a Release or full-bin build left
// in the checkout's own bin, nor the output of the solution build that ran before the kit.
test('a normal build of Capture lays the one native SQLite library of this machine, linked', { skip: !isWindows }, () => {
  const rid = evaluate(environment(['OS', 'CI'])).NETCoreSdkRuntimeIdentifier;
  assert.ok(rid, 'the SDK has a runtime identifier');
  const artifacts = fixture('lean-capture');
  execFileSync('dotnet', ['build', join(root, 'src', 'Daoris.Capture', 'Daoris.Capture.csproj'), '--disable-build-servers', '-nologo',
    '-v:q', '--artifacts-path', artifacts], { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 27 });
  // The output directory is the build's own (an artifacts layout puts a configuration folder in it), not a guess at its shape.
  const outDir = execFileSync('dotnet', ['msbuild', join(root, 'src', 'Daoris.Capture', 'Daoris.Capture.csproj'),
    '--disable-build-servers', '-nologo', '-getProperty:OutDir', `-p:ArtifactsPath=${artifacts}`],
  { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root }).trim();
  const bin = resolve(root, outDir);
  assert.ok(bin.startsWith(resolve(artifacts)), `${bin} is under the fresh artifacts folder`);
  const files = readdirSync(bin, { recursive: true, withFileTypes: true }).filter((entry) => entry.isFile())
    .map((entry) => join(entry.parentPath, entry.name));
  const relatives = files.map((path) => relative(bin, path));
  assert.deepEqual(nativeSqlite(relatives), [`runtimes/${rid}/native/e_sqlite3.dll`], 'the one native SQLite library, in this machine\'s place');
  for (const path of files.filter((path) => basename(path) === 'e_sqlite3.dll')) assert.ok(lstatSync(path).nlink > 1, `${path} is a link to the one copy`);
  assert.deepEqual(foreignRuntimes(relatives, rid), [], 'no runtime of another platform');
});

// Every e_sqlite3.dll of an output, as a path relative to it with `/`: the whole list is compared, so a misplaced or a second one fails.
function nativeSqlite(paths) {
  return paths.map((path) => path.replaceAll('\\', '/')).filter((path) => path.split('/').pop() === 'e_sqlite3.dll');
}

test('a misplaced or repeated native SQLite library is not the one expected', () => {
  const expected = ['runtimes/win-x64/native/e_sqlite3.dll'];
  assert.deepEqual(nativeSqlite(['runtimes\\win-x64\\native\\e_sqlite3.dll', 'Daoris.Capture.dll']), expected);
  assert.notDeepEqual(nativeSqlite(['debug/misplaced/win-x64/native/e_sqlite3.dll']), expected);
  assert.notDeepEqual(nativeSqlite(['runtimes/win-x64/native/e_sqlite3.dll', 'other/e_sqlite3.dll']), expected);
  assert.notDeepEqual(nativeSqlite(['Daoris.Capture.dll']), expected);
});

// The output sits under a configuration folder (`debug/runtimes/...` in an artifacts layout), so the `runtimes` segment is found
// wherever it is, and the identifier after it is judged.
function foreignRuntimes(paths, rid) {
  return paths.filter((path) => {
    const parts = path.split(/[\\/]/);
    const at = parts.indexOf('runtimes');
    return at >= 0 && ![rid, 'win', 'any'].includes(parts[at + 1]);
  });
}

test('a runtime of another platform is found under a configuration folder', () => {
  const foreign = ['debug/runtimes/linux-x64/native/libe_sqlite3.so', 'debug\\runtimes\\osx-arm64\\native\\libe_sqlite3.dylib',
    'runtimes/win-x86/native/e_sqlite3.dll'];
  assert.deepEqual(foreignRuntimes(foreign, 'win-x64'), foreign);
  const kept = ['debug/runtimes/win-x64/native/e_sqlite3.dll', 'debug/runtimes/win/lib/net8.0/x.dll', 'debug/runtimes/any/lib/y.dll', 'debug/Daoris.Capture.dll'];
  assert.deepEqual(foreignRuntimes(kept, 'win-x64'), []);
  assert.deepEqual(foreignRuntimes(['debug/runtimes/win-arm64/native/e_sqlite3.dll'], 'win-arm64'), []);
});

// The package files that a project lists as Content or None (the web view's loaders, the xUnit runner) take another path than the
// copy-local ones: the lean setting must filter and stage them too.
test('the desktop and its tests lay only this machine\'s web view loader', { skip: !isWindows }, () => {
  const rid = evaluate(environment(['OS', 'CI'])).NETCoreSdkRuntimeIdentifier;
  for (const csproj of ['src/Daoris.Desktop/Daoris.Desktop.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const content = items(csproj, 'AssignTargetPaths', ['ContentWithTargetPath']).ContentWithTargetPath
      .filter((item) => item.CopyToOutputDirectory && /WebView2Loader\.dll$/.test(item.FullPath))
      .map((item) => item.TargetPath.replaceAll('\\', '/'));
    assert.deepEqual(content, [`runtimes/${rid}/native/WebView2Loader.dll`], csproj);
  }
});

test('a file copied into an output is on the tree\'s volume, or a link cannot be made', { skip: !isWindows }, () => {
  for (const csproj of ['tests/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const copied = copiedItems(csproj);
    assert.ok(copied.length > 0, csproj);
    assert.deepEqual(copied.filter((item) => volume(item.FullPath) !== volume(root)).map((item) => item.FullPath), [], csproj);
  }
});

// A copy Daoris builds sits at <home>/copies/<32 hex>/, and a plain `git worktree remove` fails on a path of 260 characters or more
// (note 55, item 35). The copy root allowed for is 100 characters (a home of up to 60, `copies/`, 32 hex, a slash), so every
// staged file stays within 150 of the tree root. Each source keeps its own staged file: no two sources share one.
const stagedBound = 150;

test('every staged file of both targets is within the bound that leaves room for a copy root, one per source', { skip: !isWindows }, () => {
  const store = join(root, 'obj', 'lean-store') + '\\';
  const inStore = (path) => path.toLowerCase().startsWith(store.toLowerCase());
  const off = (path) => volume(path) !== volume(root);
  const isForeignPath = (path, rid) => foreignRuntimes([path.replaceAll('\\', '/')], rid).length > 0;
  const rid = evaluate(environment(['OS', 'CI'])).NETCoreSdkRuntimeIdentifier;
  for (const csproj of ['src/Daoris.Host/Daoris.Host.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const full = ['-p:DaorisFullBin=true'];
    const originalLocal = (items(csproj, 'ResolveReferences', ['ReferenceCopyLocalPaths'], full).ReferenceCopyLocalPaths ?? [])
      .map((item) => item.FullPath).filter(off);
    const originalCopied = copiedItems(csproj, ...full).filter((item) => off(item.FullPath) && !isForeign(item, rid)).map((item) => item.FullPath);
    const stagedLocal = (items(csproj, 'ResolveReferences;DaorisLeanStage', ['ReferenceCopyLocalPaths']).ReferenceCopyLocalPaths ?? [])
      .map((item) => item.FullPath).filter(inStore);
    const stagedCopied = copiedItems(csproj).map((item) => item.FullPath).filter(inStore);
    for (const [label, original, staged, exact] of [['copy-local', originalLocal, stagedLocal, false], ['content', originalCopied, stagedCopied, true]]) {
      // Each staged path belongs to one source, and each source to one staged path: a source's own name is kept, nothing is shared.
      const owner = new Map();
      for (const source of original) {
        const path = stagedPathOf(source);
        if (!path) continue;
        assert.ok(!owner.has(path.toLowerCase()) || owner.get(path.toLowerCase()) === source.toLowerCase(), `${csproj} ${label}: two sources share ${path}`);
        owner.set(path.toLowerCase(), source.toLowerCase());
      }
      for (const path of staged) {
        const length = relative(root, path).length;
        assert.ok(length <= stagedBound, `${csproj} ${label}: ${path} is ${length} characters from the tree root, over ${stagedBound}`);
        const source = owner.get(path.toLowerCase());
        assert.ok(source, `${csproj} ${label}: ${path} has no source`);
        assert.equal(basename(path).toLowerCase(), basename(source), 'a staged file keeps its own name');
      }
      if (exact) assert.deepEqual([...new Set(staged.map((path) => path.toLowerCase()))].sort(),
        [...new Set(original.map((source) => stagedPathOf(source)?.toLowerCase()).filter(Boolean))].sort(), `${csproj}: each source of ${label} is staged`);
      // A copy-local list also drops the other languages' satellites, so there only a source's presence is judged.
      else assert.ok(original.length === 0 || staged.length > 0, `${csproj}: the copy-local sources off the tree's volume are staged`);
    }
  }
});

// Where the props stage a package file: under the package root's own relative path, or `abs` for a file outside the cache.
function stagedPathOf(source) {
  const cache = process.env.NUGET_PACKAGES ?? join(process.env.USERPROFILE ?? '', '.nuget', 'packages');
  const under = relative(cache, source);
  return under.startsWith('..') || /^[A-Za-z]:/.test(under) ? null : join(root, 'obj', 'lean-store', 'pkg', under);
}

// A staged package file must not be listed twice by the SDK's publish (NETSDK1152): the plain publish of the host succeeds.
test('the host publishes under the lean build, each SQLite file once', { skip: !isWindows }, () => {
  const out = fixture('lean-publish');
  execFileSync('dotnet', ['publish', join(root, 'src', 'Daoris.Host'), '-c', 'Release', '--disable-build-servers', '-nologo', '-v:q', '-o', out],
    { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 27 });
  const files = readdirSync(out, { recursive: true }).map((path) => path.replaceAll('\\', '/'));
  assert.ok(files.includes('Microsoft.Data.Sqlite.dll'));
  const rid = evaluate(environment(['OS', 'CI'])).NETCoreSdkRuntimeIdentifier;
  assert.deepEqual(nativeSqlite(files), [`runtimes/${rid}/native/e_sqlite3.dll`]);
});

// What a project copies, as kind and place in the output, with the full file for the volume check.
function copiedItems(csproj, ...extra) {
  const all = items(csproj, 'AssignTargetPaths', ['ContentWithTargetPath', '_NoneWithTargetPath'], extra);
  return ['ContentWithTargetPath', '_NoneWithTargetPath'].flatMap((kind) => (all[kind] ?? [])
    .filter((item) => item.CopyToOutputDirectory).map((item) => ({ kind, target: item.TargetPath.replaceAll('\\', '/'), FullPath: item.FullPath })));
}

const shape = (list) => list.map((item) => `${item.kind} ${item.target}`).sort();
const isForeign = (item, rid) => foreignRuntimes([item.target], rid).length > 0;

// The lean build must change what is copied only by the foreign runtimes: every other Content and None item (the xUnit runner and
// its adapter among them) keeps its kind and its place. The unfiltered project, built as a full-bin request, is the expectation.
test('a lean build drops only the foreign runtimes from what a project copies, and keeps each kind and place', { skip: !isWindows }, () => {
  const rid = evaluate(environment(['OS', 'CI'])).NETCoreSdkRuntimeIdentifier;
  for (const csproj of ['tests/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const full = copiedItems(csproj, '-p:DaorisFullBin=true');
    const expected = shape(full.filter((item) => !isForeign(item, rid)));
    assert.ok(expected.some((entry) => entry.startsWith('_NoneWithTargetPath ') && entry.endsWith('.dll')), `${csproj} lists a runner adapter as None`);
    assert.ok(expected.includes('ContentWithTargetPath xunit.runner.json'), `${csproj} lists the runner settings as Content`);
    assert.deepEqual(shape(copiedItems(csproj)), expected, csproj);
  }
});
