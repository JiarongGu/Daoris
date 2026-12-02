// The rail's width rule and its kept tab: the rail stands beside the pane only where the reading column fits, which depends on the side panel; the tab is one kept choice.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { railQuery, railTab, setRailTab, tabShown } from "./rail.ts";

const tokens = readFileSync(new URL("../tokens.css", import.meta.url), "utf8");
const rem = (name: string): number => Number(new RegExp(`--size-${name}: ([\\d.]+)rem`).exec(tokens)?.[1]);
const wanted = (side: boolean): string => `(min-width: ${rem("activity") + (side ? rem("side") : 0) + rem("column") + rem("inspector")}rem)`;

test("the rail stands beside the pane where the activity bar, the side panel if shown, the reading column and the rail fit, and the stylesheet says the same widths", () => {
  assert.equal(railQuery(true), wanted(true));
  assert.equal(railQuery(false), wanted(false));
  const css = readFileSync(new URL("../templates/shell.css", import.meta.url), "utf8");
  for (const side of [true, false]) assert.ok(css.includes(wanted(side)), `shell.css has ${wanted(side)}`);
});

test("the tab is one kept choice that a place without cards overrides without changing", () => {
  const kept = new Map<string, string>();
  Object.assign(globalThis, { localStorage: { getItem: (k: string) => kept.get(k) ?? null, setItem: (k: string, v: string) => void kept.set(k, v) } });
  assert.equal(railTab(), "cards");
  setRailTab("assistant");
  assert.equal(railTab(), "assistant");
  assert.equal(tabShown(false, "cards"), "assistant");   // Home has no cards
  assert.equal(tabShown(true, "cards"), "cards");
  setRailTab("cards");
  assert.equal(railTab(), "cards");
});

test("where storage cannot be read or written the tab is kept in memory, starting at the cards", () => {
  const broken = () => { throw new Error("no storage"); };
  Object.assign(globalThis, { localStorage: { getItem: broken, setItem: broken } });
  assert.equal(railTab(), "cards");
  setRailTab("assistant");
  assert.equal(railTab(), "assistant");
});
