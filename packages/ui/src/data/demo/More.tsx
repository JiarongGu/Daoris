import { Facts } from "../../foundation/Card.tsx";
import { useMemo, useState } from "react";
import { DataNotice, DataPanel, DataSkeleton, DataTable, DataTree, DetailPane, DonutChart, DrillStage, DrillTrail, formatDate, formatDuration, formatMoney, formatNumber, Metric, MetricGroup, RankBars, SpanTimeline, StatusCell, Timeline, TrendChart, UpcomingTimeline, useDrill, useDrillStage, type DataColumn, type DataStatus, type TimelineEvent } from "../index.ts";
import { Button } from "../../foundation/Button.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Chapter, useReport } from "./Parts.tsx";
import { daily, lastDays, makeEvents, modelOf, models, now, projects, sessions, settings, spans, stateOf, sum, type Session } from "./sample.ts";

const money = (value: number) => formatMoney(value);

export function Timelines() {
  const report = useReport();
  const [events, setEvents] = useState<TimelineEvent[]>(makeEvents), [earlier, setEarlier] = useState<"idle" | "loading" | "error">("idle"), [tried, setTried] = useState(false), [span, setSpan] = useState<string | null>("write-draft");
  const load = () => { setEarlier("loading"); setTimeout(() => { if (!tried) { setTried(true); setEarlier("error"); return; } setEarlier("idle"); setEvents((old) => [...old, ...[6, 7, 9].map((day) => ({ key: `old${old.length}-${day}`, at: now - day * 86_400_000, actor: "协调员", title: "完成了一次例行整理" }))]); }, 800); };
  const chosen = spans.find((item) => item.key === span);
  return <Chapter title="时间线" note="上面看一段段持续的事如何重叠，下面看一件件发生过的事。">
    <DataPanel title="这次协作的经过" description={chosen ? `选中：${chosen.name}` : "Ctrl 加滚轮缩放，拖动平移，下方总览里拖出一段"}><SpanTimeline label="协作经过" spans={spans} now={now} current={span} onSpanOpen={(key) => { setSpan(key); report("onSpanOpen", key); }} height={500} /></DataPanel>
    <div className="du-data-demo-grid">
      <DataPanel className="du-data-demo-wide" title="活动"><Timeline events={events} now={now} earlier={{ state: earlier, load }} /></DataPanel>
      <DataPanel className="du-data-demo-wide" title="接下来" description="到点的自己退出"><UpcomingTimeline label="接下来" now={now} items={[
        { key: "reset", at: now + 48 * 60_000, title: "5 小时额度重置", note: "两个账号一起", tone: "warning" }, { key: "report", at: now + 5 * 3_600_000, title: "每日汇总" }, { key: "week", at: now + 52 * 3_600_000, title: "每周额度重置" }]} /></DataPanel>
      <DataPanel title="紧凑" description="不分日，写相对时间"><Timeline size="sm" byDay={false} time="relative" now={now} events={makeEvents().slice(0, 9).map(({ icon: _, note: __, description: ___, ...event }) => event)} onEventOpen={(key) => report("onEventOpen", key)} /></DataPanel>
    </div>
  </Chapter>;
}

const short: DataColumn<Session>[] = [
  { key: "title", title: "任务", width: 160, grow: 1, card: "title" },
  { key: "state", title: "状态", width: 104, card: "lead", format: (value) => stateOf(String(value)).label, render: (row) => <StatusCell tone={stateOf(row.state).tone}>{stateOf(row.state).label}</StatusCell> },
  { key: "started", title: "开始", width: 124, firstSort: "desc", render: (row) => <Timestamp at={row.started} /> },
  { key: "cost", title: "花费", width: 90, align: "end", firstSort: "desc", format: (value) => money(Number(value)) },
];

interface Place { project?: string; model?: string }

function Level({ step }: { step: { label: string; state?: Place } }) {
  const drill = useDrillStage<Place>();
  const { project, model } = step.state ?? {};
  const rows = useMemo(() => sessions.filter((row) => (!project || row.project === project) && (!model || row.model === model)), [project, model]);
  const cost = (list: readonly Session[]) => sum(list.map((row) => row.cost));
  return <div className="du-data-demo-stack">
    <MetricGroup label={step.label} minWidth={140}><Metric size="sm" label="花费" value={money(cost(rows))} /><Metric size="sm" label="会话" value={formatNumber(rows.length)} /><Metric size="sm" label="平均用时" value={formatDuration(sum(rows.map((row) => row.duration)) / (rows.length || 1))} /></MetricGroup>
    {!project ? <RankBars label="各项目花费" items={projects.map((name) => ({ key: name, name, value: cost(rows.filter((row) => row.project === name)) }))} format={money} onItemOpen={(key) => drill.enter({ key, label: key, state: { project: key } })} />
      : !model ? <DonutChart label={`${project}的模型`} slices={models.map((item) => ({ key: item.value, name: item.label, color: item.color, value: rows.filter((row) => row.model === item.value).length }))} centerLabel="会话" onSliceOpen={(key) => drill.enter({ key, label: modelOf(key).label, state: { project, model: key } })} />
      : <DataTable label={`${project} · ${step.label}`} columns={short} rows={rows} rowKey={(row) => row.id} height={300} defaultView={{ sort: [{ key: "cost", direction: "desc" }] }} narrow="cards" />}
  </div>;
}

