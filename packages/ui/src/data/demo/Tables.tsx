import { Facts } from "../../foundation/Card.tsx";
import { useEffect, useMemo, useRef, useState } from "react";
import { BarCell, BulkBar, DataPager, DataPanel, DataTable, DataTableTools, emptyTableView, FacetList, choiceOf, FilterBar, formatDate, formatDuration, formatMoney, formatNumber, RangeHistogram, setRule, StatusCell, TagsCell, TitleCell, useFilters, ViewTabs, type DataColumn, type DataTableHandle, type DataTableView, type FilterField, type FilterRule, type MoreRows, type NumberRange, type SavedView } from "../index.ts";
import { Button } from "../../foundation/Button.tsx";
import { formatBytes } from "../../foundation/format.ts";
import { Timestamp } from "../../foundation/Time.tsx";
import { Chapter, useReport } from "./Parts.tsx";
import { files, hueOfTag, makeSessions, modelOf, models, newestFirst, now, people, projects, sessions, stateOf, states, sum, type FileRow, type Session } from "./sample.ts";

const money = (value: number) => formatMoney(value);
const most = Math.max(...sessions.map((row) => row.duration));

const columns: DataColumn<Session>[] = [
  { key: "title", title: "任务", width: 230, grow: 2, pin: "left", hideable: false, card: "title", render: (row) => <TitleCell title={row.title} description={row.note || row.id} />, edit: { kind: "text", check: (draft) => draft.trim() ? null : "任务要有个名字" } },
  { key: "state", title: "状态", width: 116, groupable: true, card: "lead", format: (value) => stateOf(String(value)).label, render: (row) => <StatusCell tone={stateOf(row.state).tone} live={row.state === "running"}>{stateOf(row.state).label}</StatusCell> },
  { key: "project", title: "项目", width: 124, groupable: true, edit: { kind: "choice", options: projects.map((value) => ({ value, label: value })) } },
  { key: "model", title: "模型", width: 132, groupable: true, format: (value) => modelOf(String(value)).label },
  { key: "owner", title: "发起人", width: 96, groupable: true },
  { key: "started", title: "开始", width: 132, firstSort: "desc", render: (row) => <Timestamp at={row.started} /> },
  { key: "duration", title: "用时", width: 170, firstSort: "desc", hint: "从开始到结束，含等待回复的时间", render: (row) => <BarCell value={row.duration} max={most}>{formatDuration(row.duration)}</BarCell>, summary: (rows) => formatDuration(sum(rows.map((row) => row.duration)) / (rows.length || 1)) + " 平均" },
  { key: "cost", title: "花费", width: 104, align: "end", firstSort: "desc", format: (value) => money(Number(value)), summary: (rows) => money(sum(rows.map((row) => row.cost))) },
  { key: "budget", title: "预算", width: 96, align: "end", firstSort: "desc", format: (value) => value === null ? "–" : formatMoney(Number(value), "CNY", { digits: 0 }), edit: { kind: "number", check: (draft) => Number(draft) < 0 ? "预算不能是负数" : Number(draft) > 500 ? "单个任务最多 500" : null } },
  { key: "tokens", title: "用量", width: 100, align: "end", firstSort: "desc", format: (value) => formatNumber(Number(value), { compact: true }) },
  { key: "tags", title: "标签", width: 190, sortable: false, value: (row) => row.tags.join("、"), render: (row) => <TagsCell tags={row.tags.map((label) => ({ label, hue: hueOfTag(label) }))} limit={2} /> },
];

const fields: FilterField<Session>[] = [
  { key: "title", label: "任务", kind: "text", value: (row) => row.title },
  { key: "state", label: "状态", kind: "choice", value: (row) => row.state, options: states },
  { key: "project", label: "项目", kind: "choice", value: (row) => row.project },
  { key: "model", label: "模型", kind: "choice", value: (row) => row.model, options: models },
  { key: "owner", label: "发起人", kind: "choice", value: (row) => row.owner, options: people.map((value) => ({ value, label: value })) },
  { key: "tags", label: "标签", kind: "choice", value: (row) => row.tags },
  { key: "started", label: "开始时间", kind: "date", value: (row) => row.started },
  { key: "cost", label: "花费", kind: "number", value: (row) => row.cost, format: money },
];

interface Look { rules: FilterRule[]; view: DataTableView }
const base: DataTableView = { ...emptyTableView, sort: newestFirst };
const startViews: SavedView<Look>[] = [
  { id: "all", name: "全部", fixed: true, state: { rules: [], view: base } },
  { id: "mine", name: "等我处理", fixed: true, state: { rules: [{ id: "w", field: "state", op: "any", value: ["waiting"] }], view: base } },
  { id: "costly", name: "花费最高", state: { rules: [{ id: "c", field: "cost", op: "min", value: 5 }], view: { ...base, sort: [{ key: "cost", direction: "desc" }], groupBy: "project" } } },
];
const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));

