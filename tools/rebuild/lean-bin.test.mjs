// src/LeanBin.props: a development build on Windows keeps only this machine's runtime assets, English satellites and hard-links
// what it copies. A copy Daoris builds in has the environment of a session's account (or, for a check, of a program the repository
// declares), and neither is promised an `OS` variable (docs/rebuild/46-thin-window.md), so the setting must not read it. The opt-outs
// tested here are the stamp, a full-bin request and a CI run.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { lstatSync, readdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const project = join(root, 'src', 'Daoris.Kernel', 'Daoris.Kernel.csproj');
const isWindows = process.platform === 'win32';
const volume = (path) => resolve(path).slice(0, 2).toUpperCase();

function evaluate(env, ...extra) {
  const names = ['DaorisLeanBin', 'SatelliteResourceLanguages', 'CreateHardLinksForCopyLocalIfPossible',
    'CreateHardLinksForCopyFilesToOutputDirectoryIfPossible', 'CreateHardLinksForAdditionalFilesIfPossible'];
  const out = execFileSync('dotnet', ['msbuild', project, '--disable-build-servers', '-nologo',
    `-getProperty:${names.join(',')}`, ...extra], { env, encoding: 'utf8', cwd: root });
  return JSON.parse(out).Properties;
}

function items(csproj, targets, kinds) {
  const out = execFileSync('dotnet', ['msbuild', join(root, csproj), '--disable-build-servers', '-nologo', '-restore',
    `-t:${targets}`, `-getItem:${kinds.join(',')}`], { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 27 });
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
test('a normal build of Capture lays the one native SQLite library of this machine, linked', { skip: !isWindows }, () => {
  const capture = join(root, 'src', 'Daoris.Capture');
  execFileSync('dotnet', ['build', join(capture, 'Daoris.Capture.csproj'), '--disable-build-servers', '-nologo', '-v:q'],
    { env: environment(['OS', 'CI']), encoding: 'utf8', cwd: root, maxBuffer: 1 << 27 });
  const bin = join(capture, 'bin');
  const found = [];
  const walk = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const path = join(dir, entry.name);
      if (entry.isDirectory()) walk(path);
      else if (entry.name === 'e_sqlite3.dll') found.push(path);
    }
  };
  walk(bin);
  assert.ok(found.length > 0, 'the native SQLite library is in the output');
  for (const path of found) {
    assert.match(path.replaceAll('\\', '/'), /\/runtimes\/win-x64\/native\/e_sqlite3\.dll$/);
    assert.ok(lstatSync(path).nlink > 1, `${path} is a link to the one copy`);
  }
  assert.ok(!readdirSync(bin, { recursive: true }).some((path) => /runtimes[\\/](linux|osx|win-arm|win-x86)/.test(path)));
});

// The package files that a project lists as Content or None (the web view's loaders, the xUnit runner) take another path than the
// copy-local ones: the lean setting must filter and stage them too.
test('the desktop and its tests lay only this machine\'s web view loader', { skip: !isWindows }, () => {
  for (const csproj of ['src/Daoris.Desktop/Daoris.Desktop.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const content = items(csproj, 'AssignTargetPaths', ['ContentWithTargetPath']).ContentWithTargetPath
      .filter((item) => item.CopyToOutputDirectory && /WebView2Loader\.dll$/.test(item.FullPath))
      .map((item) => item.TargetPath.replaceAll('\\', '/'));
    assert.deepEqual(content, ['runtimes/win-x64/native/WebView2Loader.dll'], csproj);
  }
});

test('a file copied into an output is on the tree\'s volume, or a link cannot be made', { skip: !isWindows }, () => {
  for (const csproj of ['tests/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj']) {
    const all = items(csproj, 'AssignTargetPaths', ['ContentWithTargetPath', '_NoneWithTargetPath']);
    const copied = [...(all.ContentWithTargetPath ?? []), ...(all._NoneWithTargetPath ?? [])].filter((item) => item.CopyToOutputDirectory);
    assert.ok(copied.length > 0, csproj);
    assert.deepEqual(copied.filter((item) => volume(item.FullPath) !== volume(root)).map((item) => item.FullPath), [], csproj);
    assert.ok(copied.every((item) => item.TargetPath), 'a staged file keeps its place in the output');
  }
});
