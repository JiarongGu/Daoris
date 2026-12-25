// What floats over a page behaves in one way, whichever part of the component library drew it: how it follows its control, what closes it, where the focus goes.
// The library's own components run in a real browser. Each check names all that went wrong with its subject.
import { test } from "node:test";
import assert from "node:assert/strict";
import { frames } from "./src/gallery/frames.ts";
import { buildScene, visit } from "./headless.ts";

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
const walked = buildScene("../../packages/ui/catalog/overlays.tsx").then((site) => visit(site, Object.values(groups).flat().map((id) => ({ id, frame: frames[0]! }))));
for (const [name, ids] of Object.entries(groups)) test(name, async () => {
  const { missed, unfinished, ended } = await walked;
  const own = missed.filter(({ shot }) => ids.includes(shot.id)).map(({ shot, why }) => `${shot.id}: ${why.split("\n")[0]}`);
  assert.deepEqual([own.sort(), unfinished.filter(({ id }) => ids.includes(id)).map(({ id }) => id), ended], [[], [], undefined]);
});
