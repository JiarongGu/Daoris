/* 示例用的内容。都是编的，不联网，也不读任何文件。 */
import type { Display, DisplayBlock } from "../index.ts";

const minute = 60_000;
export const opened = Date.now();
export const ago = (minutes: number) => new Date(opened - minutes * minute).toISOString();

/** 画一片海岸，water 是水面的高低。 */
export function shore(water: number, sky = "#dfe7ea"): string {
  const line = 200 - water * 70;
  return "data:image/svg+xml;utf8," + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 480 270"><rect width="480" height="270" fill="${sky}"/><circle cx="368" cy="66" r="24" fill="#f3d9a4"/>`
    + `<path d="M0 150 90 96l70 44 84-66 96 72 140-30v184H0Z" fill="#8fa39a"/><path d="M0 190 120 150l110 40 90-22 160 34v98H0Z" fill="#5f7a6d"/>`
    + `<path d="M0 ${line}q60-12 120 0t120 0 120 0 120 0V270H0Z" fill="#4c7f94" opacity=".9"/><path d="M0 ${line + 22}q60-10 120 0t120 0 120 0 120 0" fill="none" stroke="#dcebf0" stroke-width="2" opacity=".6"/></svg>`);
}

const tag = (text: string, tone: string): DisplayBlock => ({ kind: "tag", data: { text, tone }, text });
const time = (at: string): DisplayBlock => ({ kind: "time", data: { at } });

/* ---------- 会一直更新的几份 ---------- */

const plates = ["岩礁带", "潮池", "沙滩", "盐沼", "红树林", "海草床", "河口", "海蚀崖"];

/** 图版校对，走到第 step 步。 */
export function proofing(step: number): readonly DisplayBlock[] {
  const done = Math.min(plates.length, step);
  return [
    { kind: "progress", data: { gauges: [{ label: "已核对的图版", done, of: plates.length, tone: done === plates.length ? "good" : undefined }] } },
    { kind: "table", key: "plates", data: {
      caption: "图版", columns: [{ title: "图版" }, { title: "进度" }, { title: "疑问", align: "end" }],
      rows: plates.map((name, at) => ({
        cells: [name, at < done ? tag("已核对", "good") : at === done ? tag("正在看", "live") : tag("排队", "plain"), at < done ? (at * 5 + 2) % 4 : 0],
        to: at === 1 ? "session/tide" : undefined,
      })),
    } },
    { kind: "section", key: "past", data: { title: "核对经过" }, items: [{ kind: "timeline", data: { moments: plates.slice(0, done).map((name, at) => (
      { at: ago(plates.length - at), title: `核对完${name}`, tone: "good", text: at === 1 ? "两处水位说法不一，已转给**潮位服务**。" : undefined })).reverse() } }] },
  ];
}

/** 潮位站，每步多一个读数。偶尔有一次没读到。 */
export function tide(step: number): readonly DisplayBlock[] {
  const count = 18;
  const at = Array.from({ length: count }, (_, index) => step - count + index + 1);
  const level = (turn: number, shift: number) => turn % 11 === 4 ? null : Number((2.1 + Math.sin((turn + shift) / 3.6) * 1.35).toFixed(2));
  const now = level(step, 0);
  return [
    { kind: "stats", data: { stats: [
      { label: "北礁水位", value: now === null ? "没读到" : `${now.toFixed(2)} 米`, tone: now !== null && now > 3.2 ? "warn" : "plain", trend: at.map((turn) => level(turn, 0)) },
      { label: "距上次读数", value: { kind: "duration", data: { seconds: 60 } } },
    ] } },
    { kind: "trend", data: { title: "水位", at: at.map((turn) => new Date(opened + (turn - step) * minute + step * 1000).toISOString()),
      series: [{ label: "北礁", values: at.map((turn) => level(turn, 0)) }, { label: "渔港", values: at.map((turn) => level(turn, 2)) }], levels: [{ label: "警戒", value: 3.2 }] } },
    { kind: "log", data: { title: "采集程序", text: at.slice(-7).map((turn) => level(turn, 0) === null ? `\u001b[33m第 ${turn} 次 没有回应，下一轮再试\u001b[0m` : `\u001b[32m第 ${turn} 次\u001b[0m 北礁 ${level(turn, 0)} 渔港 ${level(turn, 2)}`).join("\n") } },
  ];
}

