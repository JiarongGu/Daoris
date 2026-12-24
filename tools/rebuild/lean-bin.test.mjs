// reads: Daoris.Rebuild.slnx Directory.* src/*.props src/**/*.{csproj,props} tests/*.props tests/**/*.{csproj,props}
// src/LeanBin.props: a development build on Windows keeps only this machine's runtime assets, English satellites and hard-links
// what it copies. A copy Daoris builds in has the environment of a session's account (or, for a check, of a program the repository
// declares, the host supplying the environment), and neither is promised an `OS` variable (docs/rebuild/46-thin-window.md), so the setting must not read it. The opt-outs
// tested here are the stamp, a full-bin request and a CI run.
//
// One MSBuild process answers for every project and every way to ask, with no worker beside it: each start of dotnet loads and evaluates the SDK again, which
// is most of what these questions cost. A machine full of other builds took 115 s to start five workers for what one process did in 14 s.
import assert from 'node:assert/strict';
import { lstatSync, readdirSync, readFileSync } from 'node:fs';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { runTimed } from '../timed.mjs';
import { fixture } from './fixture.ts';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const onWindows = { skip: process.platform !== 'win32' };
const volume = (path) => resolve(path).slice(0, 2).toUpperCase();
const kernel = 'src/Core/Daoris.Kernel/Daoris.Kernel.csproj', host = 'src/Daoris.Drivers/Daoris.Drivers.csproj';
const listed = [host, 'src/Daoris.Capture/Daoris.Capture.csproj', 'src/Daoris.Desktop/Daoris.Desktop.csproj',
  'tests/Core/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj', 'tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj'];
const sqlite = readFileSync(join(root, kernel), 'utf8').match(/<PackageReference Include="Microsoft\.Data\.Sqlite"[^>]*>/)[0];

const copied = (kind) => `<Said Include="@(${kind}->'%(FullPath)')" Project="$(MSBuildProjectName)" Kind="${kind}" Place="%(${kind}.TargetPath)" Condition="'%(${kind}.CopyToOutputDirectory)' != ''" />`;
const laid = (name, when) => `<${name} Include="@(ReferenceCopyLocalPaths->'%(FullPath)')" Project="$(MSBuildProjectName)" Kind="${when}" Place="%(ReferenceCopyLocalPaths.DestinationSubPath)" />`;
const ask = (projects, targets, properties, item) => `<MSBuild Projects="${projects}" Targets="${targets}" Properties="${properties}">${item && `<Output TaskParameter="TargetOutputs" ItemName="${item}" />`}</MSBuild>`;
const lists = 'CustomAfterMicrosoftCommonTargets=$(MSBuildThisFileDirectory)say.targets;DaorisLeanDryRun=true;BuildProjectReferences=false';
const content = (path, place) => `<ContentWithTargetPath Include="${path}" TargetPath="${place}" CopyToOutputDirectory="PreserveNewest" /><ReferenceCopyLocalPaths Include="${path}" DestinationSubPath="${place}" />`;

