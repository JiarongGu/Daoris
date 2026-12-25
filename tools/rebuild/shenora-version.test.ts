// reads: tools/desktop.ts src/Daoris.Desktop/Daoris.Desktop.csproj src/Rebuild.props src/LeanBin.props Directory.Build.props
import { test } from "node:test";
import assert from "node:assert/strict";
import { cpSync, existsSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { mismatch } from "../shenora-version.ts";
import { runTimed } from "../timed.mjs";
import { fixture, git, write } from "./fixture.ts";

const root = resolve(import.meta.dirname, "..", ".."), onWindows = { skip: process.platform !== "win32" };
const react = "@shenora/react", released = "0.25.0", candidate = "0.25.1-candidate.7", file = "file:../../shenora-react.tgz";

/** What a tree declares, and the page's package as package.json asks for it, the lock was made for it, the lock names it and npm installed it. */
const declares = (declared: string, { locked = declared, asked = locked, lockedFor = asked, installed = locked } = {}) => ({
  "src/Rebuild.props": `<ShenoraVersion>${declared}</ShenoraVersion>`,
  "src/Daoris.Page/package.json": JSON.stringify({ dependencies: { [react]: asked } }),
  "src/Daoris.Page/package-lock.json": JSON.stringify({ packages: { "": { dependencies: { [react]: lockedFor } }, ["node_modules/" + react]: { version: locked } } }),
  [`src/Daoris.Page/node_modules/${react}/package.json`]: JSON.stringify({ version: installed }),
});
const tree = (...args: Parameters<typeof declares>) => fixture("sv", declares(...args));
const deps = (packages: Record<string, string>) => ({ "Daoris.deps.json": JSON.stringify({
  libraries: Object.fromEntries(Object.entries({ Daoris: "0.0.1", ...packages }).map(([name, version]) => [name + "/" + version, {}])) }) });
const resolved = (version: string) => deps({ Shenora: version, "Shenora.Chromium": version, "Shenora.Windows": version });

test("the page's locked Shenora version must be the declared one, also where package.json asks for a file", () => {
  assert.equal(mismatch(tree(released)), null);
  assert.equal(mismatch(tree(candidate, { asked: file })), null);
  assert.match(mismatch(tree(released, { locked: candidate, asked: file })) ?? "", /0\.25\.0.*candidate\.7/);
  assert.match(mismatch(tree(candidate, { asked: released, lockedFor: file })) ?? "", /package\.json/, "a lock made for another package.json");
});

test("what a desktop was built from and what it holds must be that version as well", () => {
  const stale = tree(candidate, { asked: file, installed: released });
  assert.equal(mismatch(stale), null, "the checks judge the tracked files");
  assert.match(mismatch(stale, { installed: true }) ?? "", /candidate\.7.*installed.*0\.25\.0/);

  const agreed = tree(candidate, { asked: file }), judge = (files: Record<string, string>) => mismatch(agreed, { installed: true, desktop: fixture("opened", files) });
  assert.equal(judge(resolved(candidate)), null);
  const mixed = judge(deps({ Shenora: candidate, "Shenora.Chromium": released, "Shenora.Windows": candidate })) ?? "";
  assert.match(mixed, /Shenora\.Chromium.*0\.25\.0/);
  assert.doesNotMatch(mixed, /Shenora\.Windows/, "only what differs is named");
  assert.notEqual(judge(deps({})), null, "a desktop that names no Shenora package");
});

// The command itself, with a publish that lays down the given files in place of `dotnet` and a host that only opens its record.
const stand = `import child from "node:child_process";
import { cpSync, mkdirSync, writeFileSync } from "node:fs";
import { syncBuiltinESMExports } from "node:module";
const real = child.execFileSync;
child.execFileSync = (program, args, options) => {
  if (program === "dotnet") { writeFileSync("asked.txt", args.join("\\n")); cpSync("published", args.at(-1), { recursive: true }); }
  else if (program.endsWith("daoris-host.exe")) { mkdirSync(options.env.DAORIS_HOME); writeFileSync(options.env.DAORIS_HOME + "/record.db", ""); }
  else return real(program, args, options);
};
syncBuiltinESMExports();`;
const rest = ["Daoris.exe", "WebView2Loader.dll", "coreclr.dll", "LICENSE", "THIRD-PARTY-NOTICES.md", "Start.md", "desktop-notices.md", "page/assets/page.js",
  "notices/LibGit2Sharp.NativeBinaries/libgit2.license.txt", "notices/Microsoft.NETCore.App.Runtime.win-x64/THIRD-PARTY-NOTICES.TXT"];

async function ship(files: Record<string, string>, published: Record<string, string>, own = true) {
  const around = fixture("ship", { ".gitignore": "*", "stand.mjs": stand }), dir = join(around, "tree");
  const laid = { ...Object.fromEntries(rest.map((path) => [path, "x"])), "page/index.html": '<script src="./assets/page.js"></script>', ...published };
  write(dir, { ".gitignore": "*", ...files, ...Object.fromEntries(Object.entries(laid).map(([path, text]) => ["published/" + path, text])) });
  for (const tool of ["desktop.ts", "shenora-version.ts"]) cpSync(join(root, "tools", tool), join(dir, "tools", tool));
  await git(own ? dir : around, "init", "-q");
  const run = await runTimed(process.execPath, ["--import", pathToFileURL(join(around, "stand.mjs")).href, "tools/desktop.ts", "0.0.1", "out"], { cwd: dir, timeout: 60_000 });
  const asked = join(dir, "asked.txt");
  return { status: run.status, said: run.stdout + run.stderr, archive: existsSync(join(dir, "out", "Daoris-0.0.1-win-x64.zip")), asked: existsSync(asked) ? readFileSync(asked, "utf8") : null };
}

test("an archive is kept back when the unpacked desktop resolved another version than its tree declares", onWindows, async () => {
  const [right, wrong] = await Promise.all([candidate, released].map((version) => ship(declares(candidate, { asked: file }), resolved(version))));
  assert.deepEqual([right.status, right.archive], [0, true], right.said);
  assert.deepEqual([wrong.status, wrong.archive], [1, false], wrong.said);
  assert.match(wrong.said, /candidate\.7.*Shenora\.Windows.*0\.25\.0/);
});

test("nothing is built for an archive while the page's installed package is another version", onWindows, async () => {
  const run = await ship(declares(released, { installed: candidate }), resolved(released));
  assert.deepEqual([run.status, run.archive, run.asked], [1, false, null], run.said);
});

test("an archive carries a commit only when it is this tree's, never that of a checkout around it", onWindows, async () => {
  const [own, inside] = await Promise.all([true, false].map((own) => ship(declares(released), resolved(released), own)));
  assert.match(own.asked ?? "", /DaorisStamp=true/);
  assert.match(inside.asked ?? "", /DaorisStamp=false/);
});

test("the page is built again after its packages were installed anew, and not while nothing changed", onWindows, async () => {
  const round = (n: number) => `<MSBuild Projects="src/Daoris.Desktop/Daoris.Desktop.csproj" Targets="BuildPage" Properties="OutDir=$(MSBuildThisFileDirectory)out\\;Round=${n}" />`;
  const installed = "src/Daoris.Page/node_modules/.package-lock.json";
  // MSBuild builds again whenever a named input is missing, so each is there.
  const named = readFileSync(join(root, "src/Daoris.Desktop/Daoris.Desktop.csproj"), "utf8").match(/<PageInput Include="([^"]+)"/)![1].split(";").filter((input) => !/[*$]/.test(input));
  const dir = fixture("page", { ...Object.fromEntries(named.map((input) => ["src/Daoris.Desktop/" + input.replaceAll("\\", "/"), "{}"])), [installed]: "{}", "out/Daoris.dll": "x",
    "npm.cmd": `@echo %2>>"%~dp0ran.txt"\r\n@if "%2"=="build" (md dist 2>nul & echo page>dist\\index.html)\r\n@exit /b 0\r\n`,
    "rounds.proj": `<Project><Target Name="Rounds">${round(1)}${round(2)}<Touch Files="${installed}" />${round(3)}</Target></Project>` });
  for (const path of ["src/Rebuild.props", "src/Daoris.Desktop/Daoris.Desktop.csproj"]) cpSync(join(root, path), join(dir, path));
  const path = Object.keys(process.env).find((name) => name.toUpperCase() === "PATH")!;
  const run = await runTimed("dotnet", ["msbuild", "rounds.proj", "-nologo", "-m:1", "--disable-build-servers"],
    { cwd: dir, timeout: 5 * 60_000, env: { ...process.env, [path]: dir + ";" + process.env[path] } });
  assert.equal(run.status, 0, run.stdout + run.stderr);
  assert.equal(readFileSync(join(dir, "ran.txt"), "utf8").split(/\s+/).filter((what) => what === "build").length, 2, run.stdout);
});