export const quote: readonly DisplayBlock[] = [
  { kind: "fields", data: { fields: [{ label: "开本", value: "185 × 240 毫米" }, { label: "印数", value: 3000, note: "册" }, { label: "回复于", value: time(ago(95)) }] } },
  { kind: "bars", data: { bars: [{ label: "临海印务", value: 86, reads: "交期 12 天" }, { label: "青屿制版", value: 94, reads: "交期 7 天" }] } },
];

export const change: readonly DisplayBlock[] = [
  { kind: "text", data: { text: "读数缺一次时，不再写成零。校样里那两处低得反常的水位就是这样来的。\n\n- [x] 改了读数的写法\n- [x] 补了一条检查" } },
  { kind: "diff", data: { file: "tide/read.ts", text: "@@ -4,5 +4,5 @@\n export function read(raw: string) {\n   const level = Number.parseFloat(raw);\n-  return Number.isNaN(level) ? 0 : level;\n+  return Number.isNaN(level) ? null : level;\n }\n" } },
];

/* ---------- 每种块各一个 ---------- */

export interface Sample { group: string; name: string; by: string; block: DisplayBlock }

export const samples: readonly Sample[] = [
  { group: "文字", name: "文字", by: "Documents.Markdown", block: { kind: "text", data: { text: "潮池的水位以**北礁站**为准，见[潮位服务](session/tide)。\n\n1. 先核对时间\n2. 再核对高度\n\n> 大潮前后两天的照片不用。" } } },
  { group: "文字", name: "文件", by: "Developer.CodeBlock · Documents.Markdown", block: { kind: "document", data: { file: "stations.yaml", text: "stations:\n  - name: 北礁\n    datum: 黄海基面\n  - name: 渔港\n    datum: 黄海基面\n" } } },
  { group: "文字", name: "代码", by: "Developer.CodeBlock", block: { kind: "code", data: { language: "ts", title: "换算", text: "export const toMetres = (feet: number) => feet * 0.3048;" } } },
  { group: "文字", name: "改动", by: "Developer.DiffFile", block: change[1] },
  { group: "文字", name: "程序输出", by: "Developer.TerminalView", block: { kind: "log", data: { title: "检查", text: "\u001b[32m通过\u001b[0m 北礁\n\u001b[33m偏低\u001b[0m 渔港\n\u001b[32m通过\u001b[0m 河口" } } },
  { group: "文字", name: "提醒", by: "Foundation.Callout", block: { kind: "notice", data: { tone: "warn", title: "明天有大潮", text: "`渔港` 的照片要在 **九点前** 拍完。" } } },

  { group: "数值", name: "字段", by: "Data.Facts", block: { kind: "fields", data: { fields: [{ label: "拍摄地", value: "北礁" }, { label: "水深", value: 1.4, note: "米" }, { label: "状态", value: tag("可用", "good") }, { label: "拍摄于", value: time(ago(1440 * 3)) }] } } },
  { group: "数值", name: "要紧的数字", by: "Data.MetricGroup", block: { kind: "stats", data: { stats: [{ label: "入选", value: 24, tone: "good", trend: [3, 8, 7, 15, 24] }, { label: "退回", value: 2, tone: "bad", note: "都缺出处" }, { label: "平均用时", value: { kind: "duration", data: { seconds: 5400 } } }] } } },
  { group: "数值", name: "表格", by: "Data.DataTable", block: { kind: "table", data: { caption: "物种", columns: [{ title: "物种" }, { title: "核对" }, { title: "张数", align: "end" }], rows: [
    { cells: ["寄居蟹", tag("已核对", "good"), 12], to: "session/atlas" }, { cells: ["藤壶", tag("待核对", "warn"), 5] }, { cells: ["海葵", tag("已核对", "good"), 9] }] } } },
  { group: "数值", name: "清单", by: "Navigation.List", block: { kind: "list", data: { items: [{ title: "补拍退潮后的礁石", text: "要带刻度尺", tone: "warn", aside: time(ago(40)) }, { title: "确认海草的学名", aside: 3, to: "session/atlas" }] } } },
  { group: "数值", name: "进度", by: "Foundation.ProgressBar", block: { kind: "progress", data: { gauges: [{ label: "图注", done: 5, of: 8 }, { label: "等印厂回信", note: "对方没有说要多久" }, { label: "地图", done: 1, tone: "good" }] } } },
  { group: "数值", name: "对比", by: "Data.RankBars", block: { kind: "bars", data: { bars: [{ label: "岩礁", value: 42, reads: "42 张" }, { label: "沙滩", value: 17, reads: "17 张" }] } } },

  { group: "图表", name: "按步的量", by: "Data.BarChart", block: { kind: "chart", data: { title: "每天核对", steps: ["周一", "周二", "周三", "周四"], series: [{ label: "图版", values: [3, 5, null, 4] }, { label: "图注", values: [2, 1, null, 3] }], levels: [{ label: "计划", value: 6 }] } } },
  { group: "图表", name: "走势", by: "Data.TrendChart", block: { kind: "trend", data: { title: "水温", at: [ago(180), ago(120), ago(60), ago(0)], series: [{ label: "北礁", values: [18.2, 18.9, null, 19.4] }, { label: "渔港", values: [19.1, 19.3, 19.8, 20.2] }] } } },
  { group: "图表", name: "占比", by: "Foundation.ProgressRing", block: { kind: "share", data: { label: "有出处的图注", value: 0.75, note: "12 条里的 9 条" } } },

  { group: "结构", name: "层级", by: "Navigation.Tree", block: { kind: "tree", data: { nodes: [{ label: "潮间带", children: [{ label: "岩礁", note: "已核对", tone: "good", to: "session/atlas" }, { label: "潮池", note: "有疑问", tone: "warn" }] }, { label: "潮下带", folded: true, children: [{ label: "海草床" }] }] } } },
  { group: "结构", name: "经过", by: "Data.Timeline", block: { kind: "timeline", data: { moments: [{ at: ago(30), title: "补上三处出处", tone: "good", text: "都来自*北礁站*的记录。" }, { at: ago(220), title: "收到第一版图注" }] } } },
  { group: "结构", name: "图片", by: "Media.Picture", block: { kind: "figure", data: { image: shore(0.4), alt: "退潮时的海岸线", caption: "北礁，退潮" }, items: [{ kind: "fields", data: { fields: [{ label: "镜头", value: "35 毫米" }] } }] } },

  { group: "打开", name: "可以打开的", by: "Displays.DisplayLink", block: { kind: "actions", data: { links: [{ label: "去潮位服务", to: "session/tide", main: true }, { label: "example.org", to: "https://example.org/" }, { label: "去不了的地方", to: "javascript:void 0" }] } } },
  { group: "打开", name: "链接", by: "Displays.DisplayLink", block: { kind: "link", data: { label: "海岸图鉴", to: "session/atlas" } } },

  { group: "排列", name: "上下排", by: "Displays.DisplayBlocks", block: { kind: "stack", items: [{ kind: "text", data: { text: "上面一段。" } }, { kind: "text", data: { text: "下面一段。" } }] } },
  { group: "排列", name: "并排", by: "Displays.DisplayBlocks", block: { kind: "columns", items: [{ kind: "share", data: { label: "图注", value: 0.6 } }, { kind: "share", data: { label: "地图", value: 0.9 } }] } },
  { group: "排列", name: "可收起的一段", by: "Foundation.Disclosure", block: { kind: "section", data: { title: "拍摄说明", folded: true }, items: [{ kind: "text", data: { text: "涨潮前一小时离开礁石。" } }] } },
  { group: "排列", name: "分页", by: "Navigation.Tabs", block: { kind: "tabs", data: { titles: ["岩礁", "沙滩"] }, items: [{ kind: "text", data: { text: "岩礁上的照片以退潮后一小时为准。" } }, { kind: "bars", data: { bars: [{ label: "近景", value: 8 }, { label: "远景", value: 9 }] } }] } },

  { group: "行内", name: "时刻", by: "Foundation.Timestamp", block: time(ago(12)) },
  { group: "行内", name: "用时", by: "Foundation.spokenDuration", block: { kind: "duration", data: { seconds: 7500 } } },
  { group: "行内", name: "短标签", by: "Foundation.Badge", block: tag("已核对", "good") },
];

export const places: readonly { id: string; name: string; asked: string; answered: string }[] = [
  { id: "session/atlas", name: "海岸图鉴", asked: "把八张图版的水位和出处都核对一遍，有对不上的告诉我。", answered: "已经开始核对。进度在右边，表格可以排序，更新时不会打乱。发现水位对不上的，会转给潮位服务。" },
  { id: "session/tide", name: "潮位服务", asked: "校样里有两处水位低得反常，查一下是怎么来的。", answered: "是读数缺了一次，被写成了零。已经改好，右边是改动和实时水位。" },
];

export const placeName = (to: string) => places.find((place) => place.id === to)?.name ?? to;
export type { Display };
