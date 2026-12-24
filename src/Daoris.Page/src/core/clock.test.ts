// The page's one clock: held at an instant (as the gallery holds it), every reading the page makes tells time from that instant, so a capture is the same on any day.
import { test } from "node:test";
import assert from "node:assert/strict";
import { ago } from "./age.ts";
import { holdClock, now } from "./clock.ts";
import { lang, short } from "./translate.ts";

const held = "2026-12-01T12:00:00Z";

test("a held clock is the instant how long ago and whether it is today are told from", () => {
  holdClock(held);

  assert.equal(now(), Date.parse(held));
  assert.equal(ago("2026-12-01T11:59:45Z"), lang === "zh-Hans" ? "刚刚" : "Just now");
  assert.equal(ago("2026-12-01T11:22:00Z"), new Intl.NumberFormat(lang, { style: "unit", unit: "minute", unitDisplay: "narrow" }).format(38));
  assert.equal(short(held), new Intl.DateTimeFormat(lang, { timeStyle: "short" }).format(new Date(held)));
});
