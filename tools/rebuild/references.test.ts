// reads: tools/units.json
import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { violations } from "../references-census.ts";
import { fixture } from "./fixture.ts";

// A scratch tree of projects: each name maps to the projects it references.
function tree(projects: Record<string, string[]>) {
  const root = fixture("refs");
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

test("one unit can span its rules and its service while another unit still needs a declared dependency", () => {
  const root = tree({
    "Daoris.Work.Service": ["Daoris.Work"],
    "Daoris.Work.Tests": ["Daoris.Work", "Daoris.Work.Service"],
    "Daoris.Kernel": ["Daoris.Work.Service"],
  });
  const table = units.map(u => u.id === "work" ? { ...u, paths: [...u.paths, "src/Daoris.Work.Service/"] } : u);
  const found = violations(root, { units: table });
  assert.equal(found.length, 1);
  assert.match(found[0]!, /Daoris.Kernel references Daoris.Work.Service/);
});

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

test("Views may reference the kernel alone, and Doctrine nothing", () => {
  const more = [...units, { id: "views", references: ["kernel"], paths: ["src/Daoris.Views/"], tests: ["tests/Daoris.Views.Tests/"] }, { id: "doctrine", references: [], paths: ["src/Daoris.Doctrine/"], tests: ["tests/Daoris.Doctrine.Tests/"] }];
  const ok = tree({ "Daoris.Kernel": [], "Daoris.Views": ["Daoris.Kernel"], "Daoris.Views.Tests": ["Daoris.Views"], "Daoris.Doctrine": [], "Daoris.Doctrine.Tests": ["Daoris.Doctrine"] });
  assert.deepEqual(violations(ok, { units: more, testStub: stub }), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Views": ["Daoris.Kernel", "Daoris.Work"], "Daoris.Doctrine": ["Daoris.Kernel"] });
  assert.match(violations(planted, { units: more, testStub: stub }).join("\n"), /Daoris\.Views references Daoris\.Work[\s\S]*Daoris\.Doctrine references Daoris\.Kernel/);
});

test("a driver reference in shared wiring counts for every importing project", () => {
  const root = tree({ "Daoris.Kernel": [], "Daoris.Drivers": [] });
  writeFileSync(join(root, "src", "Installed.props"), '<Project><ItemGroup><ProjectReference Include="../Daoris.Drivers/Daoris.Drivers.csproj" /></ItemGroup></Project>');
  writeFileSync(join(root, "src", "Daoris.Kernel", "Daoris.Kernel.csproj"), '<Project><Import Project="../Installed.props" /></Project>');
  assert.match(violations(root, { units, testStub: stub }).join("\n"), /Daoris.Kernel references Daoris.Drivers/);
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

test("exercising a driver with the real runtime leaves the driver package independent", () => {
  const root = tree({ "Daoris.Drivers": ["Daoris.Work"], "Daoris.Drivers.Tests": ["Daoris.Work"] });
  const table = units.map(unit => unit.id === "drivers" ? { ...unit, testReferences: ["work"] } : unit);
  const found = violations(root, { units: table });
  assert.equal(found.length, 1);
  assert.match(found[0]!, /Daoris\.Drivers references Daoris\.Work/);
});

test("a runtime test can wire the actual platform service, but the runtime must use its contract", () => {
  const shipped = JSON.parse(readFileSync(join(import.meta.dirname, "..", "units.json"), "utf8"));
  const root = tree({
    "Daoris.Hal.Service": [],
    "Daoris.Runtime": ["Daoris.Hal.Service"],
    "Daoris.Runtime.Tests": ["Daoris.Hal.Service"],
  });
  const found = violations(root, shipped);
  assert.equal(found.length, 1);
  assert.match(found[0]!, /Daoris\.Runtime references Daoris\.Hal\.Service/);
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
