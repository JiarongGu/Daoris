// reads: docs/README.md docs/rebuild/*.md Daoris.Rebuild.slnx src/*.props src/**/*.{csproj,props} src/Daoris.Hal.Protocol/HalProtocol.cs src/Daoris.Hal.Calls/Results.cs
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { basename, dirname, join } from "node:path";
import { test } from "node:test";
import { packages } from "../packages.ts";
import { projectItems } from "../rebuild-checks.ts";

const root = join(import.meta.dirname, "../..");
const read = (path: string) => readFileSync(join(root, path), "utf8");
const matches = (text: string, pattern: RegExp) => [...text.matchAll(pattern)].map(m => m[1]);

test("every rebuild note can be found in the index by file name, including notes sharing a number", () => {
  const notes = readdirSync(join(root, "docs/rebuild")).filter(f => f.endsWith(".md"));
  assert.deepEqual(new Set(matches(read("docs/README.md"), /rebuild\/([\w.-]+\.md)/g)), new Set(notes));
});

test("the guide shipped with the HAL names the acts and faults a client can actually meet", () => {
  const guide = read("docs/rebuild/38-hal-service.md");
  const kinds = matches(read("src/Daoris.Hal.Protocol/HalProtocol.cs"), /"([a-z.]+@\d+)"/g);
  assert.ok(kinds.length);
  assert.deepEqual(new Set(matches(guide, /`((?:file|group|proc|lease|watch|hal)\.[a-z]+@\d+)`/g)), new Set(kinds));
  const faults = read("src/Daoris.Hal.Calls/Results.cs").match(/enum Fault\s*\{([^}]*)\}/)![1].match(/\w+/g)!;
  for (const fault of faults) assert.ok(guide.includes(fault), fault);
});

test("the package map gives the direct dependencies of every packed project", () => {
  const rows = read("docs/rebuild/140-packages.md").split("\n").filter(row => row.startsWith("| `src/"));
  const names = new Map([["HAL", "Hal"], ["HAL contracts", "Hal"], ["Git", "Hal.Git"], ["WSL", "Hal.Wsl"]]);
  const map = new Map<string, string>();
  for (const row of rows) {
    const [, paths, , dependencies] = row.split("|");
    for (const path of matches(paths, /`([^`]+)`/g)) map.set(path, dependencies.trim());
  }
  for (const path of packages(root)) {
    const stated = map.get(dirname(path).replaceAll("\\", "/"));
    assert.ok(stated, path);
    const actual = projectItems(root, path).references.map(p => basename(p, ".csproj").replace(/^Daoris\./, "")).sort();
    const choices = stated.split(" or ").map(option => option.split(", ").filter(n => !["SQLite", "Embedded canon", "None"].includes(n)).map(n => names.get(n) ?? n).sort());
    assert.ok(choices.some(choice => choice.join() === actual.join()), path + " lists " + stated + " but references " + actual.join(", "));
  }
});
