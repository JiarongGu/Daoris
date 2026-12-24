import { BarChart, type BarSeries, CalendarHeat, ChartViewContext, DataPanel, Meter, Metric, MetricGroup, RankBars, SpanTimeline, Sparkline, SplitMeter, TrendChart, UpcomingTimeline } from "@daoris/ui/data";
import { chinese, english, formatBytes, ProgressRing, Row, Stack, WordsProvider } from "@daoris/ui/foundation";
import { LimitMeter, OperationsProvider, type LimitWindow } from "@daoris/ui/operations";
import { dayName, daysThrough, exact, ms } from "../core/chart.ts";
import { amount, lang } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { held } from "./row.ts";

const minute = 60_000, now = ms(held), GiB = 2 ** 30;
const bytes = (value: number) => formatBytes(value, lang);

// Eleven days: one with no work, one nobody reported, one known only in part.
const days = Array.from({ length: 11 }, (_, i) => "2026-11-" + (20 + i));
const amounts = (none: number | null, of: (i: number) => number) => days.map((_, i) => i === 2 ? 0 : i === 4 ? none : of(i));
const tokens: BarSeries[] = [{ key: "in", name: "In", color: 5, values: amounts(null, i => 42_000 + i * 9_100) }, { key: "out", name: "Out", color: 1, values: amounts(null, i => 9_000 + i % 3 * 7_000) }];
const months = new Map(daysThrough(["2026-08-27", "2026-11-30"]).filter((_, i) => i % 7 !== 5).map((day, i) => [day, i % 13 === 6 ? null : i * 37 % 100 * 900]));
const load = (shift: number) => Array.from({ length: 40 }, (_, i) => i === 30 ? null : .4 + .25 * Math.sin(i / 5 + shift));

const at = held, hour = 60 * minute, soon = (after: number) => now + after;
const limits: LimitWindow[] = [
  { id: "1", label: "5 hours", used: .35, resetsAt: soon(hour), length: 5 * hour, readAt: soon(-8 * minute) },
  { id: "2", label: "7 days", used: .996, level: "close", resetsAt: soon(100 * hour), length: 168 * hour, readAt: at },
  { id: "3", label: "Overage", used: 1.18, level: "spent", readAt: at },
  { id: "4", label: "Before the reset", used: .7, resetsAt: soon(-hour), length: 5 * hour, readAt: soon(-3 * hour) },
  { id: "5", label: "No reading" },
];

/// Each chart on made-up figures, in the states a page has to survive: nothing reported, zero, partly known, past the whole, over and much too narrow.
export function Charts() {
  return <WordsProvider words={lang === "zh-Hans" ? chinese : english}><OperationsProvider locale={lang} now={now}><Box layout="stack">
    <MetricGroup label="Figures" minWidth={136} joined>
      <Metric size="sm" label="In" value="1.2M" note="1,204,411" /><Metric size="sm" label="Cost" value={null} />
      <Metric size="sm" label="Out" value="188K" note={<Sparkline label="Out, eleven days" values={tokens[1]!.values} />} />
    </MetricGroup>
    <DataPanel title="Limits">
      <Stack gap={3}>
        {limits.map(window => <LimitMeter key={window.id} window={window} ahead={false} />)}
        <Meter label="No total" value={3 * GiB} format={bytes} />
        <Meter label="No reading" max={GiB} format={bytes} />
        <Row gap={2}><ProgressRing role="meter" size={28} label="5 hours" value={35} /><ProgressRing role="meter" size={28} label="Weekly" value={0} /></Row>
      </Stack>
    </DataPanel>
    <DataPanel title="Memory"><SplitMeter label="Memory" max={16 * GiB} rest="Free" format={bytes}
      parts={[{ key: "used", name: "In use", value: 8 * GiB, color: 5 }, { key: "held", name: "Held", value: GiB / 2, color: 1 }]} /></DataPanel>
    <DataPanel title="Tokens by day" switchable><BarChart label="Tokens by day" mode="stack" height={190} series={tokens} format={exact} formatAxis={amount} limits={[{ value: 120_000, label: "Usual day" }]}
      categories={days.map((day, i) => ({ key: day, label: dayName(day), tick: dayName(day, "tick"), partial: i === 7 ? "At least this much" : undefined }))} onBarOpen={() => {}} /></DataPanel>
    <DataPanel title="The same, as a table"><ChartViewContext value="table"><BarChart label="Tokens by day" mode="stack" series={tokens} format={exact}
      categories={days.map((day, i) => ({ key: day, label: dayName(day), partial: i === 7 ? "At least this much" : undefined }))} /></ChartViewContext></DataPanel>
    <DataPanel title="By model"><RankBars label="By model" basis="total" format={amount} selected={["Spring"]} onItemOpen={() => {}} items={[
      { key: "none", name: "Unreported", value: null }, { key: "Autumn", name: "Autumn", value: 210_000, note: "Turns: 14" },
      { key: "Spring", name: "Spring", value: 820_000, parts: [{ key: "in", value: 700_000, color: 5 }, { key: "out", value: 120_000, color: 1 }] }]} /></DataPanel>
    <DataPanel title="Every day"><CalendarHeat label="Every day" until="2026-11-30" weeks={53} values={months} format={exact} onDayOpen={() => {}} /></DataPanel>
    <DataPanel title="Load" switchable><TrendChart label="Load" curve="linear" zero max={1} gap={10_000} height={150} limits={[{ value: .9, label: "Full" }]}
      x={load(0).map((_, i) => now - (40 - i) * 2_000 - (i < 18 ? 24_000 : 0))} series={[{ key: "memory", name: "Memory", color: 5, values: load(0) }, { key: "cpu", name: "Processors", color: 1, values: load(2) }]} /></DataPanel>
    <DataPanel title="Admission"><RankBars keepOrder label="Admission" beforeName="Estimate" format={bytes} items={[
      { key: "1", name: "Builder", value: 1.4 * GiB, before: 2 * GiB }, { key: "2", name: "Check", value: null, before: GiB, note: "Queued" },
      { key: "3", name: "Reviewer", value: .8 * GiB, before: .5 * GiB }]} /></DataPanel>
    <DataPanel title="Programs"><SpanTimeline label="Programs" now={now} height={200} spans={[
      { key: "1", name: "node · 1248", note: "check", start: now - 22 * minute, text: "22 min · Running" },
      { key: "2", name: "git · 742", start: now - 38 * minute, end: now - 37 * minute, tone: "neutral", text: "1 min · Finished" }]} /></DataPanel>
    <DataPanel title="Next resets"><UpcomingTimeline label="Next resets" now={now} items={[
      { key: "1", at: now + 60 * minute, title: "Meadow", note: "day · 5 hours; night · 7 days", tone: "warning" }, { key: "2", at: now + 75 * minute, title: "Grove" },
      { key: "3", at: now + 4_300 * minute, title: "Meadow", note: "day · 7 days" }]} /></DataPanel>
    <DataPanel title="Nothing yet"><BarChart label="Nothing yet" categories={[]} series={[]} /></DataPanel>
  </Box></OperationsProvider></WordsProvider>;
}
