import { useState } from "react";
import { BarChart, CalendarHeat, ChartTable, DataPanel, Metric, MetricGroup, Meter, RankBars, type BarSeries } from "@daoris/ui/data";
import { Button, formatBytes, formatShare } from "@daoris/ui/foundation";
import { Segmented } from "@daoris/ui/forms";
import type { Row, TurnReading, UsageDay } from "../gen/views.ts";
import { dayName, exact, today, told, type Reading } from "../core/chart.ts";
import { amount as compact, instant, lang, short, ui } from "../core/translate.ts";
import { amountOf, both, daily, dimensions, grouped, nameIn, type Amount, type Dimension } from "../core/usage.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Fold } from "./facts.tsx";

// What was read and what was written keep their colours in every drawing.
const input = 5, output = 1;
const seriesOf = (columns: readonly { input: Reading; output: Reading }[]): BarSeries[] => [
  { key: "input", name: ui("usage.in"), color: input, values: columns.map(column => column.input ?? null) },
  { key: "output", name: ui("usage.out"), color: output, values: columns.map(column => column.output ?? null) },
];
const dimensionName = (by: Dimension) => by === "provider" ? ui("usage.provider") : ui(by);

/// Rows without a name along a dimension are told apart by why they have none.
const unnamed = (by: Dimension) => by === "repository" ? ui("usage.unscoped") : ui("views.unreported");
const named = (row: UsageDay, by: Dimension) => by === "account" ? row.provider + " · " + (row.account ?? ui("usage.default")) : nameIn(row, by) ?? unnamed(by);

const least = ({ unread }: Amount) => unread ? ui("usage.atLeast", { count: exact(unread) }) : undefined;

/// How many tokens were used, by day and by who used them. The two are one question: choosing a day or a line of the breakdown narrows the other, and
/// what is chosen stands above both with the way back.
export function Consumption({ rows }: { rows: readonly UsageDay[] }) {
  const [by, group] = useState<Dimension>("model");
  const [latest, show] = useState("14");
  const [day, chooseDay] = useState<string>();
  const [name, chooseName] = useState<string>();
  const recorded = daily(rows), ranges = [14, 60].filter(count => count < recorded.length).map(String);
  const within = ranges.includes(latest) ? latest : "all";
  const shown = recorded.slice(within === "all" ? 0 : -Number(within)), days = new Set(shown.map(item => item.day));
  const inRange = rows.filter(row => days.has(row.day));
  const mine = (row: UsageDay) => name === undefined || (nameIn(row, by) ?? "") === name;
  const narrowed = inRange.filter(row => mine(row) && (!day || row.day === day)), sum = amountOf(narrowed);
  const groups = [...grouped(inRange.filter(row => !day || row.day === day), by)].map(([key, list]) => ({ key, amount: amountOf(list), label: named(list[0]!, by) }));
  const picked = name === undefined ? undefined : groups.find(item => item.key === name)?.label ?? (name || unnamed(by));
  const columns = shown.map(item => {
    const amount = amountOf(item.rows.filter(mine));
    // A day with no work at all used nothing. A day with work and no figure is not the same day.
    return { day: item.day, partial: both(amount) === undefined ? undefined : least(amount), ...amount.turns ? { input: amount.input, output: amount.output } : { input: 0, output: 0 } };
  });
  return <>
    <MetricGroup label={ui("usage.tokens")} minWidth={136} joined>
      {([["usage.in", sum.input], ["usage.out", sum.output]] as const).map(([key, value]) =>
        <Metric key={key} size="sm" label={ui(key)} value={told(value, compact)} note={value === undefined || compact(value) === exact(value) ? undefined : exact(value)} />)}
      <Metric size="sm" label={ui("usage.turnTotal")} value={exact(sum.turns)} note={sum.unread ? ui("usage.partial") + " · " + exact(sum.unread) : undefined} />
    </MetricGroup>
    {(day || picked) && <Box layout="toolbar" role="status">
      <Text tone="muted">{ui("usage.only", { name: [day && dayName(day), picked].filter(Boolean).join(" · ") })}</Text>
      <Button size="sm" variant="ghost" onClick={() => { chooseDay(undefined); chooseName(undefined); }}>{ui("usage.clear")}</Button>
    </Box>}
    <DataPanel title={ui("usage.tokens")} switchable actions={ranges.length > 0 && <Segmented size="sm" aria-label={ui("usage.tokens")} value={within}
      onValueChange={next => { show(next); chooseDay(undefined); }}
      options={[...ranges.map(count => ({ value: count, label: ui("usage.days", { count }) })), { value: "all", label: ui("usage.allDays") }]} />}>
      <BarChart label={ui("usage.tokens")} mode="stack" height={190} series={seriesOf(columns)} format={exact} formatAxis={compact} selected={day ? [day] : []}
        categories={columns.map(({ day, partial }) => ({ key: day, label: dayName(day), tick: dayName(day, "tick"), partial }))} onBarOpen={next => chooseDay(next === day ? undefined : next)} />
    </DataPanel>
    <DataPanel title={ui("usage.by")} actions={<Segmented size="sm" aria-label={ui("usage.by")} value={by} onValueChange={key => { group(key); chooseName(undefined); }}
      options={dimensions.map(key => ({ value: key, label: dimensionName(key) }))} />}>
      <RankBars key={by} label={dimensionName(by)} basis="total" format={compact} selected={name === undefined ? [] : [name]} onItemOpen={key => chooseName(key === name ? undefined : key)}
        items={groups.map(({ key, amount, label }) => ({ key, name: label, value: both(amount) ?? null, note: [ui("usage.turnCount", { count: exact(amount.turns) }), least(amount)].filter(Boolean).join(" · "),
          parts: [{ key: "input", value: amount.input ?? null, color: input }, { key: "output", value: amount.output ?? null, color: output }] }))} />
    </DataPanel>
    {recorded.length > 21 && <DataPanel title={ui("usage.every")}>
      <CalendarHeat label={ui("usage.every")} until={today()} weeks={53} format={exact} selected={day} onDayOpen={next => { if (!days.has(next)) show("all"); chooseDay(next === day ? undefined : next); }}
        values={new Map(recorded.filter(item => item.rows.some(mine)).map(item => [item.day, both(amountOf(item.rows.filter(mine))) ?? null]))} />
    </DataPanel>}
    <Turns rows={narrowed} />
  </>;
}