function Workbench() {
  const report = useReport();
  const [rows, setRows] = useState(sessions);
  const [views, setViews] = useState(startViews), [current, setCurrent] = useState("all");
  const [rules, setRules] = useState<FilterRule[]>([]), [query, setQuery] = useState(""), [view, setView] = useState(base);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set()), [open, setOpen] = useState<string | null>(null), [side, setSide] = useState(false);
  const table = useRef<DataTableHandle>(null);
  const filters = useFilters({ rows, fields, rules, query, now });
  const saved = views.find((item) => item.id === current)!;
  const strip = (list: readonly FilterRule[]) => list.map(({ field, op, value }) => ({ field, op, value }));
  const changed = JSON.stringify([strip(rules), view]) !== JSON.stringify([strip(saved.state.rules), saved.state.view]);
  const show = (item: SavedView<Look>) => { setCurrent(item.id); setRules(item.state.rules); setView(item.state.view); setQuery(""); report("onSelect", item.name); };
  const costRule = rules.find((rule) => rule.field === "cost" && rule.op === "between");
  const costs = useMemo(() => filters.values("cost"), [filters]);

  return <DataPanel flush title="会话" description="双击任务、项目或预算可以直接改；右键一行有更多动作。" actions={<Button size="sm" variant="ghost" icon="sliders" aria-pressed={side} onClick={() => setSide(!side)}>分面</Button>}>
    <div className="du-data-demo-tools">
      <ViewTabs views={views} current={current} changed={changed} onSelect={show}
        onSave={(name) => { const id = `v${views.length}${name}`; setViews([...views, { id, name, state: { rules, view } }]); setCurrent(id); report("onSave", name); }}
        onUpdate={(id) => setViews(views.map((item) => item.id === id ? { ...item, state: { rules, view } } : item))} onRename={(id, name) => setViews(views.map((item) => item.id === id ? { ...item, name } : item))}
        onDelete={(id) => { setViews(views.filter((item) => item.id !== id)); show(views[0]!); }} />
      <DataTableTools columns={columns} view={view} onViewChange={setView} defaultView={base} onExport={() => report("onExport", `${table.current?.toCsv().length ?? 0} 个字`)} />
    </div>
    <div className="du-data-demo-tools"><FilterBar fields={fields} rules={rules} onRulesChange={setRules} query={query} onQueryChange={setQuery} placeholder="搜索任务、项目、发起人" facet={filters.facet} count={filters.rows.length} total={rows.length} /></div>
    <div className="du-data-demo-split" data-side={side || undefined}>
      {side && <aside><FacetList title="状态" values={filters.facet("state")} selected={choiceOf(rules, "state")} onChange={(next) => setRules(setRule(rules, fields[1]!, "any", next))} /><FacetList title="项目" values={filters.facet("project")} selected={choiceOf(rules, "project")} onChange={(next) => setRules(setRule(rules, fields[2]!, "any", next))} /><FacetList title="标签" values={filters.facet("tags")} selected={choiceOf(rules, "tags")} onChange={(next) => setRules(setRule(rules, fields[5]!, "any", next))} />
        <RangeHistogram title="花费" values={costs} domain={[0, 40]} bins={24} format={(value) => formatMoney(value, "CNY", { digits: 0 })} range={(costRule?.value as NumberRange | undefined) ?? [null, null]} onChange={(next) => setRules(setRule(rules, fields[7]!, "between", next))} /></aside>}
      <div>
        <DataTable ref={table} label="会话" columns={columns} rows={filters.rows} rowKey={(row) => row.id} view={view} onViewChange={setView} height={520} narrow="cards"
          selection="multi" selected={selected} onSelectedChange={(next) => { setSelected(next); report("onSelectedChange", `${next.size} 项`); }} currentRow={open} onRowOpen={(row) => { setOpen(row.id); report("onRowOpen", `${row.id} ${row.title}`); }}
          rowTone={(row) => row.state === "failed" ? "danger" : row.state === "waiting" ? "warning" : undefined} filtered={filters.active} onClearFilters={() => { setRules([]); setQuery(""); }}
          rowActions={(row) => [{ id: "open", label: "打开会话", icon: "external", onSelect: () => report("打开", row.id) }, { id: "copy", label: "复制编号", icon: "copy", description: row.id, onSelect: () => void navigator.clipboard?.writeText(row.id) }, { id: "pause", label: row.state === "paused" ? "继续" : "暂停", icon: "pause", disabled: row.state === "done", onSelect: () => setRows(rows.map((item) => item.id === row.id ? { ...item, state: item.state === "paused" ? "running" : "paused" } : item)) }, { type: "separator" }, { id: "delete", label: "删除", icon: "trash", danger: true, onSelect: () => setRows(rows.filter((item) => item.id !== row.id)) }]}
          detail={(row) => <Facts columns={3} items={[{ key: "id", term: "编号", value: row.id, copy: row.id, mono: true }, { key: "started", term: "开始", value: formatDate(row.started, "full") }, { key: "tools", term: "工具调用", value: `${row.tools} 次` }, { key: "tokens", term: "用量", value: formatNumber(row.tokens) }, { key: "tags", term: "标签", value: row.tags.join("、") }, { key: "note", term: "备注", value: row.note }]} />}
          onCellEdit={async (row, key, value) => { report("onCellEdit", `${row.id} · ${key} → ${value}`); await wait(700); if (key === "title" && String(value).includes("失败")) throw new Error("服务器没有接受这个名字"); setRows((old) => old.map((item) => item.id === row.id ? { ...item, [key]: value } : item)); }} />
        <BulkBar count={selected.size} onClear={() => setSelected(new Set())}><Button size="sm" variant="ghost" icon="archive" onClick={() => { setRows(rows.filter((row) => !selected.has(row.id))); setSelected(new Set()); report("归档", `${selected.size} 项`); }}>归档</Button><Button size="sm" variant="ghost" icon="download" onClick={() => report("导出", `${selected.size} 项`)}>导出</Button></BulkBar>
      </div>
    </div>
  </DataPanel>;
}

