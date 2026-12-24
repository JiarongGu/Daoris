// What floats over a page behaves in one way, whichever part of the component library drew it: how it follows its control, what closes it, where the focus goes.
// The library's own components run in a real browser. Each check names all that went wrong with its subject.
import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { build } from "vite";
import { frames } from "./src/gallery/frames.ts";
import { visit, type Site } from "./headless.ts";
import { components } from "./vite.config.ts";

const html = `<!doctype html><html lang="en"><link rel="stylesheet" href="overlays.css"><body><div id="root"></div><script type="module" src="overlays.js"></script></body></html>`;

async function drawn(): Promise<Site> {
  const made = await build({
    configFile: false, root: join(import.meta.dirname, "src"), mode: "development", logLevel: "error", resolve: components,
    build: { write: false, minify: false, target: "esnext", cssCodeSplit: false, reportCompressedSize: false, rollupOptions: {
      input: join(import.meta.dirname, "../Daoris.UI/catalog/overlays.tsx"),
      output: { inlineDynamicImports: true, entryFileNames: "overlays.js", assetFileNames: (asset) => asset.names[0]?.endsWith(".css") ? "overlays.css" : "[name][extname]" } } },
  });
  const files = [made].flat().flatMap((one) => ("output" in one ? one.output : []));
  return new Map([["gallery.html", html], ...files.map((file) => [file.fileName, file.type === "chunk" ? file.code : file.source] as const)]);
}

const groups = {
  "a menu beside a control": ["context-menu", "data-menu", "developer-menu", "conversation-menu", "workspace-menu", "artifacts-menu", "files-menu", "media-menu"],
  "a menu of a few fixed entries": ["data-filter", "documents-zoom"],
  "a panel beside a control": ["context-panel", "data-panel", "developer-panel", "documents-panel", "forms-panel", "prompt-panel", "calendar-panel"],
  "a menu where the pointer asked": ["data-point", "developer-point", "conversation-point"],
  "a dialog": ["context-dialog", "forms-dialog", "artifacts-dialog", "calendar-dialog", "files-dialog", "media-dialog"],
  "a dialog that cannot be left yet": ["context-dialog-busy", "artifacts-dialog-busy", "files-dialog-busy"],
  "a few to choose from": ["context-segments", "data-segments", "developer-segments", "documents-segments", "files-segments", "media-segments", "prompt-segments", "artifacts-segments"],
};

// One browser for all of them; each group then answers for its own.
const walked = drawn().then((site) => visit(site, Object.values(groups).flat().map((id) => ({ id, frame: frames[0]! }))));
for (const [name, ids] of Object.entries(groups)) test(name, async () => {
  const { missed, unfinished, ended } = await walked;
  const own = missed.filter(({ shot }) => ids.includes(shot.id)).map(({ shot, why }) => `${shot.id}: ${why.split("\n")[0]}`);
  assert.deepEqual([own.sort(), unfinished.filter(({ id }) => ids.includes(id)).map(({ id }) => id), ended], [[], [], undefined]);
});
