import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { feeds, violations } from "../references-census.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");

// A scratch tree of projects: each name maps to the projects it references.
function tree(projects: Record<string, string[]>) {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "refs-"));
  for (const [name, refs] of Object.entries(projects)) {
    const top = /\.(Tests|Stub)$/.test(name) ? "tests" : "src";
    mkdirSync(join(root, top, name), { recursive: true });
    const items = refs.map((r) => `    <ProjectReference Include="..\\${r}\\${r}.csproj" />`).join("\n");
    writeFileSync(join(root, top, name, `${name}.csproj`), `<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n${items}\n  </ItemGroup>\n</Project>\n`);
  }
  return root;
}

const stub = "Daoris.Drivers.Stub";
const units = [
  { id: "kernel", references: [], paths: ["src/Daoris.Kernel/"], tests: ["tests/Daoris.Kernel.Tests/"] },
  { id: "drivers", references: ["kernel"], paths: ["src/Daoris.Drivers/"], tests: ["tests/Daoris.Drivers.Tests/"] },
  { id: "copies", references: ["kernel"], paths: ["src/Daoris.Copies/"], tests: ["tests/Daoris.Copies.Tests/"] },
  { id: "delivery", references: ["kernel","drivers","copies"], paths: ["src/Daoris.Delivery/"], tests: ["tests/Daoris.Delivery.Tests/"] },
  { id: "work", references: ["kernel"], paths: ["src/Daoris.Work/"], tests: ["tests/Daoris.Work.Tests/"] },
  { id: "host", references: "any" as const, paths: ["src/Daoris.Host/"], tests: ["tests/Daoris.Host.Tests/"] },
];

test("the allowed table passes", () => {
  const root = tree({
    "Daoris.Kernel": [],
    "Daoris.Drivers": ["Daoris.Kernel"],
    "Daoris.Copies": ["Daoris.Kernel"],
    "Daoris.Work": ["Daoris.Kernel"],
    "Daoris.Delivery": ["Daoris.Kernel", "Daoris.Drivers", "Daoris.Copies"],
    "Daoris.Host": ["Daoris.Kernel", "Daoris.Drivers", "Daoris.Copies", "Daoris.Delivery", "Daoris.Work"],
  });
  assert.deepEqual(violations(root, { units, testStub: stub }), []);
});

test("a test-only unit can combine its listed projects while other references still fail", () => {
  const cross = { id: "cross", references: ["drivers", "copies"], paths: [], tests: ["tests/Daoris.Cross.Tests/"] };
  const root = tree({ "Daoris.Cross.Tests": ["Daoris.Drivers", "Daoris.Copies", stub, "Daoris.Work"] });
  const found = violations(root, { units: [...units, cross], testStub: stub });
  assert.equal(found.length, 1);
  assert.match(found[0], /Daoris\.Cross\.Tests references Daoris\.Work/);
});

test("a planted reference from Work to Delivery fails, naming both", () => {
  const root = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel", "Daoris.Delivery"], "Daoris.Delivery": ["Daoris.Kernel"] });
  const found = violations(root, { units, testStub: stub });
  assert.equal(found.length, 1);
  assert.match(found[0], /Daoris\.Work/);
  assert.match(found[0], /Daoris\.Delivery/);
});

test("a test project may reference its own unit, what that unit references and the stub agent, and nothing more", () => {
  const ok = tree({
    "Daoris.Kernel": [], "Daoris.Drivers": ["Daoris.Kernel"], "Daoris.Drivers.Stub": [], "Daoris.Copies": ["Daoris.Kernel"],
    "Daoris.Delivery": ["Daoris.Kernel", "Daoris.Drivers", "Daoris.Copies"],
    "Daoris.Delivery.Tests": ["Daoris.Delivery", "Daoris.Kernel", "Daoris.Drivers", "Daoris.Copies", "Daoris.Drivers.Stub"],
  });
  assert.deepEqual(violations(ok, { units, testStub: stub }), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Copies": ["Daoris.Kernel"], "Daoris.Copies.Tests": ["Daoris.Copies", "Daoris.Work"] });
  assert.match(violations(planted, { units, testStub: stub }).join("\n"), /Daoris\.Copies\.Tests.*Daoris\.Work/);
});

test("a row change made or channelled anywhere in the units' production code but the kernel's feed is a second feed, named by its line", () => {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "feeds-"));
  const write = (file: string, text: string) => {
    mkdirSync(join(root, file, ".."), { recursive: true });
    writeFileSync(join(root, file), text);
  };
  write("src/Daoris.Kernel/Rows/RowFeed.cs", "readonly List<Channel<RowChange>> watchers = [];\nSend(new Removed(gone, 1));\n");
  write("src/Daoris.Work/WorkRows.cs", "public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);\n");
  write("tests/Daoris.Work.Tests/Fake.cs", "changes.Writer.TryWrite(new Removed(row.Id, row.Version));\n");   // a test's fake source is no unit's production code
  assert.deepEqual(feeds(root, units), []);

  write("src/Daoris.Host/Stalled.cs", "// the parked subjects\nvar channel = Channel.CreateUnbounded<RowChange>();\nw.Writer.TryWrite(new Upserted(row));\n");
  assert.deepEqual(feeds(root, units).map((f) => f.split(" ")[0]), ["src/Daoris.Host/Stalled.cs:2", "src/Daoris.Host/Stalled.cs:3"]);
});

