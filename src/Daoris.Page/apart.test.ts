// The page's sheets stop where an independent component begins, and the values and the components' own sheets stay as they are.
import { test } from "node:test";
import assert from "node:assert/strict";
import postcss from "postcss";
import { apart, reach } from "./apart.ts";

const sheet = (from: string, css: string) => postcss([apart()]).process(css, { from }).root;

test("a sheet of the page is scoped as a whole, except what a name has to find from anywhere", () => {
  const root = sheet("/daoris/src/Daoris.Page/src/atoms/button.css",
    "button { color: var(--ink); }\n@media (max-width: 45rem) { button { gap: 0; } }\n@keyframes turn { to { rotate: 1turn; } }");
  const [frames, scope] = root.nodes;

  assert.equal(root.nodes.length, 2);
  assert.ok(frames?.type === "atrule" && frames.name === "keyframes");
  assert.ok(scope?.type === "atrule" && scope.name === "scope" && scope.params === reach);
  assert.deepEqual(scope.nodes?.map(node => node.type === "rule" ? node.selector : node.type === "atrule" && node.name), ["button", "media"]);
});

test("the values, the ground and the components' sheets are left alone", () => {
  const css = ":root { --ink: #21201c; }";
  for (const file of ["/daoris/src/Daoris.Page/src/tokens.css", "/daoris/src/Daoris.Page/src/atoms/ground.css", "/daoris/src/Daoris.UI/src/foundation/button.css",
    "D:\\daoris\\src\\Daoris.Page\\node_modules\\some\\sheet.css"]) assert.equal(sheet(file, css).toString(), css, file);
});
