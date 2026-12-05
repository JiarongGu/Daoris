// The panel's width rule: it stands beside the pane wherever its least (220) and the pane's floor (320) fit, whatever the side panel does; the sidebar never gives way to it.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { railOn, railQuery } from "./rail.ts";
import { LEAVE_PANE, MIN_PANEL } from "./pane.ts";

const css = readFileSync(new URL("../templates/shell.css", import.meta.url), "utf8");

test("the panel stands beside the pane from its least plus the pane's floor, with or without the side panel, and the stylesheet says the same width and clamps the column to the same two limits", () => {
  const wanted = `(min-width: ${(MIN_PANEL + LEAVE_PANE) / 16}rem)`;
  assert.equal(railQuery(), wanted);
  assert.ok(css.includes(wanted), `shell.css has ${wanted}`);
  const tokens = readFileSync(new URL("../tokens.css", import.meta.url), "utf8");
  assert.ok(tokens.includes(`--size-panel-min: ${MIN_PANEL}px`) && tokens.includes(`--size-pane-floor: ${LEAVE_PANE}px`) && css.includes("clamp(var(--size-panel-min)"), "the column is clamped between the least and what leaves the pane its floor");
  assert.ok(!css.includes("89.75rem") && !css.includes("71rem"), "no breakpoint from the token's width");
});

test("with no choice of the owner's the panel is on wherever it fits, and a choice stands whatever the width", () => {
  assert.equal(railOn(null, true), true);
  assert.equal(railOn(null, false), false);
  assert.equal(railOn("shown", false), true);
  assert.equal(railOn("hidden", true), false);
});

test("the stylesheet cuts where the toggles do: no query is closed at 64rem or 45rem, where the script says the wider layout", () => {
  const all = css + readFileSync(new URL("../organisms/title-strip.css", import.meta.url), "utf8");
  assert.ok(!/max-width: (64|45)rem/.test(all));
});
