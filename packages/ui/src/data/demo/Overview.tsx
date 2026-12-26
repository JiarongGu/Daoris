import { useMemo, useState } from "react";
import { BarChart, CalendarHeat, choiceOf, DataPanel, dayKey, DonutChart, formatDuration, formatMoney, formatNumber, formatPercent, Freshness, HeatGrid, Meter, Metric, MetricGroup, PeriodPicker, periodRange, RankBars, RollingNumber, SplitMeter, toggleChoice, TrendChart, useFilters, type FilterField, type FilterRule, type IndexRange, type Period } from "../index.ts";
import { Button } from "../../foundation/button.tsx";
import { DAY } from "../../foundation/format.ts";
import { Chapter, useReport } from "./parts.tsx";
import { activity, daily, modelOf, models, now, projects, sessions, states, sum, type Session } from "./sample.ts";

const fields: FilterField<Session>[] = [
  { key: "model", label: "模型", kind: "choice", value: (row) => row.model, options: models },
  { key: "project", label: "项目", kind: "choice", value: (row) => row.project, options: projects.map((value) => ({ value, label: value })) },
  { key: "state", label: "状态", kind: "choice", value: (row) => row.state, options: states },
];
const money = (value: number) => formatMoney(value), wan = (value: number) => formatNumber(value, { compact: true });
const change = (value: number, before: number) => before ? value / before - 1 : null;