const wide: DataColumn<Session>[] = [{ key: "id", title: "编号", width: 100, pin: "left" }, ...columns.slice(0, 1).map((column) => ({ ...column, pin: undefined, edit: undefined })), ...columns.slice(1).map((column) => ({ ...column, edit: undefined })), ...Array.from({ length: 24 }, (_, index): DataColumn<Session> => ({ key: `m${index}`, title: `采样 ${index + 1}`, width: 92, align: "end", value: (row) => (row.tokens * (index + 3)) % 997 }))];

function Huge() {
  const [rows, setRows] = useState<Session[]>([]);
  const [took, setTook] = useState("");
  const make = () => { const from = performance.now(); setRows(makeSessions(100_000, 11, 900)); setTook(`生成用了 ${Math.round(performance.now() - from)} 毫秒`); };
  return <DataPanel flush title="十万行，三十五列" description={took || "行和列都只画看得见的部分。"} actions={<Button size="sm" onClick={make} disabled={rows.length > 0}>{rows.length ? "已生成" : "生成数据"}</Button>}>
    <DataTable label="十万行" columns={wide} rows={rows} rowKey={(row) => row.id} height={360} defaultView={{ rowHeight: "sm" }} />
  </DataPanel>;
}

const fileColumns: DataColumn<FileRow>[] = [{ key: "name", title: "名称", width: 240, grow: 1, card: "title" }, { key: "kind", title: "类型", width: 90 }, { key: "bytes", title: "大小", width: 100, align: "end", firstSort: "desc", format: (value) => formatBytes(Number(value)) }, { key: "changed", title: "修改时间", width: 130, firstSort: "desc", render: (row) => <Timestamp at={row.changed} /> }];

function Endless() {
  const all = useMemo(() => sessions.slice(0, 160), []);
  const [count, setCount] = useState(30), [state, setState] = useState<MoreRows["state"]>("idle"), tries = useRef(0);
  const load = () => { setState("loading"); setTimeout(() => { tries.current += 1; if (tries.current === 2) { setState("error"); return; } setCount((old) => { const next = Math.min(all.length, old + 30); setState(next === all.length ? "end" : "idle"); return next; }); }, 900); };
  return <DataTable label="逐步加载" columns={columns.slice(0, 4)} rows={all.slice(0, count)} rowKey={(row) => row.id} height={320} more={{ state, load }} selection="single" />;
}

function Paged() {
  const [page, setPage] = useState(1), [size, setSize] = useState(10), [status, setStatus] = useState<"ready" | "refreshing">("ready");
  useEffect(() => { setStatus("refreshing"); const timer = setTimeout(() => setStatus("ready"), 500); return () => clearTimeout(timer); }, [page, size]);
  const rows = useMemo(() => sessions.slice((page - 1) * size, page * size), [page, size]);
  return <div className="du-data-demo-stack"><DataTable label="分页" columns={columns.slice(0, 4)} rows={rows} rowKey={(row) => row.id} height={420} status={status} defaultView={{ rowHeight: "sm" }} /><DataPager page={page} pageSize={size} total={sessions.length} onPageChange={setPage} pageSizes={[10, 20, 50]} onPageSizeChange={(next) => { setSize(next); setPage(1); }} /></div>;
}

export function Tables() {
  return <Chapter title="数据表格" note="Tab 进入后用方向键走格子，空格勾选，回车打开，F2 编辑，Shift+F10 打开菜单。表头上 Shift 加方向键调列宽，再加 Ctrl 挪列。">
    <Workbench />
    <div className="du-data-demo-grid">
      <DataPanel flush className="du-data-demo-wide" title="树形" description="左右方向键收起和展开"><DataTable label="文件" columns={fileColumns} rows={files} rowKey={(row) => row.path} childRows={(row) => row.files} defaultOpen={new Set(["/素材"])} height={330} /></DataPanel>
      <DataPanel flush title="滚动加载" description="第二次会失败，可以重试"><Endless /></DataPanel>
    </div>
    <Huge />
    <DataPanel title="分页"><Paged /></DataPanel>
  </Chapter>;
}
