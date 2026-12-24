import type { ComponentType, ReactNode } from "react";
import { TerminalView } from "@daoris/ui/developer";
import { BarChart, Metric, MetricGroup, TrendChart, type TrendLimit } from "@daoris/ui/data";
import { formatShare, ProgressRing, Row, Text } from "@daoris/ui/foundation";
import {
  cell, displays, every, fieldsOf, figure, flag, number, phrase, span, text, tone, weight,
  type Cell, type DisplayBlock, type Drawing, type Tone, type Visit,
} from "../../core/display.ts";
import { amount, lang, ui } from "../../core/translate.ts";
import { Callout, SideBySide, Stacked, Tabbed, Titled } from "../../atoms/display/arrange.tsx";
import { CodeBlock } from "../../atoms/code.tsx";
import { Bars, Gauges } from "../../atoms/display/gauge.tsx";
import { Grid } from "../../atoms/display/grid.tsx";
import { Lines, Moments } from "../../atoms/display/lines.tsx";
import { Anchor, Anchors } from "../../atoms/display/link.tsx";
import { Picture } from "../../atoms/display/picture.tsx";
import { Rich, RichLine } from "../../atoms/display/rich.tsx";
import { Tag } from "../../atoms/display/tone.tsx";
import { Tree, type TreeNode } from "../../atoms/display/tree.tsx";
import { Figures, Pairs } from "../../atoms/display/values.tsx";
import { DiffView } from "../../atoms/diff.tsx";
import { DocumentPreview } from "../../atoms/document.tsx";
import { Time } from "../../atoms/time.tsx";
import { Blocks, Shown } from "./blocks.tsx";

/// The kinds every window draws, as `Daoris.Views.Display.Show` writes them. Each is added the way any other renderer is: how its data is
/// read, and what draws it. To add one, call `displays.add` with a kind of your own from a module the window loads.

function draws<T>(kind: string, read: (data: Record<string, unknown>, block: DisplayBlock) => T | undefined, Draw: ComponentType<Drawing<T>>) {
  displays.add<T>(kind, { read: (data, block) => read(fieldsOf(data) ?? {}, block), Draw });
}

/// A part the author left out is absent. One that is there and cannot be read leaves the whole block unread.
function optional<T>(value: unknown, read: (value: unknown) => T | undefined): { value?: T } | undefined {
  if (value === undefined || value === null) return {};
  const found = read(value);
  return found === undefined ? undefined : { value: found };
}

const drawn = (value: Cell, visit: Visit): ReactNode =>
  typeof value === "number" ? figure(value) : typeof value === "string" ? value : <Shown inline block={value} visit={visit} />;

const linked = (label: string, to: string | undefined, visit: Visit): ReactNode =>
  to === undefined ? label : <Anchor look="row" to={to} visit={visit}>{label}</Anchor>;

// Text.

draws("text", data => phrase(data.text), ({ value, visit, inline }) =>
  inline ? <RichLine text={value} visit={visit} /> : <Rich text={value} visit={visit} />);

draws("document", data => {
  const words = text(data.text), file = text(data.file);
  return words === undefined || file === undefined ? undefined : { words, file };
}, ({ value: { words, file }, visit }) =>
  /\.(?:md|markdown)$/i.test(file) ? <Rich file text={words} visit={visit} />
    : /\.html?$/i.test(file) ? <DocumentPreview path={file} text={words} complete />
      : <CodeBlock text={words} path={file} numbers />);

draws("code", data => {
  const words = text(data.text);
  return words === undefined ? undefined : { words, language: text(data.language), title: phrase(data.title) };
}, ({ value: { words, language, title } }) => <CodeBlock text={words} language={language} label={title} />);

draws("diff", data => {
  const words = text(data.text);
  return words === undefined ? undefined : { words, file: text(data.file) };
}, ({ value: { words, file } }) => <DiffView patch={words} path={file} />);

draws("log", data => {
  const words = text(data.text);
  return words === undefined ? undefined : { words, title: phrase(data.title), follow: flag(data.follow) };
}, ({ value: { words, title, follow } }) => <TerminalView fit={16} title={title} label={title ?? ui("output")} text={words} state={follow ? "running" : "idle"} defaultFollow={follow} />);

draws("notice", data => {
  const title = phrase(data.title);
  return title === undefined ? undefined : { title, words: phrase(data.text), stands: tone(data.tone) };
}, ({ value: { title, words, stands }, visit }) => <Callout tone={stands} title={title}>{words && <Rich small text={words} visit={visit} />}</Callout>);

// Values.

draws("fields", data => every(data.fields, item => {
  const field = fieldsOf(item), label = phrase(field?.label), value = cell(field?.value);
  return label === undefined || value === undefined ? undefined : { label, value, note: phrase(field?.note) };
}), ({ value, visit }) => <Pairs items={value.map(field => ({ ...field, value: drawn(field.value, visit) }))} />);

