// The layer check fails an upward import and an element made outside the atoms, and passes the page as it stands.
import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { violations } from "./check-layers.ts";

const scratch = join(import.meta.dirname, "..", "..", "_fixtures", "page-layers");

function page(files: Record<string, string>): string {
  mkdirSync(scratch, { recursive: true });
  const root = mkdtempSync(join(scratch, "p-"));
  for (const [name, text] of Object.entries(files)) {
    mkdirSync(join(root, name, ".."), { recursive: true });
    writeFileSync(join(root, name), text);
  }
  return root;
}

test("an upward import is a violation naming both files", () => {
  const root = page({
    "atoms/text.ts": `import { stateMark } from "../molecules/state-mark.ts";\nexport const t = 1;\n`,
    "molecules/state-mark.ts": `import { text } from "../atoms/text.ts";\nexport const stateMark = 1;\n`,
  });
  const found = violations(root);
  assert.equal(found.length, 1);
  assert.match(found[0], /atoms\/text\.ts.*molecules\/state-mark\.ts/);
});

test("core imports no layer, and a layer may import core", () => {
  const root = page({
    "core/store.ts": `import { text } from "../atoms/text.ts";\n`,
    "atoms/text.ts": `import { rows } from "../core/store.ts";\n`,
  });
  const found = violations(root);
  assert.equal(found.length, 1);
  assert.match(found[0], /core\/store\.ts/);
});

test("an element made outside the atoms is a violation, inside them it is not", () => {
  const root = page({
    "atoms/dom.ts": `export const h = () => document.createElement("div");\n`,
    "molecules/bad.ts": `export const x = () => { const e = document.createElement("p"); e.innerHTML = "<b>x</b>"; return e; };\n`,
  });
  const found = violations(root);
  assert.equal(found.length, 2);
  assert.ok(found.every((f) => f.includes("molecules/bad.ts")));
});

test("the page as it stands has none", () => {
  assert.deepEqual(violations(join(import.meta.dirname, "src")), []);
});
