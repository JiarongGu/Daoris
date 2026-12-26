/* 几份交付各长什么样。放进产出面板里看，点到来源就去另一段对话。 */
import { createContext, use, useMemo, type ReactNode } from "react";
import { QuotedPassage } from "../../src/conversation/index.ts";
import { reportMarkdown, ResearchReport } from "../../src/context/index.ts";
import { BarCell, DataTable, Metric, MetricGroup, toCsv, TrendChart, type DataColumn } from "../../src/data/index.ts";
import { Callout, TextButton } from "../../src/foundation/index.ts";
import type { OutputContent } from "../../src/outputs/index.ts";
import { costOf, eveningsOf, flowFacts, percent, readerName, readers, tenth, voices, wayOf, ways, weeklyEnds, weeklyRest, weeks, whole, type Evening, type FlowVersion, type Way } from "./material.ts";
import { proposalOf, type Facts } from "./proposal.ts";

export interface Tracing {
  /** 去这个位置。它在另一段对话里时，回来的路会留着。 */
  visit: (path: string) => void;
  /** 建议书最近哪一版引用了它。没有就是 undefined。 */
  citedBy: (path: string) => number | undefined;
}
export const TracingContext = createContext<Tracing>({ visit: () => {}, citedBy: () => undefined });

/** 反过来追：这一份被用在了哪里。 */
function UsedIn({ path }: { path: string }) {
  const { visit, citedBy } = use(TracingContext), version = citedBy(path);
  return version !== undefined && <TextButton icon="link" onClick={() => visit(`建议书@${version}`)}>建议书第 {version} 版引用了它</TextButton>;
}

const Page = ({ label, children }: { label: string; children: ReactNode }) => <div className="desk-page" tabIndex={0} role="region" aria-label={label}>{children}</div>;

function Proposal({ facts, written, writing }: { facts: Facts; written?: number; writing: boolean }) {
  const { visit } = use(TracingContext), { report, sources, claims } = useMemo(() => proposalOf(facts, written), [facts, written]);
  return <Page label={report.title}><ResearchReport report={report} sources={sources} claims={written === undefined ? claims : undefined} writing={writing} onOpenSource={source => visit(source.id)} /></Page>;
}

const people = (value: number) => `${value} 人`;
const eveningColumns: DataColumn<Evening>[] = [
  { key: "day", title: "晚上", width: 84 },
  { key: "early", title: "20–21 点", align: "end", grow: 1, format: value => people(Number(value)) },
  { key: "late", title: "21–22 点", align: "end", grow: 1, firstSort: "desc", render: row => <BarCell value={row.late} max={90} tone={row.late > 50 ? "accent" : undefined}>{people(row.late)}</BarCell> },
  { key: "stay", title: "留到九点后", hint: "21–22 点在馆的人，占 20–21 点的几成", align: "end", grow: 1, value: row => row.late / row.early, format: value => percent(Number(value)) },
];

function Flow({ version }: { version: FlowVersion }) {
  const { average, share } = flowFacts(version), before = flowFacts(1).share;
  return (
    <Page label="客流汇总">
      <UsedIn path="客流/汇总" />
      <MetricGroup label="九点以后" joined minWidth={120}>
        <Metric size="sm" label="平均每晚在馆" value={whole(average)} unit="人" description="21–22 点" />
        <Metric size="sm" label="周五、周六占" value={percent(share)} description={version === 2 ? `补录前是 ${percent(before)}` : "第六周偏低"} />
        <Metric size="sm" label="对过的晚上" value={55} unit="晚" description="11 周，每周 5 晚" />
      </MetricGroup>
      <TrendChart label="九点后平均每晚在馆人数" x={weeks} height={208} zero marks={[{ at: 5, label: version === 1 ? "东门离线" : "已补录", tone: version === 1 ? "warning" : undefined }]} format={people} formatAxis={String} formatX={(_, at) => String(at + 1)}
        series={[{ key: "ends", name: "周五、周六", values: weeklyEnds(version) }, { key: "rest", name: "周二至周四", values: weeklyRest }]} />
      <DataTable<Evening> label="各晚平均在馆人数" columns={eveningColumns} rows={eveningsOf(version)} rowKey={row => row.day} />
      {version === 1 ? <Callout tone="warning" title="第六周还缺东门">那一周东门闸机离线了五晚，正按保安手记补，补完会出第 2 版。</Callout>
        : <Callout tone="success" title="第六周已经补上">东门缺的五晚按保安手记逐条补录，周五多 22 人，周六多 44 人。</Callout>}
    </Page>
  );
}

