// The stylesheet check: only tokens.css holds a colour, a face, a size, a weight, a radius or a duration, and every var() names a defined property alone; the theme twins are
// held equal; the ported palette keeps its contrast.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { fixture } from "../../tools/rebuild/fixture.ts";
import { join } from "node:path";
import { contrast, palettes, violations } from "./check-css.ts";

const src = join(import.meta.dirname, "src");
const page = (files: Record<string, string>) => fixture("page-css", files);

function compare(name: string, count: number, bad: string, good: string, reason = "") {
  test(name, () => {
    const found = violations(page({
      "tokens.css": readFileSync(join(src, "tokens.css"), "utf8"),
      "atoms/bad.css": bad,
      "atoms/good.css": good,
    }));
    assert.equal(found.length, count, found.join("\n"));
    assert.ok(found.every(line => line.includes("atoms/bad.css") && line.includes(reason)));
  });
}

compare("only tokens hold colour, size, radius, duration and face values", 6,
  ".a { color: #fff; background: rgb(1 2 3); font-size: 13px; border-radius: 6px; transition: color 120ms; font-family: Arial; }",
  ".a { color: var(--ink); font-size: var(--text-small); border-radius: var(--radius-card); transition: color var(--duration-quick); padding: 0 var(--space-2); border: 1px solid var(--line); }");
compare("lengths and line heights allow zero, a hairline, a percentage or a role", 6,
  ".a { padding: 7px 0.5rem; width: calc(100% - 3px); letter-spacing: 0.01em; border-left: 2px solid var(--line); line-height: 1.55; min-width: 12ch; }",
  ".a { padding: 0 var(--space-2); width: calc(100% - var(--space-2)); height: 1px; inset: 50%; margin: -1px; border: 1px solid var(--line); line-height: var(--leading-body); flex: 1 1 0; grid-template-columns: minmax(0, 1fr) auto; z-index: 2; }\n@media (max-width: 45rem) { .a { gap: 0; } }");
compare("only tokens hold literal font weights", 3,
  ".a { font-weight: 600; } .b { font-weight: normal; } .c { font: bold var(--text-small) var(--font-ui); }",
  ".a { font-weight: var(--weight-strong); } .b { font: inherit; }", "weight");
compare("a var() fallback fails even when it names another token", 2,
  ".a { transition: color var(--duration-quick, 0.12s); padding: var(--space-2, var(--space-2)); }",
  ".a { transition: color var(--duration-quick); padding: var(--space-2); }", "fallback");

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

