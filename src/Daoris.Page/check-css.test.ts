// The stylesheet check: only tokens.css holds a colour, a face, a size, a radius or a duration; the theme twins are held equal; the ported palette keeps its contrast.
import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { contrast, palettes, violations } from "./check-css.ts";

const src = join(import.meta.dirname, "src");
const scratch = join(import.meta.dirname, "..", "..", "_fixtures", "page-css");

function page(files: Record<string, string>): string {
  mkdirSync(scratch, { recursive: true });
  const root = mkdtempSync(join(scratch, "p-"));
  for (const [name, text] of Object.entries(files)) {
    mkdirSync(join(root, name, ".."), { recursive: true });
    writeFileSync(join(root, name), text);
  }
  return root;
}

test("a value outside tokens.css is a violation naming the file, and a role is not", () => {
  const root = page({
    "tokens.css": ":root { --ink: #17191c; --text-small: 0.8125rem; }\n",
    "atoms/bad.css": ".a { color: #fff; background: rgb(1 2 3); font-size: 13px; border-radius: 6px; transition: color 120ms; font-family: Arial; }\n",
    "atoms/good.css": ".a { color: var(--ink); font-size: var(--text-small); border-radius: var(--radius-card); transition: color var(--duration-quick); padding: 0 var(--space-2); border: 1px solid var(--line); }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 6, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css")));
});

test("a length or a line height outside tokens.css is a violation, and 0, a hairline, a percentage and a role are not", () => {
  const root = page({
    "tokens.css": ":root { --space-2: 8px; }\n",
    "atoms/bad.css": ".a { padding: 7px 0.5rem; width: calc(100% - 3px); letter-spacing: 0.01em; border-left: 2px solid var(--line); line-height: 1.55; min-width: 12ch; }\n",
    "atoms/good.css": ".a { padding: 0 var(--space-2); width: calc(100% - var(--space-2)); height: 1px; inset: 50%; margin: -1px; border: 1px solid var(--line); line-height: var(--leading-body); flex: 1 1 0; grid-template-columns: minmax(0, 1fr) auto; z-index: 2; }\n@media (max-width: 45rem) { .a { gap: 0; } }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 6, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css")));
});

test("each theme twin holds the same colours as the palette it copies", () => {
  const css = readFileSync(join(src, "tokens.css"), "utf8");
  const { light, dark, lightChosen, darkChosen } = palettes(css);

  assert.ok(Object.keys(light).length > 20 && Object.keys(dark).length > 20);
  assert.deepEqual(lightChosen, light);
  assert.deepEqual(darkChosen, dark);
  assert.deepEqual(Object.keys(dark).sort(), Object.keys(light).sort());
});

test("every ink holds 4.5:1 on every surface and every edge and mark 3:1, in both themes", () => {
  const { light, dark } = palettes(readFileSync(join(src, "tokens.css"), "utf8"));
  for (const [name, p] of Object.entries({ light, dark })) {
    for (const surface of ["page", "raised", "sunken"]) {
      for (const ink of ["ink", "ink-soft", "ink-faint", "accent-ink", "you-ink", "fail-ink", "ok-ink"])
        assert.ok(contrast(p[ink], p[surface]) >= 4.5, `${name}: ${ink} on ${surface} is ${contrast(p[ink], p[surface]).toFixed(2)}`);
      assert.ok(contrast(p["line-strong"], p[surface]) >= 3, `${name}: line-strong on ${surface}`);
      for (const mark of ["accent", "you", "fail", "ok"]) assert.ok(contrast(p[mark], p[surface]) >= 3, `${name}: ${mark} on ${surface}`);
    }
    assert.ok(contrast(p["on-accent"], p["accent"]) >= 4.5, `${name}: on-accent`);
    assert.ok(contrast(p["on-you"], p["you"]) >= 4.5, `${name}: on-you`);
    assert.ok(contrast(p["accent-ink"], p["accent-soft"]) >= 4.5 && contrast(p["you-ink"], p["you-soft"]) >= 4.5, `${name}: ink on soft`);
  }
});

test("the page's stylesheets as they stand hold no value outside tokens.css", () => {
  assert.deepEqual(violations(src), []);
});