/** 几张图共用一组条件：点任何一块，其余跟着变；点第二次取消。 */
export function Overview() {
  const report = useReport();
  const [period, setPeriod] = useState<Period>({ days: 30 });
  const [rules, setRules] = useState<FilterRule[]>([]);
  const [range, setRange] = useState<IndexRange | null>(null);
  const [fetched, setFetched] = useState(now);
  const [busy, setBusy] = useState(false);

  const [from, until] = periodRange(period, now) ?? [now - 60 * DAY, now + DAY];
  const days = Math.min(120, Math.max(1, Math.round((until - from) / DAY)));
  const inside = useMemo(() => sessions.filter((row) => row.started.getTime() >= from && row.started.getTime() < until), [from, until]);
  const before = useMemo(() => sessions.filter((row) => row.started.getTime() >= from - (until - from) && row.started.getTime() < from), [from, until]);
  const { rows, facet, active } = useFilters({ rows: inside, fields, rules });
  const { rows: earlier } = useFilters({ rows: before, fields, rules });
  const press = (field: number, value: string) => { setRules(toggleChoice(rules, fields[field]!, value)); report("联动筛选", `${fields[field]!.label} · ${value}`); };

  const dates = useMemo(() => Array.from({ length: days }, (_, index) => new Date(from + index * DAY + DAY / 2)), [from, days]);
  const perDay = useMemo(() => {
    const at = new Map(dates.map((date, index) => [dayKey(date), index])), byModel = new Map(models.map((model) => [model.value, new Array<number>(days).fill(0)]));
    for (const row of rows) { const index = at.get(dayKey(row.started)); if (index !== undefined) byModel.get(row.model)![index]! += row.cost; }
    return byModel;
  }, [rows, dates, days]);
  const spend = sum(rows.map((row) => row.cost)), spent = sum(earlier.map((row) => row.cost));
  const failed = rows.filter((row) => row.state === "failed").length / (rows.length || 1), failedBefore = earlier.filter((row) => row.state === "failed").length / (earlier.length || 1);
  const longest = sum(rows.map((row) => row.duration)) / (rows.length || 1), longestBefore = sum(earlier.map((row) => row.duration)) / (earlier.length || 1);
  const hours = useMemo(() => { const grid = Array.from({ length: 7 }, () => new Array<number>(14).fill(0)); for (const row of rows) { const hour = row.started.getHours() - 8; if (hour >= 0 && hour < 14) grid[(row.started.getDay() + 6) % 7]![hour]! += 1; } return grid; }, [rows]);
  const byProject = projects.map((name) => ({ key: name, name, value: sum(rows.filter((row) => row.project === name).map((row) => row.cost)), before: sum(earlier.filter((row) => row.project === name).map((row) => row.cost)) }));
  const refresh = () => { setBusy(true); setTimeout(() => { setBusy(false); setFetched(Date.now()); report("onRefresh"); }, 1400); };
  const picked = range && [dates[range[0]], dates[range[1]]];

  return <Chapter title="一屏看清" note="点模型、项目或柱子，整屏一起收窄；在趋势图上横向拖动选出一段。">
    <div className="du-data-demo-bar"><PeriodPicker value={period} onChange={(next) => { setPeriod(next); setRange(null); report("onChange", JSON.stringify(next)); }} presets={[7, 30, 60]} allowAll={false} now={now} />
      {active && <Button size="sm" variant="ghost" icon="close" onClick={() => setRules([])}>取消联动</Button>}<span className="du-data-demo-end"><Freshness at={fetched} now={Math.max(now, fetched)} busy={busy} onRefresh={refresh} /></span></div>
    <MetricGroup label="关键指标" joined minWidth={180}>
      <Metric label="花费" value={<RollingNumber value={spend} format={money} />} hint="各模型按用量折算，不含本地模型。" delta={{ value: change(spend, spent), better: "down", description: "较上期" }} trend={daily(rows, Math.min(days, 60), (row) => row.cost)} />
      <Metric label="会话" value={<RollingNumber value={rows.length} />} unit="个" delta={{ value: change(rows.length, earlier.length), description: "较上期" }} trend={daily(rows, Math.min(days, 60), () => 1)} />
      <Metric label="平均用时" value={formatDuration(longest)} delta={{ value: change(longest, longestBefore), better: "down", description: "较上期" }} trend={daily(rows, Math.min(days, 60), (row) => row.duration / 60_000)} />
      <Metric label="没跑通" value={formatPercent(failed)} delta={{ value: failedBefore ? failed - failedBefore : null, better: "down", format: (value) => `${formatNumber(value * 100, { digits: 1 })} 个百分点` }} trend={daily(rows, Math.min(days, 60), (row) => Number(row.state === "failed"))} trendKind="bars" />
    </MetricGroup>
    <div className="du-data-demo-grid">
      <DataPanel className="du-data-demo-wide" title="每日花费" description={picked ? `${formatNumber(range![1] - range![0] + 1)} 天，共 ${money(sum([...perDay.values()].map((list) => sum(list.slice(range![0], range![1] + 1)))))}` : "按模型堆叠"} switchable status={busy ? "refreshing" : "ready"}>
        <TrendChart label="每日花费" x={dates} kind="stack" height={272} format={money} formatAxis={(value) => formatMoney(value, "CNY", { digits: 0 })} range={range} onRangeChange={(next) => { setRange(next); report("onRangeChange", next ? next.join(" – ") : "取消"); }} onPointOpen={(index) => report("onPointOpen", dayKey(dates[index]!))}
          series={models.filter((model) => model.value !== "local").map((model) => ({ key: model.value, name: model.label, color: model.color, values: perDay.get(model.value)! }))} />
      </DataPanel>
      <DataPanel title="模型分布" description="按会话数" switchable><DonutChart label="模型分布" slices={facet("model").map((item) => ({ key: item.value, name: item.label, value: item.count, color: modelOf(item.value).color }))} selected={choiceOf(rules, "model")} onSliceOpen={(key) => press(0, key)} centerLabel="会话" /></DataPanel>
      <DataPanel title="项目花费" description="刻线是上一期"><RankBars label="项目花费" items={byProject} format={money} selected={choiceOf(rules, "project")} onItemOpen={(key) => press(1, key)} /></DataPanel>
      <DataPanel title="结果" description="点一根柱子只看这一类" switchable><BarChart label="结果" categories={states.map((state) => ({ key: state.value, label: state.label }))} series={[{ key: "count", name: "会话", values: facet("state").map((item) => item.count) }]} values selected={choiceOf(rules, "state")} onBarOpen={(key) => press(2, key)} height={264} /></DataPanel>
      <DataPanel title="什么时候最忙" description="星期与钟点" switchable><HeatGrid label="会话的星期与钟点" rows={["一", "二", "三", "四", "五", "六", "日"].map((day) => `周${day}`)} columns={Array.from({ length: 14 }, (_, index) => `${index + 8}`)} value={(row, column) => hours[row]![column]!} format={(value) => `${value} 个会话`} name={(row, column) => `周${"一二三四五六日"[row]} ${column + 8}:00`} onCellOpen={(row, column) => report("onCellOpen", `周${"一二三四五六日"[row]} ${column + 8} 点`)} /></DataPanel>
      <DataPanel className="du-data-demo-wide" title="近半年的活动"><CalendarHeat label="每日会话数" values={activity} cell={27} until={now} format={(value) => `${value} 个会话`} onDayOpen={(day) => report("onDayOpen", day)} /></DataPanel>
      <DataPanel title="额度" footer="每周一零点重新计算">
        <div className="du-data-demo-stack"><Meter label="本周用量" value={312} max={500} format={(value) => `${value} 小时`} /><Meter label="Codex 五小时窗口" value={88} max={100} format={(value) => `${value}%`} text={<strong>88%</strong>} description="再用一会儿就要等到 18:40" /><Meter label="Grok 当日" value={97} max={100} format={(value) => `${value}%`} text={<strong>97%</strong>} description="快用完了，新任务会先排队" />
          <SplitMeter label="上下文占用" max={200_000} format={wan} parts={[{ key: "system", name: "规则", value: 12_400 }, { key: "files", name: "文件", value: 61_800 }, { key: "chat", name: "对话", value: 38_200 }, { key: "tools", name: "工具结果", value: 27_500 }]} onPartOpen={(key) => report("onPartOpen", key)} /></div>
      </DataPanel>
    </div>
  </Chapter>;
}