test("the page and the independent components name the same colour alike, by day and by night", () => {
  const { light, dark } = palettes(readFileSync(join(src, "tokens.css"), "utf8"));
  const theirs = new Map(Array.from(readFileSync(join(import.meta.dirname, "../../packages/ui/src/foundation/tokens.css"), "utf8")
    .matchAll(/--du-([\w-]+): light-dark\((#[\da-f]{6}), (#[\da-f]{6})\)/g), ([, name, day, night]) => [name, { day, night }]));
  const pairs = [["raised", "bg"], ["overlay", "surface"], ["page", "sunken"], ["ink", "ink"], ["ink-disabled", "disabled"],
    ...[["accent", "accent"], ["fail", "danger"], ["ok", "success"], ["you", "warning"]].flatMap(([own, their]) =>
      [[own, their], [own + "-ink", their + "-ink"], [own + "-soft", their + "-soft"], ...own === "ok" ? [] : [["on-" + own, "on-" + their]]])];

  for (const [own, their] of pairs) assert.deepEqual({ day: light[own!], night: dark[own!] }, theirs.get(their!), `${own} is ${their}`);
});

test("every ink holds 4.5:1 on every surface and every edge and mark 3:1, in both themes", () => {
  const css = readFileSync(join(src, "tokens.css"), "utf8");
  const { light, dark } = palettes(css);
  // Shenora reads the native close colours by name, outside CSS var().
  const close = Object.fromEntries(Array.from(css.matchAll(/--([\w-]*close[\w-]*): (#[\da-f]+);/g), m => [m[1], m[2]]));
  for (const field of ["close", "close-pressed"])
    assert.ok(close["on-close"] && close[field] && contrast(close["on-close"], close[field]) >= 4.5, field);
  for (const [name, p] of Object.entries({ light, dark })) {
    for (const surface of ["page", "raised", "sunken", "overlay", "hover", "selected"]) {
      for (const ink of ["ink", "ink-soft", "ink-faint", "accent-ink", "you-ink", "fail-ink", "ok-ink"])
        assert.ok(contrast(p[ink], p[surface]) >= 4.5, `${name}: ${ink} on ${surface} is ${contrast(p[ink], p[surface]).toFixed(2)}`);
      assert.ok(contrast(p["line-strong"], p[surface]) >= 3, `${name}: line-strong on ${surface}`);
      for (const mark of ["accent", "you", "fail", "ok"]) assert.ok(contrast(p[mark], p[surface]) >= 3, `${name}: ${mark} on ${surface}`);
    }
    assert.ok(contrast(p["on-accent"], p["accent"]) >= 4.5, `${name}: on-accent`);
    assert.ok(contrast(p["on-you"], p["you"]) >= 4.5, `${name}: on-you`);
    for (const [ink, soft] of [["accent-ink", "accent-soft"], ["you-ink", "you-soft"], ["fail-ink", "fail-soft"], ["ok-ink", "ok-soft"], ["ink", "you-soft"], ["ink", "fail-soft"], ["ink", "ok-soft"]])
      assert.ok(contrast(p[ink], p[soft]) >= 4.5, `${name}: ${ink} on ${soft}`);
    // The white reading surface stands clear of the light rail. Dark mode preserves that hierarchy.
    assert.ok(contrast(p.raised, "#000000") > contrast(p.page, "#000000"), name);
    if (name === "light") assert.equal(p.raised, "#ffffff");
    for (const grey of ["page", "raised", "sunken", "overlay", "hover", "selected", "line", "ink", "ink-soft", "ink-faint"]) {
      const [red, green, blue] = [1, 3, 5].map(i => parseInt(p[grey].slice(i, i + 2), 16));
      assert.ok(Math.max(red, green, blue) - Math.min(red, green, blue) <= 18, `${name}: ${grey} is a quiet grey`);
    }
  }
});

test("surfaces can space a layout but cannot restyle shared components, even through a state selector", () => {
  const root = page({
    "tokens.css": ":root { --ink: #17191c; --space: 0; }",
    "atoms/text.css": ".text.strong { color: var(--ink); } .paragraph { margin: 0; }",
    "organisms/feed.tsx": '<Box region="feed" />',
    "organisms/feed.css": '[data-region="feed"] { gap: var(--space); } .feed .strong:hover { color: var(--ink); } .feed > p { margin-block: 0; }',
    "templates/window.css": "@media (width > 40rem) { .side :is(.text, .paragraph) { padding: var(--space); } }",
    "places/write.css": ".form label { row-gap: 0; } .nav [aria-current] { background-color: var(--ink); }",
  });
  assert.equal(violations(root).length, 5);
});

test("root and new sheets obey the surface rules, including under media", () => {
  const rule = "@media screen { .title-strip .button { color: var(--ink); } }";
  const found = violations(page({ "tokens.css": ":root { --ink: #000; }", "base.css": rule, "new/pane.css": rule }));
  assert.equal(found.length, 2);
});

test("a layout cannot hide a dynamic component variant with the same name", () => {
  const found = violations(page({
    "atoms/button.tsx": '<button className={variant} />',
    "places/home.tsx": '<Box className="default" />',
    "places/home.css": ".default { display: none !important; }",
  }));
  assert.ok(found.some(line => line.includes(".default")));
});

test("a container cannot change the ink or type of untoned children", () => {
  const root = page({
    "tokens.css": ":root { --ink: #000; --size: 1rem; }",
    "atoms/box.css": "[data-tone] { color: var(--ink); font-size: var(--size); }",
  });
  assert.equal(violations(root).length, 2);
});

test("a surface only lays out its own regions, including inside a media query", () => {
  const bad = ["color: var(--ink)", "font-size: var(--ink)", "font-weight: var(--ink)", "line-height: var(--ink)",
    "opacity: .5", "box-shadow: none", "text-align: left", "padding: 0", "all: inherit", "--ink: inherit"];
  const rail = '[data-region="rail"]';
  const targets = ["div", "a", "dt", "summary", rail + " > :first-child", rail + " .button", ".button",
    ...["foreign", "borrowed", "choice", "disclosure"].map(name => `[data-region="${name}"]`)];
  const root = page({
    "tokens.css": ":root { --ink: #17191c; }",
    "atoms/button.css": ".button { color: var(--ink); }",
    "places/home.tsx": '<Box region="borrowed" />',
    "templates/shell.tsx": '<><Box region="rail" /><Box region="borrowed" /><Button region="choice" /><Box as="summary" region="disclosure" /><Box {...props} /></>',
    "templates/shell.css": "@media (width > 40rem) { " + rail + " { display: grid; gap: 0; height: 100%; " + bad.join("; ") +
      " } " + targets.map(selector => selector + " { width: 100%; }").join(" ") + " }",
  });
  const found = violations(root);
  assert.equal(found.length, bad.length + targets.length + 1, found.join("\n"));
  assert.ok(found.some(line => line.includes("spread")));
});

test("neither an inline nor a forwarded spread can give a button a Box region", () => {
  const found = violations(page({
    "places/home.tsx": `const props = { "data-region": "rail" };
      <><Box region="rail" /><Button {...props} /><Button {...{"data-region":"rail"}} /></>`,
    "places/home.css": '[data-region="rail"] { display: none; }',
  }));
  assert.equal(found.filter(line => line.includes("spread")).length, 2);
});

test("Box treatments cannot target an unrelated main or scroll class", () => {
  const found = violations(page({
    "atoms/box.css": "main { overflow-wrap: anywhere; } .scroll:focus-visible { height: 100%; }",
  }));
  assert.equal(found.length, 2);
});

test("the page's stylesheets as they stand hold no value outside tokens.css", () => {
  assert.deepEqual(violations(src), []);
});
