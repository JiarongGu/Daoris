/*
  常见的二十七种块，每种都用组件库里现成的组件来画。
  这是宿主一侧的例子：数据长什么样、怎么读，由宿主和它的来源约定，组件库不规定。照抄一份改成自己的即可。
*/
import { Facts } from "../../foundation/Card.tsx";
import { useMemo } from "react";
import { BarChart, DataTable, Metric, MetricGroup, RankBars, Timeline, TrendChart, type CellValue, type DataColumn } from "../../data/index.ts";
import { CodeBlock, DiffFile, parsePatch, TerminalView } from "../../developer/index.ts";
import { InlineMarkdown, Markdown } from "../../documents/index.ts";
import { Badge, Callout, Disclosure, ProgressBar, ProgressRing, Row, spokenDuration, Stack, Text, Timestamp, type Tone } from "../../foundation/index.ts";
import { Picture } from "../../media/index.ts";
import { List, TabList, TabPanel, Tabs, Tree, type TreeNode } from "../../navigation/index.ts";
import {
  DisplayBlocks, DisplayLink, displayRenderer as draw, DisplayValue, isDisplayBlock, type DisplayCell, type DisplayDrawing, type DisplayRenderer,
} from "../index.ts";

/* ---------- 读数据：读不懂就返回 undefined，组件会说明是哪一块读不懂 ---------- */

type Fields = Record<string, unknown>;

export const fields = (value: unknown): Fields => typeof value === "object" && value !== null && !Array.isArray(value) ? value as Fields : {};
export const text = (value: unknown): string | undefined => typeof value === "string" ? value : undefined;
export const number = (value: unknown): number | undefined => typeof value === "number" && Number.isFinite(value) ? value : undefined;

/** 每一项都读得懂才算读懂。 */
export function every<T>(value: unknown, read: (item: Fields) => T | undefined): T[] | undefined {
  if (!Array.isArray(value)) return undefined;
  const items = value.map((item) => read(fields(item)));
  return items.includes(undefined) ? undefined : items as T[];
}

const tones: Record<string, Tone> = { plain: "neutral", live: "accent", good: "success", warn: "warning", bad: "danger" };
const tone = (value: unknown): Tone => tones[String(value)] ?? "neutral";
const readings = (value: unknown): (number | null)[] => Array.isArray(value) ? value.map((item) => number(item) ?? null) : [];

interface Series { name: string; values: (number | null)[] }
const series = (value: unknown) => every(value, (item): Series | undefined => text(item.label) === undefined ? undefined : { name: text(item.label)!, values: readings(item.values) });
const levels = (value: unknown) => (every(value ?? [], (item) => ({ label: text(item.label) ?? "", value: number(item.value) ?? 0, tone: "warning" as const })) ?? []);
const keyed = <T extends { name: string }>(items: readonly T[]) => items.map((item) => ({ ...item, key: item.name }));

/** 块在格子里时，按它带的那个值排序。 */
function weight(cell: DisplayCell): CellValue {
  if (!isDisplayBlock(cell)) return cell;
  const data = fields(cell.data);
  return text(data.at) ?? number(data.seconds) ?? number(data.value) ?? text(data.text) ?? text(data.label) ?? cell.text;
}

/* ---------- 需要自己的组件才写得下的几种 ---------- */

const words = (read: unknown) => { const { text: said, title, language, file } = fields(read); return text(said) === undefined ? undefined : { text: text(said)!, title: text(title), language: text(language), file: text(file) }; };
type Words = NonNullable<ReturnType<typeof words>>;

function Writing({ value, inline, visit, leads }: DisplayDrawing<Words>) {
  if (inline) return <InlineMarkdown text={value.text} />;
  return <Markdown text={value.text} scale={0.875} measure="full" headingShift={3} onOpenLink={(href, event) => { if (leads(href)) { event.preventDefault(); visit(href); } }} />;
}

function Patch({ value }: DisplayDrawing<Words>) {
  const files = useMemo(() => {
    const found = parsePatch(value.text);
    return found.length > 0 || !value.file ? found : parsePatch(`--- a/${value.file}\n+++ b/${value.file}\n${value.text}`);
  }, [value]);
  return <Stack gap={3}>{files.map((file) => <DiffFile key={file.id} file={file} size="sm" />)}</Stack>;
}

interface Line { key: string; cells: DisplayCell[]; to?: string }
interface Sheet { columns: { title: string; end: boolean }[]; rows: Line[]; caption?: string; empty?: string }