const tokens = ({ input, output }: UsageDay | TurnReading) => told(input ?? undefined, exact) + " / " + told(output ?? undefined, exact);

/// Each turn behind the sums, under the day, account and model it ran with. A cost stands beside the turn that reported it and is never added up.
function Turns({ rows }: { rows: readonly UsageDay[] }) {
  const [all, expand] = useState(false), first = 8;
  const sorted = [...rows].sort((a, b) => b.day.localeCompare(a.day)), costs = rows.some(row => row.readings.some(turn => turn.cost));
  return <Box as="section" layout="stack" data="turns" label={ui("usage.turns")}>
    <Text tone="strong">{ui("usage.turns")}</Text>
    {costs && <Text tone="caption">{ui("usage.costNote")}</Text>}
    {(all ? sorted : sorted.slice(0, first)).map(row => <Fold key={[row.day, row.provider, row.account, row.repository, row.role, row.model].join("/")} summary={<>
      <Text tone="strong">{dayName(row.day)}</Text>
      <Text>{row.provider} · {row.account ?? ui("usage.default")} · {row.model ?? ui("views.unreported")}</Text>
      <Text tone="caption">{row.repository ?? ui("usage.unscoped")} · {row.role} · {ui("usage")} {tokens(row)}</Text>
      {row.readings.some(turn => turn.input == null || turn.output == null) && <Text tone="attention">{ui("usage.partial")}</Text>}
    </>}>
      <ChartTable label={ui("usage.turns")} data={{ head: [ui("views.session"), ui("usage.completed"), ui("accounts.reported"), ui("usage.in"), ui("usage.out"), ui("usage.cost")],
        rows: row.readings.map(turn => [turn.session + " · " + ui("views.turn", { number: String(turn.turn) }), instant(turn.ended), turn.at ? instant(turn.at) : ui("views.unreported"),
          told(turn.input ?? undefined, exact), told(turn.output ?? undefined, exact), turn.cost ? turn.cost.amount + " " + turn.cost.currency : ui("views.unreported")]) }} />
    </Fold>)}
    {sorted.length > first && <Box layout="toolbar"><Button size="sm" variant="ghost" aria-expanded={all} onClick={() => expand(!all)}>
      {all ? ui("chart.fewer") : ui("chart.all", { count: String(sorted.length) })}</Button></Box>}
  </Box>;
}

/// What each turn of one conversation read and wrote. It covers the turns the page holds and says so. A single turn already tells its own figures.
export function TurnTokens({ rows }: { rows: readonly Row[] }) {
  const turns = rows.flatMap(row => row.evidence.turn ? [{ row, number: String(row.evidence.turn.turn), usage: row.evidence.usage }] : []);
  if (turns.length < 2 || !turns.some(turn => turn.usage)) return null;
  return <DataPanel title={ui("usage.byTurn")} note={ui("usage.byTurnNote")} switchable>
    <BarChart label={ui("usage.byTurn")} mode="stack" height={150} format={exact} formatAxis={compact} series={seriesOf(turns.map(({ usage }) => ({ input: usage?.input ?? undefined, output: usage?.output ?? undefined })))}
      categories={turns.map(({ row, number }) => ({ key: row.id, tick: number, label: ui("views.turn", { number }) + " · " + short(row.since) }))} />
  </DataPanel>;
}

/// A store of bytes against what it may take. With no limit set there is no share to draw.
export function StorageGauge({ label, used, budget }: { label: string; used: number; budget: number }) {
  return <Meter label={label} value={used} max={budget > 0 ? budget : undefined} thresholds={null} format={value => formatBytes(value, lang)} note={budget > 0 ? formatShare(used / budget, lang) : undefined} />;
}