const dir = fixture('lean', {
  // What a project would copy, as kind and place in the output with the whole file, asked of its own evaluation: nothing is built or copied for it.
  // Before the stage the copy-local list has the runtimes and satellites filtered already.
  'say.targets': `<Project>
  <Target Name="SayCopied" DependsOnTargets="AssignTargetPaths" Returns="@(Said)"><ItemGroup>${copied('ContentWithTargetPath')}${copied('_NoneWithTargetPath')}</ItemGroup></Target>
  <Target Name="SayBefore" DependsOnTargets="ResolveReferences"><ItemGroup>${laid('SaidBefore', 'before')}</ItemGroup></Target>
  <Target Name="SayLocal" DependsOnTargets="SayBefore;DaorisLeanStage" Returns="@(SaidBefore);@(SaidAfter)"><ItemGroup>${laid('SaidAfter', 'after')}</ItemGroup></Target>
  <Target Name="SaySetting" Returns="@(Setting)"><ItemGroup><Setting Include="$(AskedAs)" Lean="$(DaorisLeanBin)" Languages="$(SatelliteResourceLanguages)" Rid="$(NETCoreSdkRuntimeIdentifier)"
    Links="$(CreateHardLinksForCopyLocalIfPossible) $(CreateHardLinksForCopyFilesToOutputDirectoryIfPossible) $(CreateHardLinksForAdditionalFilesIfPossible)" /></ItemGroup></Target>
</Project>`,
  // Sources that are not on this machine, with the tree's volume a drive that has none of them.
  'names.proj': `<Project>
  <PropertyGroup><DaorisLeanBin>true</DaorisLeanBin><DaorisLeanDryRun>true</DaorisLeanDryRun><NETCoreSdkRuntimeIdentifier>win-x64</NETCoreSdkRuntimeIdentifier><NuGetPackageRoot>C:\\pk2\\</NuGetPackageRoot></PropertyGroup>
  <Import Project="${join(root, 'src', 'LeanBin.props')}" />
  <PropertyGroup><DaorisLeanStore>Q:\\store\\</DaorisLeanStore></PropertyGroup>
  <ItemGroup>${content('C:\\share\\x.dll', 'drive\\x.dll')}${content('\\\\C\\share\\x.dll', 'unc\\x.dll')}${content('C:\\pk2\\id\\1.0\\lib\\net10.0\\y.dll', 'y.dll')}</ItemGroup>
  <Target Name="SayNames" DependsOnTargets="DaorisLeanStage;DaorisLeanContent" Returns="@(Said)"><ItemGroup>
    <Said Include="@(ReferenceCopyLocalPaths)" Place="%(ReferenceCopyLocalPaths.DestinationSubPath)" /><Said Include="@(ContentWithTargetPath)" Place="%(ContentWithTargetPath.TargetPath)" /></ItemGroup></Target>
</Project>`,
  'Planted.csproj': `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>${sqlite}</ItemGroup></Project>`,
  'Program.cs': 'System.Console.WriteLine(typeof(Microsoft.Data.Sqlite.SqliteConnection));',
  'ask.proj': `<Project>
  <ItemGroup><Listed Include="${listed.map((path) => join(root, path)).join(';')}" />
    <Way Include="plain" /><Way Include="desktop" With="OS=Windows_NT" /><Way Include="stamp" With="DaorisStamp=true" /><Way Include="full" With="DaorisFullBin=true" /><Way Include="ci" With="CI=true" /></ItemGroup>
  <Target Name="Ask">
    ${ask(join(root, 'Daoris.Rebuild.slnx'), 'Restore', 'MSBuildRestoreSessionId=solution', '')}
    ${ask('Planted.csproj', 'Restore', 'MSBuildRestoreSessionId=planted', '')}
    ${ask('@(Listed)', 'SayCopied;SayLocal', lists, 'Lean')}
    ${ask('@(Listed)', 'SayCopied', lists + ';DaorisFullBin=true', 'Full')}
    ${ask(join(root, kernel), 'SaySetting', lists + ';AskedAs=%(Way.Identity);%(Way.With)', 'Setting')}
    ${ask('names.proj', 'SayNames', '', 'Named')}
    ${ask('Planted.csproj', 'Build', 'OutDir=$(MSBuildThisFileDirectory)built\\', '')}
    ${ask(join(root, host), 'Publish', 'PublishDir=$(MSBuildThisFileDirectory)published\\', '')}
  </Target>
</Project>`,
});

async function answers() {
  const env = Object.fromEntries(Object.entries(process.env).filter(([name]) => !['OS', 'CI'].includes(name.toUpperCase())));
  const said = await runTimed('dotnet', ['msbuild', join(dir, 'ask.proj'), '--disable-build-servers', '-m:1', '-nologo', '-t:Ask', '-getItem:Lean,Full,Setting,Named'], { cwd: dir, env, timeout: 9 * 60_000 });
  assert.equal(said.status, 0, said.stderr || said.stdout.slice(-4_000));
  return JSON.parse(said.stdout).Items;
}
const { Lean, Full, Setting, Named } = onWindows.skip ? { Lean: [], Full: [], Setting: [], Named: [] } : await answers();
const setting = (way) => Setting.find((item) => item.Identity === way);
const rid = setting('plain')?.Rid;
const from = (list, csproj, ...kinds) => list.filter((item) => item.Project === basename(csproj, '.csproj') && kinds.includes(item.Kind))
  .map((item) => ({ full: item.FullPath, place: item.Place.replaceAll('\\', '/'), kind: item.Kind }));
const contents = (list, csproj) => from(list, csproj, 'ContentWithTargetPath', '_NoneWithTargetPath');
const filesOf = (folder) => readdirSync(join(dir, folder), { recursive: true }).map((path) => path.replaceAll('\\', '/'));