function readSheet(data: unknown): Sheet | undefined {
  const { columns, rows, caption, empty } = fields(data);
  const heads = every(columns, (column) => text(column.title) === undefined ? undefined : { title: text(column.title)!, end: column.align === "end" });
  const lines = every(rows, (row) => Array.isArray(row.cells) && row.cells.length === heads?.length ? { cells: row.cells as DisplayCell[], to: text(row.to) } : undefined);
  if (!heads || !lines) return undefined;
  return { columns: heads, rows: lines.map((line, at) => ({ ...line, key: String(weight(line.cells[0]) ?? at) })), caption: text(caption), empty: text(empty) };
}

function Table({ value, visit, leads }: DisplayDrawing<Sheet>) {
  // 更新只换行里的值。排序、列宽在表格自己那里，更新之后还在。
  const columns = useMemo(() => value.columns.map(({ title, end }, at): DataColumn<Line> => ({
    key: String(at), title, align: end ? "end" : "start", minWidth: 72, grow: 1, card: at === 0 ? "title" : "detail",
    value: (row) => weight(row.cells[at]), render: (row) => <DisplayValue value={row.cells[at]} />,
  })), [value.columns]);
  const opens = value.rows.some((row) => leads(row.to));
  return <DataTable label={value.caption ?? "表格"} columns={columns} rows={value.rows} rowKey={(row) => row.key} height={300} empty={value.empty}
    onRowOpen={opens ? (row) => { if (leads(row.to)) visit(row.to); } : undefined} />;
}

interface Twig { label: string; note?: string; tone: Tone; to?: string; folded: boolean; children?: Twig[] }

function readTwig(node: Fields): Twig | undefined {
  const label = text(node.label);
  const children = node.children === undefined ? undefined : every(node.children, readTwig);
  return label === undefined || (node.children !== undefined && !children) ? undefined
    : { label, note: text(node.note), tone: tone(node.tone), to: text(node.to), folded: node.folded === true, children };
}

function Branches({ value, visit, leads }: DisplayDrawing<Twig[]>) {
  const { nodes, open } = useMemo(() => {
    const unfolded: string[] = [];
    const grow = (twigs: readonly Twig[], above: string): TreeNode<Twig>[] => twigs.map((twig) => {
      const id = `${above}/${twig.label}`;
      if (twig.children?.length && !twig.folded) unfolded.push(id);
      return {
        id, label: twig.label, data: twig, meta: twig.note && (twig.tone === "neutral" ? twig.note : <Badge size="sm" tone={twig.tone}>{twig.note}</Badge>),
        children: twig.children?.length ? grow(twig.children, id) : undefined,
      };
    });
    return { nodes: grow(value, ""), open: unfolded };
  }, [value]);
  return <Tree label="层级" nodes={nodes} defaultOpen={open} selectionMode="none" size="sm" guides onOpen={(node) => { if (leads(node.data?.to)) visit(node.data.to); }} />;
}

interface Moment { at: string; title: string; text?: string; tone: Tone; to?: string }

function Past({ value, visit, leads }: DisplayDrawing<Moment[]>) {
  const events = value.map((moment, at) => ({ key: String(at), at: moment.at, title: moment.title, tone: moment.tone, note: moment.text && <InlineMarkdown text={moment.text} /> }));
  const rising = value.length > 1 && Date.parse(value[0].at) <= Date.parse(value[value.length - 1].at);
  return <Timeline events={events} size="sm" byDay={false} time="relative" order={rising ? "oldest" : "newest"}
    onEventOpen={value.some((moment) => leads(moment.to)) ? (key) => { const { to } = value[Number(key)]; if (leads(to)) visit(to); } : undefined} />;
}

interface Entry { title: string; text?: string; tone: Tone; aside?: DisplayCell; to?: string }

function Items({ value, visit, leads }: DisplayDrawing<Entry[]>) {
  const items = value.map((entry, at) => ({
    id: String(at), label: entry.title, description: entry.text, data: entry, disabled: false,
    leading: entry.tone === "neutral" ? undefined : <Badge size="sm" dot tone={entry.tone}>{entry.tone === "success" ? "好" : entry.tone === "danger" ? "急" : "留意"}</Badge>,
    meta: entry.aside === undefined ? undefined : <DisplayValue value={entry.aside} />,
  }));
  return <List label="清单" items={items} selectionMode="none" activateOnPress onOpen={(item) => { if (leads(item.data?.to)) visit(item.data.to); }} />;
}