export function Drills() {
  const report = useReport();
  const root = useMemo(() => ({ key: "all", label: "全部项目", state: {} as Place }), []);
  const drill = useDrill<Place>({ root, onTrailChange: (trail) => report("onTrailChange", trail.map((step) => step.label).join(" › ") || "最外层") });
  const rows = useMemo(() => sessions.slice(0, 60), []);
  const [open, setOpen] = useState<string | null>(null);
  const at = rows.findIndex((row) => row.id === open), row = rows[at];
  return <Chapter title="钻取与详情" note="一层层往里看，回来时焦点和位置都还在。">
    <DataPanel title="项目 › 模型 › 会话"><div className="du-data-demo-stack"><DrillTrail drill={drill} /><DrillStage drill={drill}>{(step) => <Level step={step} />}</DrillStage></div></DataPanel>
    <DataPanel flush title="列表与详情" description="中间的边可以拖；窄处详情会盖上来">
      <div className="du-data-demo-pane"><DetailPane title={row?.title} detail={row ? <div className="du-data-demo-stack"><Facts items={[{ key: "id", term: "编号", value: row.id, copy: row.id, mono: true }, { key: "state", term: "状态", value: <StatusCell tone={stateOf(row.state).tone}>{stateOf(row.state).label}</StatusCell> }, { key: "project", term: "项目", value: row.project }, { key: "started", term: "开始", value: formatDate(row.started, "full") }, { key: "cost", term: "花费", value: money(row.cost) }, { key: "note", term: "备注", value: row.note }]} /><TrendChart label="逐分钟用量" legend={false} height={130} kind="area" x={Array.from({ length: 12 }, (_, index) => `${index + 1} 分`)} series={[{ key: "t", name: "用量", values: Array.from({ length: 12 }, (_, index) => (row.tokens * (index + 5)) % 4000), color: 5 }]} /></div> : null}
        onClose={() => setOpen(null)} position={row && { at: at + 1, total: rows.length }} onStep={(step) => { const next = rows[at + step]; if (next) setOpen(next.id); }}>
        <DataTable label="会话列表" columns={short} rows={rows} rowKey={(item) => item.id} height="fill" currentRow={open} onRowOpen={(item) => { setOpen(item.id); report("onRowOpen", item.id); }} /></DetailPane></div>
    </DataPanel>
    <div className="du-data-demo-grid"><DataPanel className="du-data-demo-wide" title="结构化内容" description="搜索会带出整条路径；左右键收起展开"><DataTree label="设置" value={settings} height={330} onPathOpen={(path) => report("onPathOpen", path)} /></DataPanel>
      <DataPanel title="字段"><Facts items={[{ key: "path", term: "位置", value: "文稿/访谈/二月/整理后的纪要-最终.md", copy: "文稿/访谈/二月/整理后的纪要-最终.md", mono: true }, { key: "owner", term: "负责人", value: "沈知夏" }, { key: "size", term: "长度", value: "一万两千字" }, { key: "due", term: "截止", value: null }]} /></DataPanel></div>
  </Chapter>;
}

const statuses: [DataStatus, string][] = [["ready", "正常"], ["loading", "首次加载"], ["refreshing", "更新中"], ["empty", "没有数据"], ["filtered", "筛选无果"], ["error", "出错"], ["stale", "过期"], ["offline", "离线"], ["denied", "无权查看"]];

export function States() {
  const report = useReport();
  const [status, setStatus] = useState<DataStatus>("loading");
  const back = async () => { await new Promise((done) => setTimeout(done, 700)); setStatus("ready"); report("onRetry"); };
  const none = status === "empty" || status === "filtered" || status === "loading";
  const has = status === "ready" || status === "refreshing" || status === "stale" || status === "offline" || status === "error";
  return <Chapter title="状态边界" note="同一个状态下，指标、图表和表格各自怎么说。">
    <div className="du-data-demo-bar" role="group" aria-label="状态">{statuses.map(([key, name]) => <Button key={key} size="sm" variant={status === key ? "soft" : "ghost"} aria-pressed={status === key} onClick={() => setStatus(key)}>{name}</Button>)}</div>
    <MetricGroup label="指标的状态">{["花费", "会话", "平均用时"].map((label, index) => <Metric key={label} label={label} value={["¥286.40", "1,204", "18 分 20 秒"][index]} status={status === "loading" ? "loading" : status === "error" || status === "denied" ? "error" : none ? "empty" : "ready"} trend={daily(sessions, 30, (row) => index ? 1 : row.cost)} delta={{ value: 0.12 - index * 0.1, better: "none" }} />)}</MetricGroup>
    <div className="du-data-demo-grid">
      <DataPanel className="du-data-demo-wide" title="图表" status={status} onRetry={back} onClearFilters={() => setStatus("ready")} skeleton={<DataSkeleton shape="bars" height={220} />}>{has && <TrendChart label="花费" x={lastDays(30)} height={220} kind="area" format={money} series={[{ key: "c", name: "花费", values: daily(sessions, 30, (row) => row.cost), color: "var(--du-accent)" }]} />}</DataPanel>
      <DataPanel title="第一次就失败" status={status === "ready" ? "ready" : "error"} message="连接超时，已等了 30 秒。" onRetry={back}>{status === "ready" && <DataNotice kind="empty" small title="现在好了" description="重试之后就会换回内容。" />}</DataPanel>
      <DataPanel flush className="du-data-demo-wide" title="表格"><DataTable label="状态示例" columns={short} rows={none || status === "denied" ? [] : sessions.slice(0, 6)} rowKey={(row) => row.id} status={status === "loading" || status === "refreshing" || status === "error" ? status : "ready"} filtered={status === "filtered"} onClearFilters={() => setStatus("ready")} onRetry={() => void back()} height={300} empty={status === "denied" ? <DataNotice kind="denied" /> : undefined} /></DataPanel>
      <DataPanel title="骨架的几种形状"><div className="du-data-demo-stack"><DataSkeleton shape="donut" height={150} /><DataSkeleton shape="list" rows={3} /></div></DataPanel>
    </div>
  </Chapter>;
}
