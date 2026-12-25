// What the usage, limit and load displays may not get wrong: a figure nobody reported is never nought, a share short of the whole is never all of it, and a
// span of days ends today.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement, type ReactNode } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { niceAxis, runs } from "../../packages/ui/src/data/core/scale.ts";
import { forecast, isOver } from "../../packages/ui/src/operations/core/limits.ts";
import { holdClock } from "./src/core/clock.ts";
import { components } from "./vite.config.ts";
import type { UsageDay } from "./src/gen/views.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [data, { WordsProvider, english, chinese }, { LimitMeter, OperationsProvider }, usage, clock, consumption] = await Promise.all(
  ["@daoris/ui/data", "@daoris/ui/foundation", "@daoris/ui/operations", "/src/core/usage.ts", "/src/core/clock.ts", "/src/molecules/consumption.tsx"].map(path => vite.ssrLoadModule(path))).finally(() => vite.close()) as any[];
const { BarChart, CalendarHeat, ChartViewContext, RankBars } = data;

const draw = (words: object, node: ReactNode) => renderToStaticMarkup(createElement(WordsProvider, { words }, node));
const plain = (html: string) => html.replace(/<[^>]*>/g, " ").replace(/\s+/g, " ").trim();
/// A chart's own table, a list of its cells for each row.
const table = (node: ReactNode, words = english) => [...draw(words, createElement(ChartViewContext, { value: "table" }, node)).matchAll(/<tr>(.*?)<\/tr>/gs)]
  .map(([, row]) => [...row!.matchAll(/<t[hd][^>]*>(.*?)<\/t[hd]>/gs)].map(([, cell]) => plain(cell!)));

test("a column nobody reported, an empty one and one known in part are three different columns, in its figures and in its total", () => {
  const rows = table(createElement(BarChart, { label: "Tokens", mode: "stack", categories: ["known", "none", "missing", "part"],
    series: [{ key: "in", name: "In", values: [200, 0, null, 100] }, { key: "out", name: "Out", values: [40, 0, null, null] }] }));
  assert.deepEqual(rows.slice(1), [["known", "200", "40", "240"], ["none", "0", "0", "0"], ["missing", "Unreported", "Unreported", "Unreported"], ["part", "100", "Unreported", "At least 100"]]);
});

test("a day without work, a day that used nothing and a day nobody reported stay apart on the calendar", () => {
  const cells = table(createElement(CalendarHeat, { label: "Every day", until: "2026-12-06", weeks: 1, values: new Map<string, number | null>([["2026-12-01", 40], ["2026-12-02", 0], ["2026-12-03", null]]) }))
    .slice(1).map(([, value]) => value);
  assert.deepEqual(cells.slice(0, 4), ["No record", "40", "0", "Unreported"]);
});

test("an axis covers its readings in round steps, and a line breaks where nobody reported", () => {
  const { ticks } = niceAxis(0, 213);
  const step = ticks[1]! - ticks[0]!;
  assert.ok(step > 0 && ticks[0]! <= 0 && ticks.at(-1)! >= 213);
  assert.ok(ticks.every((value, i) => !i || value - ticks[i - 1]! === step));
  const flat = niceAxis(0, 0).domain;
  assert.ok(flat[0] <= 0 && flat[1] > flat[0]);
  assert.deepEqual(runs([1, undefined, 3, 0, null]), [[0, 0], [2, 3]]);
});

test("a window tells how much of its time has gone, warns only where the pace runs out before the reset, and is over at the reset", () => {
  const hour = 3_600_000, now = Date.parse("2026-12-01T12:00:00Z"), window = { id: "a", label: "", length: 5 * hour, resetsAt: now + hour };
  assert.deepEqual(forecast({ ...window, used: .3 }, now), { elapsed: .8 });
  assert.ok(forecast({ ...window, used: .9 }, now)!.runsOutAt! < now + hour);
  assert.equal(forecast({ ...window, length: undefined }, now), undefined);
  assert.equal(isOver({ ...window, resetsAt: now }, now), true);
});

