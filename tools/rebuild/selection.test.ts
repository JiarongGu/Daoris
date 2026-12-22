import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";
import { projectInputs, selection } from "../rebuild-checks.ts";
import { fixture } from "./fixture.ts";

const kernel = "src/Kernel/Kernel.csproj", views = "src/Views/Views.csproj";
const generator = "src/Daoris.Views.Generator/Daoris.Views.Generator.csproj";
const inner = "tests/Kernel.Tests/Kernel.Tests.csproj", outer = "tests/Views.Tests/Views.Tests.csproj";
const window = "tests/Window.E2E.Tests/Window.E2E.Tests.csproj";
const stub = "tests/Stub/Stub.csproj";
const projects = [kernel, inner, views, outer, generator, stub, window];

// A single solution with linked sources, copied assets and a generator above two layers.
const root = fixture("selection");
const items: Record<string, string[]> = {
  [inner]: ['<ProjectReference Include="../../src/Kernel/Kernel.csproj" />', '<Import Project="../Wiring.props" />'],
  [views]: ['<ProjectReference Include="..\\Kernel\\Kernel.csproj" />', '<EmbeddedResource Include="../../words/*.json" />'],
  [generator]: ['<ProjectReference Include="../Views/Views.csproj" />'],
  [outer]: ['<ProjectReference Include="../../src/Views/Views.csproj" />', '<ProjectReference Include="../Stub/Stub.csproj" />',
    '<Compile Include="../Kernel.Tests/Clock.cs" Link="Clock.cs" />', '<Content Include="../Schema/**/*.json" />'],
  [window]: ['<ProjectReference Include="../../src/Views/Views.csproj" />'],
};
for (const project of projects) {
  mkdirSync(join(root, project, ".."), { recursive: true });
  writeFileSync(join(root, project), "<Project><ItemGroup>" + (items[project] ?? []).join("\n") + "</ItemGroup></Project>");
}
writeFileSync(join(root, "tests/Wiring.props"), '<Project><ItemGroup><Compile Include="../../src/Host/Wiring.cs" /></ItemGroup></Project>');
const inputs = projectInputs(root);
function runs(changed: string[] | null, options = {}) {
  const picked = selection(options, projects, changed, inputs);
  return [...picked.projects, picked.page, picked.kit].filter((s) => s.run).map((s) => s.name);
}

test("changes travel out through references, including the page contract, never back in", () => {
  assert.ok(inputs(generator).includes("src/Kernel/"));
  assert.deepEqual(runs(["src/Kernel/Bus.cs"]), [inner, outer, "page-tests"]);
  assert.deepEqual(runs(["src/Views/Rows.cs"]), [outer, "page-tests"]);
  assert.deepEqual(runs(["tests/Views.Tests/Read.cs"]), [outer]);
  assert.deepEqual(runs(["tests/Stub/Program.cs"]), [outer]);
});

test("linked files and resource globs select their consumers, neighbours do not", () => {
  assert.deepEqual(runs(["src/Host/Wiring.cs"]), [inner]);
  assert.deepEqual(runs(["src/Host/Other.cs"]), []);
  assert.deepEqual(runs(["tests/Kernel.Tests/Clock.cs"]), [inner, outer]);
  assert.deepEqual(runs(["tests/Kernel.Tests/Other.cs"]), [inner]);
  assert.deepEqual(runs(["tests/Schema/v1/run.json"]), [outer]);
  assert.deepEqual(runs(["words/en.json"]), [outer, "page-tests"]);
  assert.deepEqual(runs(["words/raw/en.json", "tests/Schema/v1/run.txt"]), []);
});

test("the graph resolves a solution entry through a parent directory", () => {
  const project = "tests/X/../A.Tests/A.Tests.csproj";
  mkdirSync(join(root, "tests/A.Tests"));
  writeFileSync(join(root, project), "<Project/>");
  assert.ok(selection({}, [project], ["tests/A.Tests/New.cs"], inputs).projects[0].run);
});

test("changed paths use the same separators and parent directories as references", () => {
  assert.deepEqual(runs(["tests\\X\\..\\Kernel.Tests\\Clock.cs"]), [inner, outer]);
  assert.deepEqual(runs(["words/raw/../en.json"]), [outer, "page-tests"]);
});

test("a differently cased reference matches the project's folder only on Windows", () => {
  const project = "tests/Case.Tests/Case.Tests.csproj";
  mkdirSync(join(root, "tests/Case.Tests"));
  writeFileSync(join(root, project), '<Project><ProjectReference Include="../../src/kernel/Kernel.csproj" /></Project>');
  assert.equal(selection({}, [project], ["src/Kernel/Bus.cs"], inputs).projects[0].run, process.platform === "win32");
});

test("the node suites follow their own inputs, including the generator itself", () => {
  for (const path of ["src/Daoris.Page/window.test.ts", "src/Daoris.Views.Generator/Write.cs"])
    assert.deepEqual(runs([path]), ["page-tests"]);
  assert.deepEqual(runs(["tools/units.json"]), ["kit-tests"]);
  assert.deepEqual(runs(["docs/README.md"]), []);
  for (const shared of ["tools/timed.mjs", "tools/rebuild/fixture.ts"])
    assert.deepEqual(runs([shared]), ["page-tests", "kit-tests"]);
});

// The lean suite in tools/rebuild evaluates and builds these projects itself, so a change to one is a change to what it judges.
test("a project the lean suite builds selects the kit's tests", () => {
  for (const path of ["src/Daoris.Capture/Daoris.Capture.csproj", "src/Daoris.Desktop/Daoris.Desktop.csproj",
    "tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj", "tests/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj", "src/Daoris.Kernel/Daoris.Kernel.csproj",
    "src/Daoris.Drivers/Daoris.Drivers.csproj"])
    assert.deepEqual(runs([path]), ["kit-tests"], path);
});

