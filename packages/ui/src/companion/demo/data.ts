/* 例子用的假数据。人名、公司、应用都是编的，图是当场画的。 */
import type { AppLink, CaptureTarget, DesktopNotice, GatherSource, ReturnWay, RewriteTask, SessionRef, SourceApp, TrayItem } from "../index.ts";

export const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));

export const desktop = { width: 1280, height: 720 };

export const apps = {
  writer: { id: "writer", name: "文稿", title: "门店周报.docx", icon: "fileText", hue: 1 },
  sheet: { id: "sheet", name: "表格", title: "到店统计.xlsx", icon: "table", hue: 3 },
  mail: { id: "mail", name: "邮件", title: "收件箱", icon: "mail", hue: 5 },
  board: { id: "board", name: "白板", title: "动线草图", icon: "palette", hue: 7 },
} satisfies Record<string, SourceApp>;

const picture = (width: number, height: number, inside: string) => `data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}">${inside}</svg>`)}`;
const line = (x: number, y: number, width: number, color = "#c9ccd6") => `<rect x="${x}" y="${y}" width="${width}" height="9" rx="4" fill="${color}"/>`;
const frame = (x: number, y: number, width: number, height: number, bar: string, inside: string) =>
  `<g transform="translate(${x} ${y})"><rect width="${width}" height="${height}" rx="12" fill="#fff" stroke="#00000022"/><path d="M0 12a12 12 0 0 1 12-12h${width - 24}a12 12 0 0 1 12 12v24H0z" fill="${bar}"/>${inside}</g>`;
const paper = [70, 94, 118, 142, 186, 210, 234, 278, 302].map((y, at) => line(36, y, [470, 440, 455, 210, 460, 430, 300, 465, 380][at]!)).join("");
const bars = [120, 170, 90, 210, 150, 240].map((height, at) => `<rect x="${40 + at * 66}" y="${330 - height}" width="40" height="${height}" rx="5" fill="${at === 5 ? "#5b6ee1" : "#aab4f0"}"/>`).join("");
const writer = frame(0, 0, 560, 480, "#e5e9fb", paper);
const sheet = frame(0, 0, 460, 380, "#def1e6", bars);

export const shots = {
  writer: picture(560, 480, writer),
  sheet: picture(460, 380, sheet),
  desktop: picture(desktop.width, desktop.height, `<rect width="1280" height="720" fill="#8492c8"/><circle cx="1080" cy="120" r="260" fill="#ffffff22"/><circle cx="180" cy="640" r="320" fill="#ffffff18"/>${frame(720, 90, 460, 380, "#def1e6", bars)}${frame(80, 70, 560, 480, "#e5e9fb", paper)}<rect y="672" width="1280" height="48" fill="#ffffffcc"/>`),
};

const scopes = [{ id: "view", label: "看得见的部分" }, { id: "whole", label: "整份内容", description: "包括要滚动才看得到的" }];
export const targets: CaptureTarget[] = [
  { id: "w-writer", kind: "window", title: "门店周报.docx", app: apps.writer, rect: { x: 80, y: 70, width: 560, height: 480 }, preview: shots.writer, active: true, scopes },
  { id: "w-sheet", kind: "window", title: "到店统计.xlsx", app: apps.sheet, rect: { x: 720, y: 90, width: 460, height: 380 }, preview: shots.sheet, scopes },
  { id: "w-mail", kind: "window", title: "收件箱", app: apps.mail, minimized: true },
  { id: "w-safe", kind: "window", title: "保险箱", app: { id: "safe", name: "密码本", icon: "lock", hue: 2 }, unavailable: "这个窗口不允许截取" },
  { id: "screen", kind: "screen", title: "主屏幕", rect: { x: 0, y: 0, ...desktop }, preview: shots.desktop },
];

export const sources: GatherSource[] = [
  { id: "selection", kind: "selection", label: "选中内容", description: "取文稿里选中的那一段" },
  { id: "screenshot", kind: "screenshot", label: "截屏", shortcut: "mod+shift+s" },
  { id: "window", kind: "window", label: "窗口" },
  { id: "clipboard", kind: "clipboard", label: "剪贴板", state: "permission", reason: "需要允许读取剪贴板" },
  { id: "app", kind: "app", label: "日程", icon: "calendar", state: "unavailable", reason: "日程应用没有打开" },
];

export const paragraphs = [
  { id: "p1", text: "本周我们把三家门店的到店数据重新核对了一遍，发现周末的客流比上周多了一成，但是成交并没有跟着一起涨上去，主要的原因是结账排队的时间太长了。" },
  { id: "p2", text: "下周打算先在河边店多开一个结账台，试五天，看看排队的人会不会少一些。" },
];

export const tasks = (tone: string, language: string): RewriteTask[] => [
  { id: "rewrite", label: "改写", icon: "edit", compare: "changes", options: [{ id: "tone", label: "语气", value: tone, choices: [{ id: "short", label: "简洁" }, { id: "formal", label: "正式", description: "适合发给外部" }, { id: "warm", label: "亲切" }] }] },
  { id: "translate", label: "翻译", icon: "globe", compare: "side", options: [{ id: "language", label: "译成", value: language, choices: [{ id: "en", label: "英文" }, { id: "ja", label: "日文" }] }] },
];