test("a row nobody reported comes last in a ranking and claims no share", () => {
  const html = draw(english, createElement(RankBars, { label: "By model", basis: "total", items: [{ key: "a", name: "Unknown", value: null }, { key: "b", name: "Spring", value: 0 }, { key: "c", name: "Autumn", value: 30 }] }));
  const rows = [...html.matchAll(/<li.*?<\/li>/gs)].map(([row]) => plain(row));
  assert.deepEqual(rows, ["Autumn 30 100%", "Spring 0 0%", "Unknown Unreported"]);
});

test("a limit is told as the provider told it: nearly all is not all, past the whole says how far, and nothing read is no empty bar", () => {
  const now = Date.parse("2026-12-01T12:00:00Z"), hour = 3_600_000;
  const told = (window: object, locale = "en") => draw(locale === "en" ? english : chinese, createElement(OperationsProvider, { locale, now, zone: "UTC" }, createElement(LimitMeter, { window: { id: "w", label: "Week", ...window } })));
  assert.match(plain(told({ used: .996 })), /99\.6% used/);
  assert.match(plain(told({ used: .004 })), /0\.4% used/);
  assert.match(plain(told({ used: 1.18 })), /118% used/);
  assert.match(plain(told({ used: 0 })), /\b0% used/);
  const unread = told({});
  assert.doesNotMatch(unread, /aria-valuenow|role="meter"/, "a reader who hears it is not told nought");
  assert.match(plain(unread), /Unreported/);
  const over = told({ used: .7, resetsAt: now - hour });
  assert.match(plain(over), /70% used.*no reading since/, "the last figure stays, as one from before");
  assert.doesNotMatch(over, /data-level="(?:close|spent)"/);
  // The length of a bar is no verdict where the provider has given one.
  assert.match(told({ used: .97, level: "clear" }), /data-level="clear"/);
  assert.match(told({ used: .2, level: "spent" }), /data-level="spent"/);
});

test("the last fourteen days end today, however long ago the last work was", () => {
  holdClock("2026-12-20T12:00:00Z");
  clock.holdClock("2026-12-20T12:00:00Z");
  const row = (day: string): UsageDay => ({ day, provider: "Meadow", role: "builder", input: 1, output: 1, readings: [{ session: "1", turn: 1, ended: day + "T10:00:00Z", input: 1, output: 1 }] });
  const days = usage.daily([row("2026-11-01"), row("2026-12-08")], 14).map(({ day }: { day: string }) => day);
  assert.deepEqual([days[0], days.at(-1), days.length], ["2026-12-07", "2026-12-20", 14]);
});

test("a long record opens on its last fourteen days with the whole of it in the calendar, and one nobody measured is never told as nought", () => {
  clock.holdClock("2026-12-20T12:00:00Z");
  const row = (n: number, read = true): UsageDay => {
    const day = new Date(Date.UTC(2026, 10, n)).toISOString().slice(0, 10), told = read ? { input: 10, output: 5 } : {};
    return { day, provider: "Meadow", role: "builder", model: "Spring", ...told, readings: [{ session: "1", turn: n, ended: day + "T10:00:00Z", ...told }] };
  };
  const shown = (rows: UsageDay[]) => plain(renderToStaticMarkup(createElement(consumption.Consumption, { rows })));
  // Thirty-nine days of work, the last of them eleven days before today: three of the fourteen had any.
  const long = shown(Array.from({ length: 39 }, (_, n) => row(n + 1)));
  assert.match(long, /In 30 Out 15/);
  assert.match(long, /Every recorded day/);
  const unread = shown([row(49, false)]);
  assert.match(unread, /In Unreported Out Unreported/);
  assert.doesNotMatch(unread, /Every recorded day|\b0%/);
});
