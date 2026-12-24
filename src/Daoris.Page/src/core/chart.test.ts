// What the charts may not get wrong: a figure nobody reported is never a zero, a window that has reset is never current, and a day keeps its place.
import { test } from "node:test";
import assert from "node:assert/strict";
import type { ProviderView, UsageDay } from "../gen/views.ts";
import { daysThrough, total } from "./chart.ts";
import { holdClock } from "./clock.ts";
import { quotaWindow, windowLength } from "./quota.ts";
import { amountOf, both, daily, resetsOf } from "./usage.ts";

const day = (day: string, input?: number, output?: number): UsageDay =>
  ({ day, provider: "Meadow", role: "builder", input, output, readings: [{ session: "1", turn: 1, ended: day + "T10:00:00Z", input, output }] });

test("figures nobody reported stay apart from zero in a sum and a day", () => {
  assert.equal(total([undefined, undefined]), undefined);
  assert.equal(total([undefined, 0]), 0);
  const amount = amountOf([day("2026-12-01", 200, 40), day("2026-12-01")]);
  assert.deepEqual([both(amount), amount.turns, amount.unread], [240, 2, 1]);
  assert.equal(both(amountOf([day("2026-12-01")])), undefined);
});

test("a quiet day keeps its place between two busy ones, across a month's end", () => {
  assert.deepEqual(daysThrough(["2026-12-02", "2026-11-29"]), ["2026-11-29", "2026-11-30", "2026-12-01", "2026-12-02"]);
  // The days run on to today, so "the last fourteen days" never ends on the last day somebody worked.
  holdClock("2026-12-05T12:00:00Z");
  assert.deepEqual(daily([day("2026-12-03", 1), day("2026-12-01", 1)]).map(item => item.rows.length), [1, 0, 1, 0, 0]);
  assert.deepEqual(daily([]), []);
});

test("a quota window keeps the duration the driver reported, even with an opaque name", () => {
  assert.equal(windowLength({ window: "opaque", period: { minutes: 37 } }), 37 * 60_000);
  assert.equal(windowLength({ window: "Meadow/300m" }), undefined);
  assert.equal(quotaWindow({ window: "Meadow/300m" }), "Meadow/300m");
});

test("one instant that frees several accounts is told once, with each of them", () => {
  const at = "2026-12-01T13:00:00Z", quota = { window: "opaque", period: { minutes: 37 }, status: "allowed", blocks: false, resets: at };
  const provider = { provider: "Meadow", accounts: [], byCode: false, ignoreCase: false, sharedResets: [], sites: [], variables: [], reported: [
    { name: "day", usage: [{ at, percent: true, quota }] }, { name: "night", usage: [], limit: { at, resets: at } }] } satisfies ProviderView;
  const [reset, ...others] = resetsOf([provider]);
  assert.equal(others.length, 0);
  assert.deepEqual(reset?.accounts, [{ name: "day", windows: [quota], turn: false }, { name: "night", windows: [], turn: true }]);
  assert.equal(reset?.blocked, true);
});