/* ---------- 种类到画法。放在模块里，引用不变 ---------- */

export const standard: Record<string, DisplayRenderer<any>> = {
  text: draw({ read: words, Draw: Writing }),
  document: draw({ read: words, Draw: (drawing) => /\.(?:md|markdown)$/iu.test(drawing.value.file ?? "") ? <Writing {...drawing} /> : <CodeBlock value={drawing.value.text} path={drawing.value.file} lineNumbers size="sm" /> }),
  code: draw({ read: words, Draw: ({ value }) => <CodeBlock value={value.text} language={value.language} title={value.title} size="sm" /> }),
  diff: draw({ read: words, Draw: Patch }),
  log: draw({ read: words, Draw: ({ value }) => <TerminalView text={value.text} title={value.title} fit={10} size="sm" /> }),
  notice: draw({
    read: (data) => { const { title, text: said, tone: how } = fields(data); return text(title) === undefined ? undefined : { title: text(title)!, said: text(said), tone: tone(how) }; },
    Draw: ({ value }) => <Callout tone={value.tone} title={value.title}>{value.said && <InlineMarkdown text={value.said} />}</Callout>,
  }),

  fields: draw({
    read: (data) => every(fields(data).fields, (field) => text(field.label) === undefined ? undefined : { label: text(field.label)!, value: field.value as DisplayCell, note: text(field.note) }),
    Draw: ({ value }) => <Facts items={value.map(({ label, value: cell, note }) => ({ key: label, term: label, value: <><DisplayValue value={cell} />{note && <> <Text tone="subtle" size="xs">{note}</Text></>}</> }))} />,
  }),
  stats: draw({
    read: (data) => every(fields(data).stats, (stat) => text(stat.label) === undefined ? undefined
      : { label: text(stat.label)!, value: stat.value as DisplayCell, note: text(stat.note), tone: tone(stat.tone), trend: Array.isArray(stat.trend) ? readings(stat.trend) : undefined }),
    Draw: ({ value }) => <MetricGroup label="数字" minWidth={130} joined>{value.map((stat) => <Metric key={stat.label} size="sm" label={stat.label} value={<DisplayValue value={stat.value} />} description={stat.note}
      tone={stat.tone === "neutral" ? undefined : stat.tone} trend={stat.trend} />)}</MetricGroup>,
  }),
  table: draw({ read: readSheet, Draw: Table }),
  list: draw({
    read: (data) => every(fields(data).items, (item): Entry | undefined => text(item.title) === undefined ? undefined : { title: text(item.title)!, text: text(item.text), tone: tone(item.tone), aside: item.aside as DisplayCell, to: text(item.to) }),
    Draw: Items,
  }),
  progress: draw({
    read: (data) => every(fields(data).gauges, (gauge) => text(gauge.label) === undefined ? undefined
      : { label: text(gauge.label)!, done: number(gauge.done), of: number(gauge.of), note: text(gauge.note), tone: gauge.tone === undefined ? "accent" as const : tone(gauge.tone) }),
    Draw: ({ value }) => <Stack gap={3}>{value.map(({ label, done, of, note, tone: how }) => <div key={label}>
      <ProgressBar label={label} showLabel size="sm" tone={how} value={done} max={of ?? 1} valueText={done !== undefined && of !== undefined ? `${done} / ${of}` : undefined} />
      {note && <Text as="p" size="xs" tone="subtle" style={{ margin: "4px 0 0" }}>{note}</Text>}
    </div>)}</Stack>,
  }),
  bars: draw({
    read: (data) => every(fields(data).bars, (bar) => text(bar.label) === undefined || number(bar.value) === undefined ? undefined : { key: text(bar.label)!, name: text(bar.label)!, value: number(bar.value)!, note: text(bar.reads) }),
    Draw: ({ value }) => <RankBars label="对比" items={value} keepOrder />,
  }),

  chart: draw({
    read: (data) => { const it = fields(data), rows = series(it.series); return rows && Array.isArray(it.steps) ? { title: text(it.title) ?? "图表", steps: it.steps.map(String), rows, levels: levels(it.levels) } : undefined; },
    Draw: ({ value }) => <BarChart label={value.title} categories={value.steps} series={keyed(value.rows)} mode="stack" limits={value.levels} height={190} />,
  }),
  trend: draw({
    read: (data) => { const it = fields(data), rows = series(it.series); return rows && Array.isArray(it.at) ? { title: text(it.title) ?? "走势", at: it.at.map((at) => new Date(String(at))), rows, levels: levels(it.levels) } : undefined; },
    Draw: ({ value }) => <TrendChart label={value.title} x={value.at} series={keyed(value.rows)} limits={value.levels} height={190} />,
  }),
  share: draw({
    read: (data) => { const it = fields(data), value = number(it.value); return value === undefined || text(it.label) === undefined ? undefined : { label: text(it.label)!, value, note: text(it.note) }; },
    Draw: ({ value }) => <Row gap={4}><ProgressRing label={value.label} value={value.value} max={1} size={64} center />
      <Stack gap={0}><Text weight="medium">{value.label}</Text>{value.note && <Text size="sm" tone="subtle">{value.note}</Text>}</Stack></Row>,
  }),

  tree: draw({ read: (data) => every(fields(data).nodes, readTwig), Draw: Branches }),
  timeline: draw({
    read: (data) => every(fields(data).moments, (moment): Moment | undefined => text(moment.at) === undefined || text(moment.title) === undefined ? undefined
      : { at: text(moment.at)!, title: text(moment.title)!, text: text(moment.text), tone: tone(moment.tone), to: text(moment.to) }),
    Draw: Past,
  }),
  figure: draw({
    read: (data) => { const it = fields(data); return text(it.image) === undefined ? undefined : { image: text(it.image)!, alt: text(it.alt) ?? "", caption: text(it.caption) }; },
    Draw: ({ value, block }) => <div className="du-displays-demo-figure"><Picture src={value.image} alt={value.alt} ratio={16 / 9} caption={value.caption} /><DisplayBlocks blocks={block.items} /></div>,
  }),

  actions: draw({
    read: (data) => every(fields(data).links, (link) => text(link.label) === undefined || text(link.to) === undefined ? undefined : { label: text(link.label)!, to: text(link.to)!, main: link.main === true }),
    Draw: ({ value }) => <Row wrap>{value.map(({ label, to, main }) => <DisplayLink key={to} button to={to} variant={main ? "solid" : "outline"}>{label}</DisplayLink>)}</Row>,
  }),
  link: draw({
    read: (data) => { const it = fields(data); return text(it.label) === undefined || text(it.to) === undefined ? undefined : { label: text(it.label)!, to: text(it.to)! }; },
    Draw: ({ value }) => <DisplayLink to={value.to}>{value.label}</DisplayLink>,
  }),

  stack: { Draw: ({ block }) => <DisplayBlocks blocks={block.items} /> },
  columns: { Draw: ({ block }) => <DisplayBlocks blocks={block.items} layout="columns" /> },
  section: draw({
    read: (data) => { const it = fields(data); return text(it.title) === undefined ? undefined : { title: text(it.title)!, folded: it.folded === true }; },
    Draw: ({ value, block }) => <Disclosure title={value.title} defaultOpen={!value.folded} variant="boxed" lazy><DisplayBlocks blocks={block.items} /></Disclosure>,
  }),
  tabs: draw({
    read: (data, block) => { const { titles } = fields(data); return Array.isArray(titles) && titles.length > 0 && titles.length === block.items?.length ? titles.map(String) : undefined; },
    Draw: ({ value, block }) => <Tabs defaultValue="0">
      <TabList label="分页" variant="soft" size="sm" items={value.map((label, at) => ({ id: String(at), label }))} />
      {block.items?.map((item, at) => <TabPanel key={at} id={String(at)} keep><div className="du-displays-demo-page"><DisplayBlocks blocks={[item]} /></div></TabPanel>)}
    </Tabs>,
  }),

  time: draw({ read: (data) => { const at = text(fields(data).at); return at === undefined || Number.isNaN(Date.parse(at)) ? undefined : at; }, Draw: ({ value }) => <Timestamp at={value} /> }),
  duration: draw({ read: (data) => number(fields(data).seconds), Draw: ({ value }) => <span>{spokenDuration(value * 1000)}</span> }),
  tag: draw({
    read: (data) => { const it = fields(data); return text(it.text) === undefined ? undefined : { text: text(it.text)!, tone: tone(it.tone) }; },
    Draw: ({ value }) => <Badge size="sm" dot={value.tone !== "neutral"} tone={value.tone}>{value.text}</Badge>,
  }),
};