draws("stats", data => every(data.stats, item => {
  const stat = fieldsOf(item), label = phrase(stat?.label), value = cell(stat?.value), trend = optional(stat?.trend, values => every(values, number));
  return label === undefined || value === undefined || !trend ? undefined
    : { label, value, note: phrase(stat?.note), tone: tone(stat?.tone), trend: trend.value };
}), ({ value, visit }) => <Figures items={value.map(stat => ({ ...stat, value: drawn(stat.value, visit) }))} />);

draws("table", data => {
  const columns = every(data.columns, item => {
    const column = fieldsOf(item), title = phrase(column?.title);
    return title === undefined ? undefined : { title, align: column?.align === "end" ? "end" as const : "start" as const };
  });
  // A cell without a column would be out of sight, so such a table is not drawn as if it were whole.
  const rows = every(data.rows, item => {
    const row = fieldsOf(item), cells = every(row?.cells, cell);
    return !cells || !columns || cells.length > columns.length ? undefined : { cells, to: text(row?.to) };
  });
  return columns?.length && rows ? { columns, rows, caption: phrase(data.caption), empty: phrase(data.empty) } : undefined;
}, ({ value: { columns, rows, caption, empty }, visit }) => <Grid columns={columns} caption={caption} empty={empty} visit={visit}
  rows={rows.map(({ cells, to }) => ({ cells: cells.map(value => drawn(value, visit)), weights: cells.map(weight), to }))} />);

draws("list", data => every(data.items, item => {
  const line = fieldsOf(item), title = phrase(line?.title), aside = optional(line?.aside, cell);
  return title === undefined || !aside ? undefined
    : { title, words: phrase(line?.text), aside: aside.value, tone: tone(line?.tone), to: text(line?.to) };
}), ({ value, visit }) => <Lines items={value.map(({ title, words, aside, tone, to }) => ({
  title: linked(title, to, visit), text: words && <RichLine text={words} visit={visit} />, tone,
  aside: aside === undefined ? undefined : drawn(aside, visit),
}))} />);

draws("progress", data => every(data.gauges, item => {
  const gauge = fieldsOf(item), name = phrase(gauge?.label), done = optional(gauge?.done, number), of = optional(gauge?.of, number);
  return name === undefined || !done || !of ? undefined
    : { name, done: done.value, of: of.value, note: phrase(gauge?.note), tone: tone(gauge?.tone, "live"), to: text(gauge?.to) };
}), ({ value, visit }) => <Gauges items={value.map(({ to, ...gauge }) => ({ ...gauge, label: linked(gauge.name, to, visit) }))} />);

draws("bars", data => every(data.bars, item => {
  const bar = fieldsOf(item), label = phrase(bar?.label), value = number(bar?.value);
  return label === undefined || value === undefined ? undefined : { label, value, reads: phrase(bar?.reads), tone: tone(bar?.tone, "live") };
}), ({ value }) => <Bars items={value} />);

// Charts, drawn by the same parts as the window's own usage and machine readings. A reading left out is drawn as missing, never as nought.

const reading = (value: unknown): { value?: number } | undefined => optional(value, number);
const seriesOf = (value: unknown) => every(value, item => {
  const one = fieldsOf(item), label = phrase(one?.label), readings = every(one?.values, reading);
  return label === undefined || !readings ? undefined : { label, readings: readings.map(({ value }) => value) };
});
const levelsOf = (value: unknown): TrendLimit[] | undefined => value === undefined || value === null ? [] : every(value, item => {
  const level = fieldsOf(item), label = phrase(level?.label), at = number(level?.value);
  return label === undefined || at === undefined ? undefined : { label, value: at };
});

draws("chart", data => {
  const title = phrase(data.title), steps = every(data.steps, phrase), series = seriesOf(data.series), levels = levelsOf(data.levels);
  // Readings and steps that do not line up would be drawn under the wrong names.
  return title === undefined || !steps?.length || !series?.length || !levels || series.some(({ readings }) => readings.length !== steps.length)
    ? undefined : { title, steps, series, levels };
}, ({ value: { title, steps, series, levels } }) => <Titled title={title} folded={false}>
  <BarChart label={title} mode="stack" limits={levels} format={value => figure(value)} formatAxis={amount} series={series.map(({ label, readings }, i) => ({ key: String(i), name: label, values: readings.map(value => value ?? null) }))}
    categories={steps.map((step, at) => ({ key: String(at), label: step }))} />
</Titled>);

