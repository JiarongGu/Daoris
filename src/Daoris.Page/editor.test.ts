// Words reach the editor in more ways than its keys: a program sets them through the system's accessibility, the page puts them back, an input method makes
// them out of several strokes. Each check runs in a real browser and the application hears of each change once.
import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { build } from "vite";
import { frames } from "./src/gallery/frames.ts";
import { visit, type Site } from "./headless.ts";
import { components } from "./vite.config.ts";

const html = `<!doctype html><html lang="en"><link rel="stylesheet" href="editor.css"><body><div id="root"></div><script type="module" src="editor.js"></script></body></html>`;

async function drawn(): Promise<Site> {
  const made = await build({
    configFile: false, root: join(import.meta.dirname, "src"), mode: "development", logLevel: "error", resolve: components,
    build: { write: false, minify: false, target: "esnext", cssCodeSplit: false, reportCompressedSize: false, rollupOptions: {
      input: join(import.meta.dirname, "src/gallery/editor.test.tsx"),
      output: { inlineDynamicImports: true, entryFileNames: "editor.js", assetFileNames: (asset) => asset.names[0]?.endsWith(".css") ? "editor.css" : "[name][extname]" } } },
  });
  const files = [made].flat().flatMap((one) => ("output" in one ? one.output : []));
  return new Map([["gallery.html", html], ...files.map((file) => [file.fileName, file.type === "chunk" ? file.code : file.source] as const)]);
}

const checks = {
  "words filled in from outside replace the hint and reach the application": "filled-empty",
  "words filled in between typing are a step of their own": "filled-between-typing",
  "words filled in over a reference can be taken back": "filled-over-a-reference",
  "what the editor draws itself is not told as a change": "drawn-by-itself",
  "words that cannot be changed stay as they are": "not-to-be-changed",
};

const walked = drawn().then((site) => visit(site, Object.values(checks).map((id) => ({ id, frame: frames[0]! }))));
for (const [name, id] of Object.entries(checks)) test(name, async () => {
  const { missed, unfinished, ended } = await walked;
  assert.deepEqual([missed.find(({ shot }) => shot.id === id)?.why.split("\n")[0], unfinished.some((shot) => shot.id === id), ended], [undefined, false, undefined]);
});
