// What a person writes while something else changes the box: only their own words are added to what is there now. The box itself is put to the test in the
// gallery (`return-unsent`), where it has a browser.
import { test } from "node:test";
import assert from "node:assert/strict";
import type { PromptDraft, PromptToken } from "@daoris/ui/prompt";
import { createServer } from "vite";
import { components } from "./vite.config.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const { draftOf, draftText, movePosition, rebaseDraft } = await vite.ssrLoadModule("../Daoris.UI/src/prompt/core/draft.ts").finally(() => vite.close()) as typeof import("../Daoris.UI/src/prompt/core/draft.ts");

// `over` is what was selected when they began to write, where that is known.
const moved = (base: string, next: string, now: string, over?: string) => draftText(rebaseDraft({ draft: draftOf(base), ...over !== undefined && { start: base.indexOf(over), end: base.indexOf(over) + over.length } }, draftOf(next), draftOf(now)));

test("words written on a box that has changed meanwhile are added to what is there now", () => {
  assert.equal(moved("第一句", "第一句第二", ""), "第二", "the sentence that went out does not come back");
  assert.equal(moved("第一句 还有", "第一句 还有第二", "还有"), "还有第二", "what was typed before it left stays in front");
  assert.equal(moved("啊啊", "啊啊啊", ""), "啊");
  assert.equal(moved("第一句", "第二", "", "第一句"), "第二", "typing over a selection takes nothing back");
  assert.equal(moved("第一句", "第一", ""), "", "neither does deleting from it");
  assert.equal(moved("下一句", "下一句话", "退回来的\n\n下一句"), "退回来的\n\n下一句话", "words brought back in front stay there");
  assert.equal(moved("一", "一二", "一"), "一二");
  assert.equal(moved("😀", "😀😁", ""), "😁", "a character of two halves is never cut");
  assert.equal(moved("a😀", "a😁", "a😀 b"), "a😁 b");
});

test("a reference goes along whole, and the caret keeps to the words under it", () => {
  const file: PromptToken = { id: "tide.csv", kind: "file", label: "tide.csv", text: "@tide.csv" }, other = { ...file, id: "moon.csv", label: "moon.csv", text: "@moon.csv" };
  const base: PromptDraft = ["看看 ", file], next: PromptDraft = ["看看 ", other];
  assert.deepEqual(rebaseDraft({ draft: base }, next, ["先", ...base]), ["先看看 ", other], "one reference in the place of another is a change");
  assert.deepEqual(["第一句|", "|第一句", "第|一句"].map(text => movePosition(draftOf("第一句"), draftOf(""), text.indexOf("|"))), [0, 0, 0]);
  assert.equal(movePosition(draftOf("发出去的话，正写着的"), draftOf("正写着的"), 8), 2);
  assert.equal(movePosition(draftOf(""), draftOf("放回来的话"), 0), 5);
});
