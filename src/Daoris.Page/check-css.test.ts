// The stylesheet check: only tokens.css holds a colour, a face, a size, a weight, a radius or a duration, and every var() names a defined property alone; the theme twins are
// held equal; the ported palette keeps its contrast.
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
    "tokens.css": ":root { --ink: #17191c; --text-small: 0.8125rem; --radius-card: 8px; --duration-quick: 120ms; --space-2: 8px; --line: #ddd; }\n",
    "atoms/bad.css": ".a { color: #fff; background: rgb(1 2 3); font-size: 13px; border-radius: 6px; transition: color 120ms; font-family: Arial; }\n",
    "atoms/good.css": ".a { color: var(--ink); font-size: var(--text-small); border-radius: var(--radius-card); transition: color var(--duration-quick); padding: 0 var(--space-2); border: 1px solid var(--line); }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 6, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css")));
});

test("a length or a line height outside tokens.css is a violation, and 0, a hairline, a percentage and a role are not", () => {
  const root = page({
    "tokens.css": ":root { --space-2: 8px; --line: #ddd; --leading-body: 1.25rem; }\n",
    "atoms/bad.css": ".a { padding: 7px 0.5rem; width: calc(100% - 3px); letter-spacing: 0.01em; border-left: 2px solid var(--line); line-height: 1.55; min-width: 12ch; }\n",
    "atoms/good.css": ".a { padding: 0 var(--space-2); width: calc(100% - var(--space-2)); height: 1px; inset: 50%; margin: -1px; border: 1px solid var(--line); line-height: var(--leading-body); flex: 1 1 0; grid-template-columns: minmax(0, 1fr) auto; z-index: 2; }\n@media (max-width: 45rem) { .a { gap: 0; } }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 6, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css")));
});

test("a literal font weight outside tokens.css is a violation, and a weight token is not", () => {
  const root = page({
    "tokens.css": ":root { --weight-strong: 600; --text-small: 0.8125rem; --font-ui: system-ui; }\n",
    "atoms/bad.css": ".a { font-weight: 600; } .b { font-weight: normal; } .c { font: bold var(--text-small) var(--font-ui); }\n",
    "atoms/good.css": ".a { font-weight: var(--weight-strong); } .b { font: inherit; }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 3, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css") && f.includes("weight")));
});

test("a var() with a fallback is a violation, even where both sides name tokens", () => {
  const root = page({
    "tokens.css": ":root { --duration-quick: 120ms; --space-2: 8px; }\n",
    "atoms/bad.css": ".a { transition: color var(--duration-quick, 0.12s); padding: var(--space-2, var(--space-2)); }\n",
    "atoms/good.css": ".a { transition: color var(--duration-quick); padding: var(--space-2); }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 2, found.join("\n"));
  assert.ok(found.every((f) => f.includes("atoms/bad.css") && f.includes("fallback")));
});

test("only tokens.css can define or register properties, including a sheet's own defaults", () => {
  const root = page({
    "tokens.css": ":root { --space-2: 8px; }\n@media (prefers-color-scheme: dark) { :root { --ink: #fff; } }\n",
    "molecules/dialog.css": ".dialog { width: var(--dialog-width); color: var(--ink); }\n",
    "organisms/palette.css": ".palette { --dialog-width: var(--space-2); }\n",
    "organisms/rail.css": ".r { transition: transform var(--duration-fast); }\n",
    "templates/shell.css": ":root { --panel-width: var(--space-2); }\n.s { width: var(--panel-width); }\n",
    "atoms/spin.css": "@property --turn { syntax: \"<angle>\"; inherits: false; initial-value: 0deg; }\n.s { rotate: var(--turn); }\n",
  });

  const found = violations(root);

  for (const file of ["palette", "shell", "spin"]) assert.ok(found.some(f => f.includes(file + ".css")), file);
  assert.ok(found.some((f) => f.includes("molecules/dialog.css") && f.includes("--dialog-width")));
  assert.ok(found.some((f) => f.includes("organisms/rail.css") && f.includes("--duration-fast")));
});

test("tokens.css too names a role alone and only one it defines, while it holds the values", () => {
  const root = page({
    "tokens.css": ":root { --space-2: 8px; --gap: var(--space-2); --pad: var(--space-2, 4px); --edge: var(--nowhere); }\n",
  });

  const found = violations(root);

  assert.equal(found.length, 2, found.join("\n"));
  assert.ok(found.some((f) => f.includes("fallback")) && found.some((f) => f.includes("--nowhere")));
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
  const css = readFileSync(join(src, "tokens.css"), "utf8");
  const { light, dark } = palettes(css);
  // Shenora reads the native close colours by name, outside CSS var().
  const close = Object.fromEntries(Array.from(css.matchAll(/--([\w-]*close[\w-]*): (#[\da-f]+);/g), m => [m[1], m[2]]));
  for (const field of ["close", "close-pressed"])
    assert.ok(close["on-close"] && close[field] && contrast(close["on-close"], close[field]) >= 4.5, field);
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

test("surfaces can space a layout but cannot restyle shared components, even through a state selector", () => {
  const root = page({
    "tokens.css": ":root { --ink: #17191c; --space: 0; }",
    "atoms/text.css": ".text.strong { color: var(--ink); } .paragraph { margin: 0; }",
    "organisms/feed.tsx": '<Box className="feed" />',
    "organisms/feed.css": ".feed { gap: var(--space); } .feed .strong:hover { color: var(--ink); } .feed > p { margin-block: 0; }",
    "templates/window.css": "@media (width > 40rem) { .side :is(.text, .paragraph) { padding: var(--space); } }",
    "places/write.css": ".form label { row-gap: 0; } .nav [aria-current] { background-color: var(--ink); }",
  });
  assert.equal(violations(root).length, 5);
});

test("a surface only lays out its own regions, including inside a media query", () => {
  const bad = ["color: var(--ink)", "font-size: var(--ink)", "font-weight: var(--ink)", "line-height: var(--ink)",
    "opacity: .5", "box-shadow: none", "text-align: left", "padding: 0", "all: inherit", "--ink: inherit"];
  const targets = ["div", "a", "dt", "summary", ".rail > :first-child", ".rail .button", ".button", ".foreign",
    ".borrowed", ".choice", ".disclosure"];
  const root = page({
    "tokens.css": ":root { --ink: #17191c; }",
    "atoms/button.css": ".button { color: var(--ink); }",
    "places/home.tsx": '<Box className="borrowed" />',
    "templates/shell.tsx": '<><Box className="rail borrowed choice" /><Button className="choice" /><Box as="summary" className="disclosure" /></>',
    "templates/shell.css": "@media (width > 40rem) { .rail { display: grid; gap: 0; height: 100%; " + bad.join("; ") +
      " } " + targets.map(selector => selector + " { width: 100%; }").join(" ") + " }",
  });
  const found = violations(root);
  assert.equal(found.length, bad.length + targets.length, found.join("\n"));
});

test("the page's stylesheets as they stand hold no value outside tokens.css", () => {
  assert.deepEqual(violations(src), []);
});