test('a development build on Windows is lean, without an OS variable as with the one a desktop has', onWindows, () => {
  assert.ok(rid, 'the SDK has a runtime identifier');
  // The last link setting is the one the SDK's copy of a Content or None item (PreserveNewest) reads, not CopyAdditionalFiles.
  for (const way of ['plain', 'desktop']) assert.deepEqual([setting(way).Lean, setting(way).Languages, setting(way).Links], ['true', 'en', 'true true true'], way);
});

test('a stamp, a full-bin request and a CI run take every asset', onWindows, () => {
  for (const way of ['stamp', 'full', 'ci']) assert.notEqual(setting(way).Lean, 'true', way);
});

// A hard link needs one volume, and a package's files come from the NuGet cache, which can sit on another one (a copy under D: with
// the cache under C:). The build stages them once on the tree's own volume, from its own copy step, so a build's output links them.
// The build goes into a fresh folder, so what is judged is what this invocation made.
test('a normal build lays the one native SQLite library of this machine, linked', onWindows, () => {
  const files = filesOf('built');
  assert.deepEqual(nativeSqlite(files), [`runtimes/${rid}/native/e_sqlite3.dll`], 'the one native SQLite library, in this machine\'s place');
  assert.ok(lstatSync(join(dir, 'built', nativeSqlite(files)[0])).nlink > 1, 'a link to the one copy');
  assert.deepEqual(foreignRuntimes(files, rid), [], 'no runtime of another platform');
});