/* 按段落、做法和选项查好的结果，模拟写得有快有慢的几版。 */
export const results: Record<string, Record<string, readonly string[]>> = {
  p1: {
    short: [
      "本周重新核对了三家门店的到店数据，发现周末的客流比上周多了一成，但是成交没有跟着涨，主要的原因是结账排队太久。",
      "三家门店的到店数据核对完了：周末的客流比上周多了一成，成交没有涨，问题出在结账排队。",
    ],
    formal: ["本周，我们对三家门店的到店数据进行了复核，发现周末的客流较上周增长一成，但成交未同步上升，主要的原因是结账等候时间较长。"],
    warm: ["本周我们把三家门店的到店数据又核对了一遍，好消息是周末的客流比上周多了一成；不过成交还没有跟着涨上去，大家排队结账等得有点久。"],
    en: [
      "This week we rechecked visit data for our three stores. Weekend traffic rose by a tenth over last week, but sales did not follow, mainly because checkout lines were too long.",
      "We went back over this week's visits at all three stores. Weekend traffic was up ten percent, yet sales stayed flat. Long checkout lines are the main reason.",
    ],
    ja: ["今週、三店舗の来店データを再確認しました。週末の客数は先週より一割増えましたが、売上は伸びていません。主な原因はレジの待ち時間が長いことです。"],
  },
  p2: {
    short: ["下周先在河边店加开一个结账台，试五天，看看排队的人会不会少。"],
    formal: ["下周计划先在河边店增设一个结账台，试行五天，观察排队人数是否减少。"],
    warm: ["下周我们先在河边店多开一个结账台，试五天，希望大家能少排一会儿队。"],
    en: ["Next week we will open one more checkout at the Riverside store for five days and see whether the lines get shorter."],
    ja: ["来週はまず川辺店でレジを一台増やし、五日間試して、列が短くなるかを見ます。"],
  },
};

export const ways: ReturnWay[] = [
  { id: "replace", label: "替换原文", icon: "check", shortcut: "mod+enter" },
  { id: "after", label: "插在后面", description: "原文不动，新的一段放在下面", icon: "plus" },
  { id: "comment", label: "写成批注", icon: "chat", unavailable: "这份文稿没有开批注" },
];

const minute = 60_000;
const start = Date.now();
export const sessions: SessionRef[] = [
  { id: "weekly", title: "整理门店周报", state: "running", project: "门店运营", last: "数据核对完了，正在写第二节。", at: start - 4 * minute, unread: 2, link: "demo://session/weekly" },
  { id: "layout", title: "河边店动线调整", state: "waiting", project: "门店运营", last: "两种摆法都画好了，想先看哪一种？", at: start - 26 * minute, link: "demo://session/layout" },
  { id: "reply", title: "回复供应商的邮件", state: "done", project: "采购", last: "草稿放进邮件里了，还没有发。", at: start - 190 * minute, link: "demo://session/reply" },
];

export const trayItems: TrayItem[] = [
  { ...sessions[1]!, description: "想先看哪一种摆法？", actions: [{ id: "a", label: "靠窗的", primary: true }, { id: "b", label: "靠门的" }] },
  { ...sessions[0]!, description: "正在写第二节", progress: 0.6 },
  { ...sessions[2]!, description: "草稿放进邮件里了" },
];

export const trayKeys = [
  { id: "open", label: "打开小窗", keys: "alt+space" },
  { id: "shot", label: "截屏取材", keys: "mod+shift+s", state: "taken" as const },
];

export const links: AppLink[] = [
  { app: apps.writer, state: "live", scope: "当前文稿", readAt: start - 2 * minute, writable: true },
  { app: apps.sheet, state: "paused", scope: "选中的单元格", readAt: start - 30 * minute, writable: false },
  { app: apps.mail, state: "failed", error: "应用没有回应" },
];

export const notices: DesktopNotice[] = [
  { id: "n1", kind: "needs-you", title: "想先看哪一种摆法？", text: "靠窗的能多放两张桌子，靠门的排队更顺。", at: start - 3 * minute, source: { id: "layout", name: "河边店动线调整" }, from: { id: "lin", name: "小林" },
    actions: [{ id: "window", label: "靠窗的", primary: true }, { id: "door", label: "靠门的" }], reply: { placeholder: "说说你的想法", suggestions: ["两种都要", "等我回来再定"] } },
  { id: "n2", kind: "done", title: "图纸改好了", text: "入口往左挪了半米。", at: start - 9 * minute, source: { id: "layout", name: "河边店动线调整" } },
  { id: "n3", kind: "note", title: "量尺寸的照片收到了", at: start - 15 * minute, source: { id: "layout", name: "河边店动线调整" } },
  { id: "n4", kind: "failed", title: "没能打开到店统计", text: "表格被别的程序占着。关掉那边再试一次。", at: start - 6 * minute, source: { id: "weekly", name: "整理门店周报" }, actions: [{ id: "retry", label: "再试一次" }] },
];
