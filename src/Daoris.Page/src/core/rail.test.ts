// The rail's width rule: the rail stands beside the pane only where the reading column fits, which depends on the side panel.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { railOn, railQuery } from "./rail.ts";

const tokens = readFileSync(new URL("../tokens.css", import.meta.url), "utf8");
const rem = (name: string): number => Number(new RegExp(`--size-${name}: ([\\d.]+)rem`).exec(tokens)?.[1]);
const wanted = (side: boolean): string => `(min-width: ${(side ? rem("side") : 0) + rem("column") + rem("inspector")}rem)`;

test("the rail stands beside the pane where the side panel if shown, the reading column and the rail fit, and the stylesheet says the same widths", () => {
  assert.equal(railQuery(true), wanted(true));
  assert.equal(railQuery(false), wanted(false));
  const css = readFileSync(new URL("../templates/shell.css", import.meta.url), "utf8");
  for (const side of [true, false]) assert.ok(css.includes(wanted(side)), `shell.css has ${wanted(side)}`);
});

test("hiding the side panel never shows the rail: with no choice of the owner's the rail is on only where it fits beside the pane and the side panel, and a choice stands whatever the width", () => {
  assert.equal(railOn(null, true), true);
  assert.equal(railOn(null, false), false);   // 80rem: the side panel hidden would make room, but the owner asked for no rail
  assert.equal(railOn("shown", false), true);
  assert.equal(railOn("hidden", true), false);
});

test("the stylesheet cuts where the toggles do: no query is closed at 64rem or 45rem, where the script says the wider layout", () => {
  const css = readFileSync(new URL("../templates/shell.css", import.meta.url), "utf8") + readFileSync(new URL("../organisms/title-strip.css", import.meta.url), "utf8");
  assert.ok(!/max-width: (64|45)rem/.test(css));
});