test("Views may reference the kernel alone, and Doctrine nothing", () => {
  const more = [...units, { id: "views", references: ["kernel"], paths: ["src/Daoris.Views/"], tests: ["tests/Daoris.Views.Tests/"] }, { id: "doctrine", references: [], paths: ["src/Daoris.Doctrine/"], tests: ["tests/Daoris.Doctrine.Tests/"] }];
  const ok = tree({ "Daoris.Kernel": [], "Daoris.Views": ["Daoris.Kernel"], "Daoris.Views.Tests": ["Daoris.Views"], "Daoris.Doctrine": [], "Daoris.Doctrine.Tests": ["Daoris.Doctrine"] });
  assert.deepEqual(violations(ok, { units: more, testStub: stub }), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Views": ["Daoris.Kernel", "Daoris.Work"], "Daoris.Doctrine": ["Daoris.Kernel"] });
  assert.match(violations(planted, { units: more, testStub: stub }).join("\n"), /Daoris\.Views references Daoris\.Work[\s\S]*Daoris\.Doctrine references Daoris\.Kernel/);
});

test("a project outside every unit, or of a unit whose references are any (one that composes the others), is not judged", () => {
  const root = tree({ "Daoris.Elsewhere": ["Daoris.Work"], "Daoris.Host": ["Daoris.Work", "Daoris.Delivery"] });
  assert.deepEqual(violations(root, { units, testStub: stub }), []);
});

test("a unit that declares no references fails, so a field left out never skips a unit", () => {
  const silent = units.map((u) => (u.id === "work" ? { id: u.id, paths: u.paths, tests: u.tests } : u));
  assert.match(violations(tree({ "Daoris.Work": ["Daoris.Kernel"] }), { units: silent, testStub: stub }).join("\n"), /work.*declares no references/);
});

test("the system layer is referenced by the composing unit and by tests outside the core; a core unit's projects and tests never reference it", () => {
  const hal = { id: "hal", references: ["kernel"], paths: ["src/Daoris.Hal/"], tests: ["tests/Daoris.Hal.Tests/"] };
  const config = { units: [...units, hal], testStub: stub, core: ["kernel", "work"], system: "hal" };
  const ok = tree({
    "Daoris.Kernel": [], "Daoris.Hal": ["Daoris.Kernel"], "Daoris.Hal.Tests": ["Daoris.Hal"], "Daoris.Drivers": ["Daoris.Kernel"],
    "Daoris.Drivers.Tests": ["Daoris.Drivers", "Daoris.Hal"], "Daoris.Host": ["Daoris.Hal", "Daoris.Drivers"],
  });
  assert.deepEqual(violations(ok, config), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Hal": ["Daoris.Kernel"], "Daoris.Kernel.Tests": ["Daoris.Kernel", "Daoris.Hal"], "Daoris.Drivers": ["Daoris.Kernel", "Daoris.Hal"] });
  const found = violations(planted, config).join("\n");
  assert.match(found, /Daoris\.Kernel\.Tests references Daoris\.Hal/);
  assert.match(found, /Daoris\.Drivers references Daoris\.Hal/);   // a production project outside the host never does
  const listed = { ...config, units: config.units.map((u) => (u.id === "work" ? { ...u, references: ["kernel", "hal"] } : u)) };
  assert.match(violations(tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel", "Daoris.Hal"] }), listed).join("\n"), /Daoris\.Work references Daoris\.Hal.*core/);   // listed or not
});

test("the shipped table gives the kernel nothing to reference, and holds the kernel in the core away from a system layer it names", () => {
  const shipped = JSON.parse(readFileSync(join(import.meta.dirname, "..", "units.json"), "utf8"));
  assert.deepEqual(shipped.units.find((u: { id: string }) => u.id === "kernel").references, []);
  assert.ok(shipped.core.includes("kernel") && shipped.units.some((u: { id: string }) => u.id === shipped.system));
});

test("the stub is the config's testStub, and the table is the units' own references", () => {
  const root = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Work.Tests": ["Daoris.Work", "Daoris.Other.Stub"] });
  assert.deepEqual(violations(root, { units, testStub: "Daoris.Other.Stub" }), []);
  assert.match(violations(root, { units, testStub: stub }).join("\n"), /Daoris\.Work\.Tests references Daoris\.Other\.Stub/);
  const open = units.map((u) => (u.id === "work" ? { ...u, references: ["kernel", "delivery"] } : u));
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Delivery": ["Daoris.Kernel"], "Daoris.Work": ["Daoris.Kernel", "Daoris.Delivery"] });
  assert.deepEqual(violations(planted, { units: open, testStub: stub }), []);
});
