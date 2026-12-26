import type { Tone } from "../../foundation/utils.ts";
import type { DataColor } from "../core/palette.ts";
import { addDays, dayKey, type SortRule, type Span, type TimelineEvent, type TreeNode } from "../index.ts";
import { startOfDay } from "../../foundation/format.ts";

/* 示例数据。同一颗种子每次得到同一份，只有日期跟着今天走。 */

export function random(seed: number): () => number {
  let state = seed;
  return () => { state = (state + 0x6d2b79f5) | 0; let t = Math.imul(state ^ (state >>> 15), 1 | state); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

export const now = Date.now();
export const today = startOfDay(now);

export type State = "running" | "waiting" | "done" | "failed" | "paused";
/** 一种结果怎么写、用哪种颜色。筛选只要前三样，表格里的状态要语气。 */
interface StateLook { value: State; label: string; color: DataColor; tone: Tone }
export const states: readonly StateLook[] = [
  { value: "running", label: "运行中", color: 1, tone: "accent" },
  { value: "waiting", label: "等你回复", color: 2, tone: "warning" },
  { value: "done", label: "已完成", color: 4, tone: "success" },
  { value: "failed", label: "没跑通", color: 8, tone: "danger" },
  { value: "paused", label: "已暂停", color: 6, tone: "neutral" },
];
export const stateOf = (value: string) => states.find((state) => state.value === value)!;

export const models = [{ value: "opus", label: "Claude Opus", color: 1 as const }, { value: "sonnet", label: "Claude Sonnet", color: 5 as const }, { value: "codex", label: "Codex", color: 4 as const }, { value: "grok", label: "Grok", color: 7 as const }, { value: "local", label: "本地模型", color: 2 as const }];
export const modelOf = (value: string) => models.find((model) => model.value === value)!;
export const projects = ["山海图鉴", "晨间播客", "租房对比", "星图编辑器", "家庭账本", "旅行手册"];
export const people = ["林澈", "周予安", "沈知夏", "许望", "顾南星", "陆闻"];
const tasks = ["整理访谈纪要", "修复同步冲突", "起草发布说明", "核对预算表", "重写登录流程", "对比三家报价", "翻译用户手册", "排查内存占用", "设计空状态插画", "归档旧素材", "补全单元测试", "梳理导航层级", "生成周报", "校对合同条款", "优化首屏加载", "拆分大组件"];
const tagNames = [["紧急", 8], ["调研", 5], ["写作", 3], ["代码", 1], ["设计", 7], ["复盘", 6]] as const;

export interface Session { id: string; title: string; project: string; model: string; state: State; owner: string; started: Date; duration: number; tokens: number; cost: number; tools: number; tags: string[]; budget: number | null; note: string }

export function makeSessions(count: number, seed = 7, days = 60): Session[] {
  const next = random(seed), pick = <T,>(list: readonly T[], lean = 1): T => list[Math.floor(next() ** lean * list.length)]!;
  return Array.from({ length: count }, (_, index) => {
    const age = next() ** 1.15 * days, model = pick(models, 1.4).value;
    const state: State = age < 0.4 ? pick(["running", "waiting", "running", "paused"] as const) : pick(["done", "done", "done", "done", "failed", "paused", "waiting"] as const, 1.2);
    const duration = Math.round((0.6 + next() ** 3 * 160) * 60_000), tokens = Math.round(duration / 60_000 * (900 + next() * 5200));
    const at = new Date(Math.min(now - 60_000, addDays(today, -Math.floor(age)) + (8 + next() * 13) * 3_600_000));
    return {
      id: `S-${String(count - index).padStart(5, "0")}`, title: pick(tasks), project: pick(projects, 1.3), model, state, owner: pick(people), started: at, duration, tokens,
      cost: Number((tokens / 1e6 * { opus: 42, sonnet: 18, codex: 22, grok: 15, local: 0 }[model]!).toFixed(2)), tools: Math.floor(next() * 90),
      tags: tagNames.filter(() => next() < 0.22).map(([name]) => name), budget: next() < 0.7 ? Math.round(1 + next() * 9) * 5 : null, note: next() < 0.35 ? "接着上次的结论继续" : "",
    };
  });
}
export const hueOfTag = (tag: string) => tagNames.find(([name]) => name === tag)?.[1];
export const sessions = makeSessions(1600);
export const newestFirst: SortRule[] = [{ key: "started", direction: "desc" }];

/** 半年里每天的会话数：近两个月来自上面的记录，更早的另外生成，周末少一些。 */
export const activity: ReadonlyMap<string, number> = (() => {
  const next = random(5), days = new Map<string, number>();
  for (let back = 190; back >= 0; back--) { const at = addDays(today, -back), quiet = new Date(at).getDay() % 6 === 0; days.set(dayKey(at), back < 60 || next() < 0.12 ? 0 : Math.round(next() * (quiet ? 12 : 34))); }
  for (const row of sessions) { const key = dayKey(row.started); days.set(key, (days.get(key) ?? 0) + 1); }
  return days;
})();

/** 按天汇总某个量，没有记录的日子是 0。 */
export function daily(rows: readonly Session[], days: number, read: (row: Session) => number): number[] {
  const at = new Map(Array.from({ length: days }, (_, index) => [dayKey(addDays(today, index - days + 1)), index]));
  const out = new Array<number>(days).fill(0);
  for (const row of rows) { const index = at.get(dayKey(row.started)); if (index !== undefined) out[index]! += read(row); }
  return out;
}
export const lastDays = (days: number) => Array.from({ length: days }, (_, index) => new Date(addDays(today, index - days + 1)));
export const sum = (list: readonly number[]) => list.reduce((a, b) => a + b, 0);

export interface FileRow { path: string; name: string; bytes: number; changed: Date; kind: string; files?: FileRow[] }
export const files: FileRow[] = (() => {
  const next = random(21);
  const file = (path: string, name: string, kind: string): FileRow => ({ path: `${path}/${name}`, name, kind, bytes: Math.round(800 + next() ** 4 * 9_000_000), changed: new Date(now - next() * 40 * 86_400_000) });
  const folder = (path: string, name: string, inner: FileRow[]): FileRow => ({ path: `${path}/${name}`, name, kind: "文件夹", files: inner, bytes: sum(inner.map((item) => item.bytes)), changed: new Date(Math.max(...inner.map((item) => item.changed.getTime()))) });
  return [
    folder("", "素材", [folder("/素材", "插画", ["山.png", "海.png", "云.png", "星.png"].map((name) => file("/素材/插画", name, "图片"))), folder("/素材", "录音", ["第一期.wav", "第二期.wav"].map((name) => file("/素材/录音", name, "音频"))), file("/素材", "授权说明.pdf", "文档")]),
    folder("", "稿件", ["初稿.md", "二稿.md", "定稿.md"].map((name) => file("/稿件", name, "文档"))),
    folder("", "脚本", [file("/脚本", "汇总.ts", "代码"), file("/脚本", "导出.ts", "代码")]),
    file("", "说明.md", "文档"),
  ];
})();

const toTree = (list: readonly FileRow[]): TreeNode[] => list.map((item) => ({ key: item.path, name: item.name, value: item.bytes, note: item.kind, ...(item.files && { children: toTree(item.files) }) }));
export const storage = toTree(files);

const minute = 60_000, start = now - 47 * minute;
const span = (key: string, name: string, from: number, long: number | null, parent?: string, more: Partial<Span> = {}): Span => ({ key, name, start: start + from * minute, end: long === null ? null : start + (from + long) * minute, ...(parent !== undefined && { parent }), ...more });
export const spans: Span[] = [
  span("plan", "理解需求", 0, 6.2, undefined, { color: 5 }), span("plan-read", "通读访谈记录", 0.2, 3.4, "plan"), span("plan-ask", "向你确认范围", 3.8, 2.2, "plan", { tone: "warning", note: "等了 2 分钟才得到回复" }),
  span("find", "并行调研", 6.4, 14.5, undefined, { color: 4 }), span("find-a", "调研员甲 · 竞品定价", 6.6, 9.1, "find"), span("find-b", "调研员乙 · 用户评价", 6.7, 13.9, "find", { marks: [{ at: start + 12 * minute, label: "触到访问上限，等待 40 秒" }] }), span("find-c", "调研员丙 · 政策变化", 7.1, 4.2, "find", { tone: "danger", note: "来源打不开，已换一个" }), span("find-c2", "调研员丙 · 换来源重试", 11.8, 5.6, "find"),
  span("write", "撰写报告", 21.2, 19.3, undefined, { color: 1 }), span("write-outline", "列提纲", 21.4, 2.6, "write"), span("write-draft", "写初稿", 24.1, 11.2, "write"), span("write-chart", "画图表", 28.5, 6.4, "write"), span("write-read", "通读修改", 35.6, 4.7, "write"),
  span("check", "核对与交付", 40.8, null, undefined, { color: 7 }), span("check-a", "核对引用", 41, 3.1, "check"), span("check-b", "导出文档", 44.3, null, "check"),
];

export function makeEvents(): TimelineEvent[] {
  const at = (day: number, hour: number, minutes: number) => Math.min(addDays(today, -day) + (hour * 60 + minutes) * minute, now - 2 * minute);
  return [
    { key: "e1", at: now - 3 * minute, actor: "撰写员", title: "正在导出文档", icon: "file", tone: "accent", live: true, meta: "已用 2 分" },
    { key: "e2", at: now - 9 * minute, actor: "核对员", title: "核对了 24 处引用", note: "其中 2 处来源已失效，换成了存档链接", icon: "check", tone: "success", description: "失效的两处分别在第 3 节和附录 B。原链接保留在脚注里，方便以后对照。" },
    ...["导航.tsx", "侧栏.tsx", "首页.tsx", "主题.css"].map((name, index) => ({ key: `edit${index}`, at: now - (18 + index) * minute, actor: "撰写员", title: `改动了 ${name}`, icon: "edit" as const, similar: "edit" })),
    { key: "e3", at: now - 31 * minute, actor: "调研员丙", title: "没有打开来源网页", note: "对方网站拒绝了自动访问，已换一个来源继续", icon: "alert", tone: "danger" },
    { key: "e4", at: now - 40 * minute, actor: "你", title: "回复：只看今年的数据", icon: "chat" },
    { key: "e5", at: at(1, 18, 20), actor: "协调员", title: "把任务拆成了三份", icon: "layers", tone: "info", description: "竞品定价、用户评价、政策变化。三份互不依赖，可以同时进行。" },
    { key: "e6", at: at(1, 17, 2), actor: "协调员", title: "提了一个问题，等待回复", icon: "help", tone: "warning", note: "要不要包含海外市场？" },
    { key: "e7", at: at(3, 10, 12), actor: "你", title: "创建了这个会话", icon: "sparkle" },
  ];
}

export const settings = {
  名称: "整理访谈纪要", 版本: 3, 启用: true, 上次运行: new Date(now - 9 * minute).toISOString(), 备注: null,
  成员: [{ 名字: "协调员", 模型: "Claude Opus", 权限: ["读取", "派发"] }, { 名字: "撰写员", 模型: "Claude Sonnet", 权限: ["读取", "写入"] }, { 名字: "核对员", 模型: "Codex", 权限: ["读取"] }],
  限额: { 每日费用: 50, 单次时长分钟: 90, 并行: 3, 超出时: "暂停并询问" },
  来源: { "docs/interviews": { 文件: 18, 大小: 482_113, 忽略: ["*.tmp", "草稿/**"] }, "docs/reports": { 文件: 6, 大小: 91_220, 忽略: [] } },
};