function Said() {
  const { visit } = use(TracingContext);
  return (
    <Page label="原话摘录">
      <p className="desk-note">{readers.length} 份访谈里最要紧的四段。按下任意一段，回到对话里它原来的位置。</p>
      {voices.map(voice => <section key={voice.id} className="desk-voice">
        <QuotedPassage quote={{ from: `${readerName(voice.id)}，${voice.when}`, text: voice.text }} onOpen={() => visit(`访谈/${voice.id}`)} />
        <UsedIn path={`访谈/${voice.id}`} />
      </section>)}
    </Page>
  );
}

const yuan = (value: number) => `${whole(value)} 元`;
type CostRow = Way & ReturnType<typeof costOf>;
const costRows = (flow: FlowVersion): CostRow[] => ways.map(one => ({ ...one, ...costOf(one.id, flow) }));
const costColumns: DataColumn<CostRow>[] = [
  { key: "label", title: "谁来值守", minWidth: 150, grow: 2 },
  { key: "night", title: "每晚", align: "end", grow: 1, format: value => yuan(Number(value)) },
  { key: "five", title: "五晚一年", align: "end", grow: 1, minWidth: 96, format: value => yuan(Number(value)) },
  { key: "two", title: "两晚一年", align: "end", grow: 1, minWidth: 92, format: value => yuan(Number(value)) },
  { key: "eachTwo", title: "两晚每人次", align: "end", grow: 1, minWidth: 96, format: value => `${tenth(Number(value))} 元` },
];

function Cost({ way, flow }: { way: string; flow: FlowVersion }) {
  const { visit } = use(TracingContext), chosen = costOf(way, flow), rows = useMemo(() => costRows(flow), [flow]);
  return (
    <Page label="费用测算">
      <UsedIn path="费用/测算" />
      <MetricGroup label="选定的做法" joined minWidth={120}>
        <Metric size="sm" label="五晚全开，一年" value={whole(chosen.five)} unit="元" description={`每人次 ${tenth(chosen.eachFive)} 元`} />
        <Metric size="sm" label="只开周五、周六" value={whole(chosen.two)} unit="元" description={`每人次 ${tenth(chosen.eachTwo)} 元`} />
        <Metric size="sm" label="两晚是五晚的" value="四成" description={`每晚 ${whole(chosen.night)} 元`} />
      </MetricGroup>
      <DataTable<CostRow> label="三种值守的费用" columns={costColumns} rows={rows} rowKey={row => row.id} currentRow={way} />
      <p className="desk-note">已选“{wayOf(way).label}”，一年按开馆 50 周算。每人次用的是<TextButton onClick={() => visit(`客流/汇总@${flow}`)}>客流汇总第 {flow} 版</TextButton>。</p>
    </Page>
  );
}

/* ---------- 交给产出面板的内容 ---------- */
export const proposalContent = (facts: Facts, written?: number): OutputContent => ({ type: "custom", render: ({ live }) => <Proposal facts={facts} written={written} writing={live} /> });
export const flowContent = (version: FlowVersion): OutputContent => ({ type: "custom", render: () => <Flow version={version} /> });
export const voicesContent: OutputContent = { type: "custom", render: () => <Said /> };
export const costContent = (way: string, flow: FlowVersion): OutputContent => ({ type: "custom", render: () => <Cost way={way} flow={flow} /> });
export const readersContent: OutputContent = {
  type: "table", rows: readers.map(({ id, who, nights, leaves, cares }) => ({ id, who, nights, leaves, cares })),
  columns: [{ key: "id", title: "编号", width: 72 }, { key: "who", title: "读者" }, { key: "nights", title: "常来的晚上" }, { key: "leaves", title: "几点走", width: 88 }, { key: "cares", title: "来做什么" }],
};

/* ---------- 取回到本机的文件 ---------- */
export interface SavedFile { name: string; text: string }
export function proposalFile(facts: Facts, version: number, written?: number): SavedFile {
  const { report, sources } = proposalOf(facts, written);
  return { name: `延时开放建议书-第${version}版.md`, text: reportMarkdown(report, sources) };
}
export const flowFile = (version: FlowVersion): SavedFile => ({ name: `客流汇总-第${version}版.csv`, text: toCsv(eveningsOf(version), eveningColumns) });
export const costFile = (flow: FlowVersion, version: number): SavedFile => ({ name: `费用测算-第${version}版.csv`, text: toCsv(costRows(flow), costColumns) });
export const voicesFile = (): SavedFile => ({ name: "原话摘录.md", text: `# 原话摘录\n\n${voices.map(voice => `## ${readerName(voice.id)}\n\n${voice.when}\n\n> ${voice.text}`).join("\n\n")}\n` });
export const readersFile = (): SavedFile => ({ name: "受访读者一览.csv", text: toCsv(readers, [{ key: "id", title: "编号" }, { key: "who", title: "读者" }, { key: "nights", title: "常来的晚上" }, { key: "leaves", title: "几点走" }, { key: "cares", title: "来做什么" }]) });
