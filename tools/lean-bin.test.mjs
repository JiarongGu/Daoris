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
