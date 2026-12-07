import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { allowed, feeds, violations } from "../references-census.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");

// A scratch tree of projects: each name maps to the projects it references.
function tree(projects: Record<string, string[]>) {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "refs-"));
  for (const [name, refs] of Object.entries(projects)) {
    mkdirSync(join(root, "src", name), { recursive: true });
    const items = refs.map((r) => `    <ProjectReference Include="..\\${r}\\${r}.csproj" />`).join("\n");
    writeFileSync(join(root, "src", name, `${name}.csproj`), `<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n${items}\n  </ItemGroup>\n</Project>\n`);
  }
  return root;
}

const units = [
  { id: "kernel", paths: ["src/Daoris.Kernel/"], tests: ["src/Daoris.Kernel.Tests/"] },
  { id: "agents", paths: ["src/Daoris.Agents/"], tests: ["src/Daoris.Agents.Tests/"] },
  { id: "copies", paths: ["src/Daoris.Copies/"], tests: ["src/Daoris.Copies.Tests/"] },
  { id: "delivery", paths: ["src/Daoris.Delivery/"], tests: ["src/Daoris.Delivery.Tests/"] },
  { id: "work", paths: ["src/Daoris.Work/"], tests: ["src/Daoris.Work.Tests/"] },
  { id: "lines", paths: ["src/Daoris.Lines/"], tests: ["src/Daoris.Lines.Tests/"] },
  { id: "host", paths: ["src/Daoris.Host/"], tests: ["src/Daoris.Host.Tests/"] },
];

test("the allowed table passes", () => {
  const root = tree({
    "Daoris.Kernel": [],
    "Daoris.Agents": ["Daoris.Kernel"],
    "Daoris.Copies": ["Daoris.Kernel"],
    "Daoris.Work": ["Daoris.Kernel"],
    "Daoris.Delivery": ["Daoris.Kernel", "Daoris.Agents", "Daoris.Copies"],
    "Daoris.Lines": ["Daoris.Kernel", "Daoris.Agents", "Daoris.Copies", "Daoris.Delivery", "Daoris.Work"],
    "Daoris.Host": ["Daoris.Kernel", "Daoris.Agents", "Daoris.Copies", "Daoris.Delivery", "Daoris.Work", "Daoris.Lines"],
  });
  assert.deepEqual(violations(root, units), []);
});

test("a planted reference from Work to Delivery fails, naming both", () => {
  const root = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel", "Daoris.Delivery"], "Daoris.Delivery": ["Daoris.Kernel"] });
  const found = violations(root, units);
  assert.equal(found.length, 1);
  assert.match(found[0], /Daoris\.Work/);
  assert.match(found[0], /Daoris\.Delivery/);
});

test("a test project may reference its own unit, what that unit references and the stub agent, and nothing more", () => {
  const ok = tree({
    "Daoris.Kernel": [], "Daoris.Agents": ["Daoris.Kernel"], "Daoris.Agents.Stub": [], "Daoris.Copies": ["Daoris.Kernel"],
    "Daoris.Delivery": ["Daoris.Kernel", "Daoris.Agents", "Daoris.Copies"],
    "Daoris.Delivery.Tests": ["Daoris.Delivery", "Daoris.Kernel", "Daoris.Agents", "Daoris.Copies", "Daoris.Agents.Stub"],
  });
  assert.deepEqual(violations(ok, units), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Copies": ["Daoris.Kernel"], "Daoris.Copies.Tests": ["Daoris.Copies", "Daoris.Work"] });
  assert.match(violations(planted, units).join("\n"), /Daoris\.Copies\.Tests.*Daoris\.Work/);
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
  write("src/Daoris.Work.Tests/Fake.cs", "changes.Writer.TryWrite(new Removed(row.Id, row.Version));\n");   // a test's fake source is no unit's production code
  assert.deepEqual(feeds(root, units), []);

  write("src/Daoris.Host/Stalled.cs", "// the parked subjects\nvar channel = Channel.CreateUnbounded<RowChange>();\nw.Writer.TryWrite(new Upserted(row));\n");
  assert.deepEqual(feeds(root, units).map((f) => f.split(" ")[0]), ["src/Daoris.Host/Stalled.cs:2", "src/Daoris.Host/Stalled.cs:3"]);
});

test("Views may reference the kernel alone, and Doctrine nothing", () => {
  const more = [...units, { id: "views", paths: ["src/Daoris.Views/"], tests: ["src/Daoris.Views.Tests/"] }, { id: "doctrine", paths: ["src/Daoris.Doctrine/"], tests: ["src/Daoris.Doctrine.Tests/"] }];
  const ok = tree({ "Daoris.Kernel": [], "Daoris.Views": ["Daoris.Kernel"], "Daoris.Views.Tests": ["Daoris.Views"], "Daoris.Doctrine": [], "Daoris.Doctrine.Tests": ["Daoris.Doctrine"] });
  assert.deepEqual(violations(ok, more), []);
  const planted = tree({ "Daoris.Kernel": [], "Daoris.Work": ["Daoris.Kernel"], "Daoris.Views": ["Daoris.Kernel", "Daoris.Work"], "Daoris.Doctrine": ["Daoris.Kernel"] });
  assert.match(violations(planted, more).join("\n"), /Daoris\.Views references Daoris\.Work[\s\S]*Daoris\.Doctrine references Daoris\.Kernel/);
});

test("a project outside every unit is not judged, and the table names no reference for the kernel", () => {
  assert.deepEqual(allowed("kernel"), []);
  const root = tree({ "Daoris.Elsewhere": ["Daoris.Work"] });
  assert.deepEqual(violations(root, units), []);
});

test("a unit that has no project yet (a planned one) is left out, not a crash", () => {
  const root = tree({ "Daoris.Kernel": [] });
  assert.deepEqual(violations(root, [...units.slice(0, 1), { id: "exchange", paths: [], tests: [] }]), []);
});
