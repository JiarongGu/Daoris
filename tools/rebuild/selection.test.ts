import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { after, test } from "node:test";
import { projectInputs, selection } from "../rebuild-checks.ts";

const kernel = "src/Kernel/Kernel.csproj", views = "src/Views/Views.csproj";
const generator = "src/Daoris.Views.Generator/Daoris.Views.Generator.csproj";
const inner = "tests/Kernel.Tests/Kernel.Tests.csproj", outer = "tests/Views.Tests/Views.Tests.csproj";
const window = "tests/Window.E2E.Tests/Window.E2E.Tests.csproj";
const stub = "tests/Stub/Stub.csproj";
const projects = [kernel, inner, views, outer, generator, stub, window];

// A single solution with linked sources, copied assets and a generator above two layers.
const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
mkdirSync(fixtures, { recursive: true });
const root = mkdtempSync(join(fixtures, "selection-"));
after(() => rmSync(root, { recursive: true, force: true }));
const items: Record<string, string[]> = {
  [inner]: ['<ProjectReference Include="../../src/Kernel/Kernel.csproj" />'],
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
  assert.deepEqual(runs(["tests/Kernel.Tests/Clock.cs"]), [inner, outer]);
  assert.deepEqual(runs(["tests/Kernel.Tests/Other.cs"]), [inner]);
  assert.deepEqual(runs(["tests/Schema/v1/run.json"]), [outer]);
  assert.deepEqual(runs(["words/en.json"]), [outer, "page-tests"]);
  assert.deepEqual(runs(["words/raw/en.json", "tests/Schema/v1/run.txt"]), []);
});

test("the node suites follow their own inputs, including the generator itself", () => {
  for (const path of ["src/Daoris.Page/window.test.ts", "src/Daoris.Views.Generator/Write.cs"])
    assert.deepEqual(runs([path]), ["page-tests"]);
  assert.deepEqual(runs(["tools/units.json"]), ["kit-tests"]);
  assert.deepEqual(runs(["docs/README.md", "src/Rebuild.props", "src/BannedSymbols.txt", "global.json"]), []);
});

test("shared settings, a solution change or an unknown diff run everything except the window", () => {
  for (const change of [["src/xunit.runner.json"], ["tests/hang.runsettings"], ["Daoris.Rebuild.slnx"], null])
    assert.deepEqual(runs(change), [inner, outer, "page-tests", "kit-tests"]);
});

test("the window requires an explicit request even for its own change, and --e2e leaves the other choices alone", () => {
  assert.deepEqual(runs([window]), []);
  assert.deepEqual(runs([], { e2e: true }), [window]);
  assert.deepEqual(runs(["tools/land.ts"], { e2e: true }), [window, "kit-tests"]);
  assert.deepEqual(runs([], { all: true }), [inner, outer, window, "page-tests", "kit-tests"]);
});
