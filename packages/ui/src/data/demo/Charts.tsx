import { useMemo, useState } from "react";
import { BarChart, DataPanel, formatDuration, formatMoney, formatNumber, formatPercent, FunnelChart, ScatterChart, Sparkline, Treemap, TrendChart } from "../index.ts";
import { formatBytes } from "../../foundation/format.ts";
import { Button } from "../../foundation/button.tsx";
import { Chapter, useReport } from "./parts.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { daily, lastDays, models, random, sessions, storage } from "./sample.ts";

const modes = [["group", "并排"], ["stack", "堆叠"], ["share", "占比"]] as const;

export function Charts() {
  const report = useReport();
  const [mode, setMode] = useState<(typeof modes)[number][0]>("group"), [flat, setFlat] = useState(false);
  const days = useMemo(() => lastDays(21), []);
  const now21 = useMemo(() => daily(sessions, 42, (row) => row.duration / 3_600_000), []);
  const delay = useMemo(() => { const next = random(5); return Array.from({ length: 48 }, (_, index) => index > 17 && index < 22 ? null : Math.round(620 + Math.sin(index / 5) * 180 + next() * 160 + (index === 33 ? 900 : 0))); }, []);
  const clock = useMemo(() => { const start = new Date(); start.setMinutes(0, 0, 0); return delay.map((_, index) => start.getTime() - (delay.length - 1 - index) * 1_800_000); }, [delay]);
  const weeks = ["第一周", "第二周", "第三周", "第四周"];
  const byWeek = models.slice(0, 4).map((model) => ({ key: model.value, name: model.label, color: model.color, values: weeks.map((_, week) => sessions.filter((row) => row.model === model.value && Math.floor((Date.now() - row.started.getTime()) / 604_800_000) === 3 - week).length) }));
  const points = useMemo(() => sessions.slice(0, 140).filter((row) => row.cost > 0).map((row) => ({ key: row.id, name: `${row.title} · ${row.id}`, x: row.duration / 60_000, y: row.cost, size: row.tools, group: row.model })), []);
  return <Chapter title="图表" note="每张图都能用键盘逐点读数，标题旁的按钮可以换成表格。图例单击隐藏，双击只看一条。">
    <div className="du-data-demo-grid">
      <DataPanel className="du-data-demo-wide" title="响应时间" description="断开处没有数据；尖峰标出了原因" switchable>
        <TrendChart label="响应时间" x={clock} height={240} format={(value) => formatDuration(value)} zero series={[{ key: "p50", name: "中位数", values: delay, color: "var(--du-accent)" }]} limits={[{ value: 1200, label: "提醒线 1.2 秒", tone: "warning" }]} marks={[{ at: 33, label: "切换了服务区域", tone: "danger" }]} onPointOpen={(index) => report("onPointOpen", `第 ${index + 1} 个点`)} />
      </DataPanel>
      <DataPanel title="和上期比" description="虚线是前三周" switchable><TrendChart label="运行时长" x={days} kind="area" height={240} format={(value) => `${formatNumber(value, { digits: 1 })} 小时`} formatAxis={(value) => formatNumber(value)} series={[{ key: "now", name: "近三周", values: now21.slice(21), color: 5 }, { key: "before", name: "前三周", values: now21.slice(0, 21), dashed: true, faint: true }]} /></DataPanel>
      <DataPanel className="du-data-demo-wide" title="每周会话" switchable actions={<><Segments size="xs" label="排法" options={modes.map(([value, label]) => ({ value, label }))} value={mode} onChange={setMode} /><Button size="xs" variant="ghost" aria-pressed={flat} onClick={() => setFlat(!flat)}>横向</Button></>}>
        <BarChart label="每周会话" categories={weeks} series={byWeek} mode={mode} orientation={flat ? "horizontal" : "vertical"} height={250} onBarOpen={(week, model) => report("onBarOpen", `${week} · ${model ?? "整组"}`)} />
      </DataPanel>
      <DataPanel title="盈亏" description="有正有负时从零线分开"><BarChart label="月度结余" categories={["七月", "八月", "九月", "十月", "十一月", "十二月"]} series={[{ key: "net", name: "结余", values: [1200, -340, 860, 1540, -910, 420], color: 4 }]} format={(value) => formatMoney(value, "CNY", { digits: 0 })} formatAxis={(value) => formatNumber(value, { compact: true })} height={250} /></DataPanel>
      <DataPanel className="du-data-demo-wide" title="时长与花费" description="圆越大，工具调用越多" switchable><ScatterChart label="时长与花费" points={points} xAxis={{ title: "用时（分钟）", zero: true }} yAxis={{ title: "花费（元）", zero: true }} sizeName="工具调用" groups={models.slice(0, 4).map((model) => ({ key: model.value, name: model.label, color: model.color }))} onPointOpen={(key) => report("onPointOpen", key)} /></DataPanel>
      <DataPanel title="从提问到交付"><FunnelChart label="从提问到交付" steps={[{ key: "ask", name: "提出任务", value: 1280 }, { key: "plan", name: "给出计划", value: 1204 }, { key: "work", name: "开始执行", value: 1011 }, { key: "check", name: "通过核对", value: 742 }, { key: "ship", name: "采纳结果", value: 698 }]} onStepOpen={(key) => report("onStepOpen", key)} /></DataPanel>
      <DataPanel className="du-data-demo-wide" title="空间占用" description="点进文件夹，退格返回上一级" switchable><Treemap label="全部文件" nodes={storage} format={(value) => formatBytes(value)} onLeafOpen={(node) => report("onLeafOpen", node.name)} onPathChange={(path) => report("onPathChange", path.at(-1) ?? "最外层")} /></DataPanel>
      <DataPanel title="小走势"><ul className="du-data-demo-sparks">{(["line", "area", "bars"] as const).map((kind, index) => { const values = daily(sessions, 24, (row) => index ? row.cost : 1); return <li key={kind}><span>{["会话", "花费", "每日花费"][index]}</span><Sparkline values={values} kind={kind} color={([1, 5, 4] as const)[index]} /><strong>{index ? formatMoney(values.at(-1)) : values.at(-1)}</strong></li>; })}<li><span>有缺口</span><Sparkline values={[3, 4, 4, 6, null, null, 5, 7, 8, 7]} tone="warning" /><strong>{formatPercent(0.8, { digits: 0 })}</strong></li><li><span>没有数据</span><Sparkline values={[]} /><strong>–</strong></li></ul></DataPanel>
    </div>
  </Chapter>;
}
