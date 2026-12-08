import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { after, test } from "node:test";
import { projectInputs, selection, skippedLines } from "../rebuild-checks.ts";

// The test step's selection (owner 12-08: the slow suites off the land): the solution's projects and the files a branch changed in, the projects that run
// out. What a test project builds from is read from its .csproj, so the projects are written to a scratch tree.
const units = [
  { id: "kernel", paths: ["src/Daoris.Kernel/"], tests: ["tests/Daoris.Kernel.Tests/"] },
  { id: "drivers", paths: ["src/Daoris.Drivers/"], tests: ["tests/Daoris.Drivers.Tests/", "tests/Daoris.Drivers.Stub/"] },
  { id: "delivery", paths: ["src/Daoris.Delivery/"], tests: ["tests/Daoris.Delivery.Tests/"] },
  { id: "sessions", paths: ["src/Daoris.Sessions/"], tests: ["tests/Daoris.Sessions.Tests/"] },
];
const config = { units, onChange: ["delivery", "sessions"] };
const project = (folder: string) => `${folder}/${folder.split("/").at(-1)}.csproj`;
const projects = ["src/Daoris.Kernel", "tests/Daoris.Kernel.Tests", "src/Daoris.Drivers", "tests/Daoris.Drivers.Stub", "tests/Daoris.Drivers.Tests",
  "src/Daoris.Delivery", "tests/Daoris.Delivery.Tests", "src/Daoris.Sessions", "tests/Daoris.Sessions.Tests"].map(project);
const delivery = project("tests/Daoris.Delivery.Tests"), sessions = project("tests/Daoris.Sessions.Tests");

// Each project's file, with the items a test project builds from (paths as a .csproj writes them, from its own folder).
function tree(items: Record<string, string[]>) {
  const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "selection-"));
  for (const p of projects) {
    mkdirSync(join(root, p, ".."), { recursive: true });
    writeFileSync(join(root, p), `<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n${(items[p] ?? []).map((i) => `    ${i}`).join("\n")}\n  </ItemGroup>\n</Project>\n`);
  }
  after(() => rmSync(root, { recursive: true, force: true }));   // the scratch tree is read while the cases run, and goes with them
  return projectInputs(root);
}
const inputs = tree({
  [delivery]: ['<ProjectReference Include="..\\..\\src\\Daoris.Delivery\\Daoris.Delivery.csproj" />', '<Compile Include="..\\Daoris.Kernel.Tests\\FakeClock.cs" Link="FakeClock.cs" />'],
  [sessions]: ['<ProjectReference Include="..\\..\\src\\Daoris.Sessions\\Daoris.Sessions.csproj" />', '<ProjectReference Include="..\\Daoris.Drivers.Stub\\Daoris.Drivers.Stub.csproj" />',
    '<Compile Include="..\\Daoris.Delivery.Tests\\Support.cs" Link="DeliverySupport.cs" />'],
});

test("a branch that changes no on-change unit runs every project but those units' tests, each skipped one named with its unit", () => {
  const picked = selection(config, projects, ["src/Daoris.Kernel/Bus.cs", "tests/Daoris.Drivers.Tests/Harness.cs", "docs/README.md"], inputs);
  assert.deepEqual(picked.run, projects.filter((p) => p !== delivery && p !== sessions));
  assert.deepEqual(picked.skipped, [{ project: delivery, unit: "delivery" }, { project: sessions, unit: "sessions" }]);
});

test("a change under an on-change unit's code or under its tests runs that unit's tests, and only that unit's of the on-change ones", () => {
  const code = selection(config, projects, ["src/Daoris.Delivery/Delivery.cs"], inputs);
  assert.ok(code.run.includes(delivery) && !code.run.includes(sessions));
  assert.deepEqual(code.skipped.map((s) => s.unit), ["sessions"]);
  const tests = selection(config, projects, ["tests/Daoris.Sessions.Tests/World.cs"], inputs);
  assert.ok(tests.run.includes(sessions) && !tests.run.includes(delivery));
});

test("a test project runs when a file it links or a project it references changed, read from its .csproj, and not for a neighbour of the linked file", () => {
  const linked = selection(config, projects, ["tests/Daoris.Delivery.Tests/Support.cs"], inputs);
  assert.ok(linked.run.includes(sessions) && linked.run.includes(delivery));
  assert.ok(selection(config, projects, ["tests/Daoris.Drivers.Stub/Program.cs"], inputs).run.includes(sessions));   // the stub agent it starts
  assert.ok(selection(config, projects, ["tests/Daoris.Kernel.Tests/FakeClock.cs"], inputs).run.includes(delivery));
  const neighbour = selection(config, projects, ["tests/Daoris.Delivery.Tests/LandTests.cs"], inputs);
  assert.ok(neighbour.run.includes(delivery) && !neighbour.run.includes(sessions));
});

test("a ceiling-only change, or a build input every project shares, runs no on-change suite: the censuses read the one, the build step judges the other", () => {
  for (const file of ["tools/units.json", "src/Rebuild.props", "src/Banned.props", "src/BannedSymbols.txt", "Directory.Build.props", "Directory.Build.targets", "global.json"])
    assert.deepEqual(selection(config, projects, [file], inputs).skipped.map((s) => s.unit), ["delivery", "sessions"], file);
});

test("the test settings, the solution's project list, no list of changes (--all, or no merge base with main) or no on-change units run every project", () => {
  for (const file of ["src/xunit.runner.json", "tests/hang.runsettings", "Daoris.Rebuild.slnx"])
    assert.deepEqual(selection(config, projects, [file], inputs), { run: projects, skipped: [] }, file);
  assert.deepEqual(selection(config, projects, null, inputs), { run: projects, skipped: [] });
  assert.deepEqual(selection({ units }, projects, [], inputs), { run: projects, skipped: [] });
});

test("the account names each skipped project with its unit and why it did not run", () => {
  const lines = skippedLines([{ project: delivery, unit: "delivery" }]);
  assert.equal(lines.length, 1);
  assert.match(lines[0], /Daoris\.Delivery\.Tests\b.*\bdelivery\b.*onChange/);
  assert.deepEqual(skippedLines([]), []);
});