draws("trend", data => {
  const title = phrase(data.title), at = every(data.at, instantOf), series = seriesOf(data.series), levels = levelsOf(data.levels);
  return title === undefined || !at || at.length < 2 || !series?.length || !levels || series.some(({ readings }) => readings.length !== at.length)
    ? undefined : { title, series, levels, at: at.map((iso, step) => ({ step, time: Date.parse(iso) })).sort((a, b) => a.time - b.time) };
}, ({ value: { title, at, series, levels } }) => <Titled title={title} folded={false}>
  {/* The author may give the instants in any order. Drawn in the order they came, the line would run back on itself. */}
  <TrendChart label={title} limits={levels} x={at.map(({ time }) => time)} kind={series.length === 1 ? "area" : "line"} curve="linear" zero format={value => figure(value)} formatAxis={amount}
    series={series.map(({ label, readings }, i) => ({ key: String(i), name: label, values: at.map(({ step }) => readings[step] ?? null) }))} />
</Titled>);

draws("share", data => {
  const label = phrase(data.label), value = number(data.value);
  return label === undefined || value === undefined || value < 0 || value > 1 ? undefined : { label, value, note: phrase(data.note) };
}, ({ value: { label, value, note } }) => {
  const said = formatShare(value, lang);
  return <Row gap={2}><ProgressRing role="meter" label={label} value={value * 100} valueText={said} /><Text size="sm">{said} · {note ?? label}</Text></Row>;
});

// Structure and time.

function node(item: unknown): TreeNode | undefined {
  const of = fieldsOf(item), label = phrase(of?.label), children = optional(of?.children, nodes => every(nodes, node));
  return label === undefined || !children ? undefined
    : { label, note: phrase(of?.note), tone: tone(of?.tone), to: text(of?.to), folded: flag(of?.folded), children: children.value ?? [] };
}
draws("tree", data => every(data.nodes, node), ({ value, visit }) => <Tree nodes={value} visit={visit} />);

draws("timeline", data => every(data.moments, item => {
  const moment = fieldsOf(item), at = instantOf(moment?.at), title = phrase(moment?.title);
  return at === undefined || title === undefined ? undefined
    : { at, title, words: phrase(moment?.text), tone: tone(moment?.tone), to: text(moment?.to) };
}), ({ value, visit }) => <Moments items={value.map(({ at, title, words, tone, to }) =>
  ({ at, tone, title: linked(title, to, visit), text: words && <Rich small text={words} visit={visit} /> }))} />);

draws("figure", data => {
  const image = text(data.image), alt = phrase(data.alt);
  return alt === undefined || !image || !/^(?:data:image\/|https?:\/\/)/i.test(image) ? undefined : { image, alt, caption: phrase(data.caption) };
}, ({ value: { image, alt, caption }, block, visit }) => <Picture image={image} alt={alt} caption={caption}>
  {block.items?.length ? <Blocks blocks={block.items} visit={visit} /> : undefined}
</Picture>);

// What can be opened.

const link = (item: unknown) => {
  const of = fieldsOf(item), label = phrase(of?.label), to = text(of?.to);
  return label === undefined || to === undefined ? undefined : { label, to, main: flag(of?.main) };
};
draws("actions", data => every(data.links, link), ({ value, visit }) => <Anchors>{value.map(({ label, to, main }, i) =>
  <Anchor key={i} look={main ? "main" : "button"} to={to} visit={visit}>{label}</Anchor>)}</Anchors>);
draws("link", link, ({ value: { label, to }, visit }) => <Anchor to={to} visit={visit}>{label}</Anchor>);

// What arranges other blocks.

draws("stack", (_, block) => block.items ?? [], ({ value, visit }) => <Stacked><Blocks blocks={value} visit={visit} /></Stacked>);
draws("columns", (_, block) => block.items ?? [], ({ value, visit }) => <SideBySide><Blocks blocks={value} visit={visit} /></SideBySide>);
draws("section", (data, block) => {
  const title = phrase(data.title);
  return title === undefined ? undefined : { title, folded: flag(data.folded), items: block.items ?? [] };
}, ({ value: { title, folded, items }, visit }) => <Titled title={title} folded={folded}><Blocks blocks={items} visit={visit} /></Titled>);
draws("tabs", (data, block) => {
  const titles = every(data.titles, phrase), items = block.items ?? [];
  return titles?.length && titles.length === items.length ? { titles, items } : undefined;
}, ({ value: { titles, items }, visit }) => <Tabbed titles={titles}>{items.map((item, i) => <Shown key={i} block={item} visit={visit} />)}</Tabbed>);

// What fits a line.

function instantOf(value: unknown): string | undefined {
  const at = text(value);
  return at !== undefined && !Number.isNaN(Date.parse(at)) ? at : undefined;
}
draws("time", data => instantOf(data.at), ({ value }) => <Time brief iso={value} />);
draws("duration", data => number(data.seconds), ({ value }) => span(value));
draws("tag", data => {
  const words = phrase(data.text);
  return words === undefined ? undefined : { words, stands: tone(data.tone) as Tone };
}, ({ value: { words, stands } }) => <Tag tone={stands}>{words}</Tag>);