test('each project that is listed copies the native SQLite library of this machine alone', onWindows, () => {
  for (const csproj of listed) {
    const places = from(Lean, csproj, 'after').map((item) => item.place);
    assert.deepEqual(nativeSqlite(places), [`runtimes/${rid}/native/e_sqlite3.dll`], csproj);
    assert.deepEqual(foreignRuntimes(places, rid), [], csproj);
  }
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

// The output can sit under a configuration folder (`debug/runtimes/...` in an artifacts layout), so the `runtimes` segment is found
// wherever it is, and the identifier after it is judged.
function foreignRuntimes(paths, rid) {
  return paths.filter((path) => {
    const parts = path.split(/[\\/]/);
    const at = parts.indexOf('runtimes');
    return at >= 0 && at < parts.length - 1 && ![rid, 'win', 'any'].includes(parts[at + 1]);
  });
}

test('a runtime of another platform is found under a configuration folder', () => {
  const foreign = ['debug/runtimes/linux-x64/native/libe_sqlite3.so', 'debug\\runtimes\\osx-arm64\\native\\libe_sqlite3.dylib',
    'runtimes/win-x86/native/e_sqlite3.dll'];
  assert.deepEqual(foreignRuntimes(foreign, 'win-x64'), foreign);
  const kept = ['debug/runtimes/win-x64/native/e_sqlite3.dll', 'debug/runtimes/win/lib/net8.0/x.dll', 'debug/runtimes/any/lib/y.dll', 'debug/Daoris.Capture.dll', 'debug/runtimes'];
  assert.deepEqual(foreignRuntimes(kept, 'win-x64'), []);
  assert.deepEqual(foreignRuntimes(['debug/runtimes/win-arm64/native/e_sqlite3.dll'], 'win-arm64'), []);
});

// The package files that a project lists as Content or None (the web view's loaders, the xUnit runner) take another path than the
// copy-local ones: the lean setting must filter and stage them too.
test('the desktop and its tests lay only this machine\'s web view loader', onWindows, () => {
  for (const csproj of listed.filter((path) => path.includes('Desktop')))
    assert.deepEqual(contents(Lean, csproj).map((item) => item.place).filter((place) => /WebView2Loader\.dll$/.test(place)), [`runtimes/${rid}/native/WebView2Loader.dll`], csproj);
});

test('a file copied into an output is on the tree\'s volume, or a link cannot be made', onWindows, () => {
  for (const csproj of listed.filter((path) => path.startsWith('tests/'))) {
    assert.ok(contents(Lean, csproj).length > 0, csproj);
    assert.deepEqual(contents(Lean, csproj).filter((item) => volume(item.full) !== volume(root)), [], csproj);
  }
});

// A copy Daoris builds sits at <home>/copies/<32 hex>/, and a plain `git worktree remove` fails on a path of 260 characters or more
// (note 55, item 35). The copy root allowed for is 100 characters (a home of up to 60, `copies/`, 32 hex, a slash), so every
// staged file stays within 150 of the tree root. Each source keeps its own staged file: no two sources share one.
const stagedBound = 150;

// `before` is what a target was given (its lean list, or the full list less the foreign runtimes), `after` what it left. Judged per
// target: the sources off the tree's volume, and only they, become staged files, each under its own name and place, within the
// bound, and two different sources never share one. No source off the volume (the tree and the cache on one) is a valid build, and
// stages nothing.
function judgeStaged(label, before, after) {
  const store = (join(root, 'obj', 'lean-store') + '\\').toLowerCase();
  const inStore = (item) => item.full.toLowerCase().startsWith(store);
  const sources = before.filter((item) => volume(item.full) !== volume(root)), staged = after.filter(inStore);
  for (const item of staged) assert.ok(relative(root, item.full).length <= stagedBound, `${label}: ${item.full} is over ${stagedBound} characters from the tree root`);
  const named = (list, name) => list.map((item) => `${item.place} | ${name(item.full.toLowerCase())}`).sort();
  assert.deepEqual(named(staged, basename), named(sources, basename), `${label}: each source off the tree's volume is staged once, under its own name and place`);
  const distinct = (list) => new Set(list.map((item) => item.full.toLowerCase())).size;
  assert.equal(distinct(staged), distinct(sources), `${label}: two different sources share a staged file`);
  assert.deepEqual(named(after.filter((item) => !inStore(item)), String), named(before.filter((item) => volume(item.full) === volume(root)), String),
    `${label}: what is on the tree's volume is left as it was`);
}

test('every staged file of both targets is within the bound that leaves room for a copy root, one per source', onWindows, () => {
  for (const csproj of listed) {
    judgeStaged(`${csproj} copy-local`, from(Lean, csproj, 'before'), from(Lean, csproj, 'after'));
    // Content and None: the full list less the foreign runtimes is what the lean one is given.
    judgeStaged(`${csproj} content`, contents(Full, csproj).filter((item) => !isForeign(item)), contents(Lean, csproj));
  }
});

// A drive path and a network path of the same letters are two sources with two staged files, a file under a configured package root
// is staged by its path in that root, and none of it is guessed from the environment.
test('a source outside the package root has its own staged file, a drive path and a network path alike', onWindows, () => {
  const expected = [['drive\\x.dll', 'Q:\\store\\abs\\C\\share\\x.dll'], ['unc\\x.dll', 'Q:\\store\\abs\\unc\\C\\share\\x.dll'],
    ['y.dll', 'Q:\\store\\pkg\\id\\1.0\\lib\\net10.0\\y.dll']];
  assert.deepEqual(Named.map((item) => [item.Place, item.FullPath]), [...expected, ...expected]);   // the copy-local list, then the content
});

// A staged package file must not be listed twice by the SDK's publish (NETSDK1152): the plain publish of the host succeeds.
test('the host publishes under the lean build, each SQLite file once', onWindows, () => {
  const files = filesOf('published');
  for (const file of ['daoris-host.dll', 'Daoris.Host.dll', 'Microsoft.Data.Sqlite.dll']) assert.ok(files.includes(file), file);
  assert.deepEqual(nativeSqlite(files), [`runtimes/${rid}/native/e_sqlite3.dll`]);
});

const shape = (list) => list.map((item) => `${item.kind} ${item.place}`).sort();
const isForeign = (item) => foreignRuntimes([item.place], rid).length > 0;

// The lean build must change what is copied only by the foreign runtimes: every other Content and None item (the xUnit runner and
// its adapter among them) keeps its kind and its place. The unfiltered project, built as a full-bin request, is the expectation.
test('a lean build drops only the foreign runtimes from what a project copies, and keeps each kind and place', onWindows, () => {
  for (const csproj of listed) {
    const expected = shape(contents(Full, csproj).filter((item) => !isForeign(item)));
    if (csproj.startsWith('tests/')) {
      assert.ok(expected.some((entry) => entry.startsWith('_NoneWithTargetPath ') && entry.endsWith('.dll')), `${csproj} lists a runner adapter as None`);
      assert.ok(expected.includes('ContentWithTargetPath xunit.runner.json'), `${csproj} lists the runner settings as Content`);
    }
    assert.deepEqual(shape(contents(Lean, csproj)), expected, csproj);
  }
});