for (const path of ["Directory.Build.props", "Directory.Packages.props", "src/Rebuild.props", "src/LeanBin.props", "src/.hidden.props",
  "tests/Shared.props", "src/Banned.props", "src/BannedSymbols.txt", "global.json"]) {
  test(path + " selects every ordinary suite", () => {
    assert.deepEqual(runs([path]), [inner, outer, "page-tests", "kit-tests"]);
  });
}

test("shared settings, a solution change or an unknown diff run everything except the window", () => {
  for (const change of [["src/xunit.runner.json"], ["tests/hang.runsettings"], ["tests/.runsettings"], ["Daoris.Rebuild.slnx"], null])
    assert.deepEqual(runs(change), [inner, outer, "page-tests", "kit-tests"]);
});

test("the window requires an explicit request even for its own change, and --e2e leaves the other choices alone", () => {
  assert.deepEqual(runs([window]), []);
  assert.deepEqual(runs([], { e2e: true }), [window]);
  assert.deepEqual(runs(["tools/land.ts"], { e2e: true }), [window, "kit-tests"]);
  assert.deepEqual(runs([], { all: true }), [inner, outer, window, "page-tests", "kit-tests"]);
});

test("real Git follows Copies, Hal and the boundary test itself", () => {
  const git = "tests/Daoris.Copies.Windows.Tests/Daoris.Copies.Windows.Tests.csproj";
  const files = () => ["tests/Daoris.Copies.Windows.Tests/", "tests/Daoris.Testing/Scratch.cs",
    "src/Daoris.Copies/", "src/Daoris.Hal/", "src/Daoris.Hal.Windows/", "src/Daoris.Kernel/"];
  const run = (path: string, options = {}) => selection(options, [git], [path], files).projects[0].run;
  for (const file of files().slice(0, -1)) assert.ok(run(file.endsWith("/") ? file + "Code.cs" : file));
  for (const file of ["src/Daoris.Kernel/Bus.cs", "Directory.Build.props", "src/Daoris.Host/Wiring.cs"])
    assert.equal(run(file), false);
  assert.ok(run("Directory.Build.props", { all: true }));
});

test("shared test sources select just the Windows projects that compile them", () => {
  const git = "tests/Daoris.Copies.Windows.Tests/GitFixture.cs";
  const scratch = "tests/Daoris.Testing/Scratch.cs";
  const suites = ["Copies", "Land", "Map", "Plugins"].map(unit =>
    `tests/Daoris.${unit}.Windows.Tests/Daoris.${unit}.Windows.Tests.csproj`);
  const sources = projectInputs(join(import.meta.dirname, "../.."));
  const picked = (path: string) => selection({}, suites, [path], sources).projects.filter(p => p.run).map(p => p.name);
  assert.deepEqual(picked(git), suites.filter(name => !name.includes("Plugins")));
  assert.deepEqual(picked(scratch), suites);
  assert.deepEqual(picked("tests/Daoris.Testing/Other.cs"), []);
});

test("a real plugin runs only at the Plugins and Hal boundary", () => {
  const project = "tests/Daoris.Plugins.Windows.Tests/Daoris.Plugins.Windows.Tests.csproj";
  const run = (file: string) => selection({}, [project], [file], () =>
    ["src/Daoris.Plugins/", "src/Daoris.Configuration/", "src/Daoris.Hal.Windows/"]).projects[0].run;
  for (const path of [project, "src/Daoris.Plugins/Run.cs", "src/Daoris.Hal.Protocol/Calls.cs", "src/Daoris.Hal.Windows/Start.cs"])
    assert.ok(run(path), path);
  for (const path of ["Daoris.Rebuild.slnx", "src/Daoris.Configuration/Plans.cs", "src/Daoris.Host/Wiring.cs"])
    assert.equal(run(path), false, path);
});

test("the committed tree exercise follows Map, Copies and Hal", () => {
  const project = "tests/Daoris.Map.Windows.Tests/Daoris.Map.Windows.Tests.csproj";
  const run = (file: string) => selection({}, [project], [file], () =>
    ["src/Daoris.Map/", "src/Daoris.Configuration/", "src/Daoris.Hal.Windows/"]).projects[0].run;
  for (const path of [project, "src/Daoris.Map/Readers.cs", "src/Daoris.Copies/Programs.cs", "src/Daoris.Hal.Protocol/Calls.cs", "src/Daoris.Hal.Windows/Files.cs"])
    assert.ok(run(path), path);
  for (const path of ["Daoris.Rebuild.slnx", "src/Daoris.Configuration/Plans.cs", "src/Daoris.Host/Wiring.cs"])
    assert.equal(run(path), false, path);
});

test("the real landing runs only for Land, its test and Hal", () => {
  const project = "tests/Daoris.Land.Windows.Tests/Daoris.Land.Windows.Tests.csproj";
  const run = (file: string) => selection({}, [project], [file], () =>
    ["tests/Daoris.Land.Windows.Tests/", "src/Daoris.Copies/", "src/Daoris.Hal.Windows/", "src/Daoris.Kernel/"]).projects[0].run;
  for (const path of [project, "src/Daoris.Copies/Land/Rules.cs", "src/Daoris.Delivery/Land.cs", "tools/land.ts", "src/Daoris.Hal.Windows/Files.cs"])
    assert.ok(run(path), path);
  for (const path of ["Directory.Build.props", "src/Daoris.Copies/CheckoutFiles.cs", "src/Daoris.Kernel/Bus.cs"])
    assert.equal(run(path), false, path);
});
