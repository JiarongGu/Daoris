// 示例里的人和事都是编的：几个来自不同厂家的帮手，一起筹备一场社区冬日市集。时刻都从打开页面的那一刻往前后推。
import type { AccountData } from "../core/limits.ts";
import type { CarryItem, CarryPlan } from "../core/carry.ts";
import type { CrewAgent, CrewRole } from "../core/crew.ts";
import type { Attempt } from "../core/loops.ts";
import type { RuleCheck, ScheduleRule } from "../core/schedule.ts";
import { addDays, joinDateTime, timeFrom, todayIn, toInstant } from "../core/dates.ts";
import type { ScheduleData } from "../schedule/Schedule.tsx";
import type { SwitchTarget } from "../switching/Switch.tsx";
import type {
  AlertData, BackgroundItem, BatonLeg, Checkpoint, FailureData, GateVerdict, HandoffData, MoveCheck, Participant, PlaceData, RemoteDevice, RepairRound, RunData, ScheduleOutcome, SetupStep, Stage,
} from "../types.ts";

const second = 1000, minute = 60 * second, hour = 60 * minute, day = 24 * hour;

export const lead: Participant = { id: "lead", name: "青禾", role: "统筹", maker: "Orchard", model: "Spring", tone: 1 };
export const site: Participant = { id: "site", name: "石桥", role: "场地", maker: "Brook", model: "Willow", tone: 3 };
export const money: Participant = { id: "money", name: "算盘", role: "预算", maker: "Meadow", model: "Summer", tone: 2 };
export const critic: Participant = { id: "critic", name: "望舒", role: "复核", maker: "Grove", model: "Autumn", tone: 6 };
export const writer: Participant = { id: "writer", name: "晚樱", role: "文字", maker: "Orchard", model: "Dew", tone: 5 };
export const finder: Participant = { id: "finder", name: "远山", role: "资料", maker: "Meadow", model: "Mist", tone: 4 };
export const team = [lead, site, money, critic, writer, finder];

export const places: PlaceData[] = [
  { id: "here", kind: "folder", name: "这台电脑", description: "文稿 / 冬日市集", state: "ready", facts: ["直接改原来的文件"] },
  { id: "copy", kind: "worktree", name: "单独一份副本", description: "冬日市集 · 报名页面", state: "ready", facts: ["不碰原来的文件", "做完再合回去"], recommended: true },
  { id: "box", kind: "container", name: "隔离环境", description: "不能上网，只看得见这个文件夹", state: "asleep", facts: ["第一次要准备 2 分钟"] },
  { id: "studio", kind: "remote", name: "书房的主机", description: "16 核 · 64 GB", state: "busy", facts: ["已有 3 件在跑"] },
  { id: "cloud", kind: "cloud", name: "云端", description: "关上电脑也接着做", state: "ready", facts: ["保留 7 天"] },
  { id: "old", kind: "remote", name: "旧笔记本", description: "上次连上是三天前", state: "offline", blocked: "现在连不上" },
];
export const placeOf = (id: string) => places.find((one) => one.id === id)!;

export const seedRuns = (now: number): RunData[] => [
  { id: "form", title: "报名页面，手机上也能填", phase: "running", who: lead, now: "正在给手机号一栏写校验", project: "冬日市集", branch: "报名页面", place: placeOf("copy"), source: "person", startedAt: now - 24 * minute, progress: { done: 4, total: 7 }, changes: { files: 9, added: 412, removed: 38 }, spent: "18.4 万字元", background: 3 },
  { id: "deposit", title: "在场馆网站上登记押金", phase: "needs-you", who: site, project: "冬日市集", place: placeOf("here"), source: "person", startedAt: now - 11 * minute, hold: { reason: "person", text: "场馆网站要短信验证，这一步得你亲手来" }, progress: { done: 2, total: 4 }, spent: "2.1 万字元", unread: true },
  { id: "notice", title: "给摊主的通知，中英两份", phase: "needs-you", who: writer, project: "冬日市集", place: placeOf("copy"), source: "agent", startedAt: now - 38 * minute, hold: { reason: "answer", text: "撤场写 17:00 还是 18:00？场馆和预算表里的说法不一样" }, progress: { done: 3, total: 5 }, changes: { files: 2, added: 86, removed: 12 }, spent: "4.7 万字元" },
  { id: "map", title: "画场地图，标出电源和消防通道", phase: "running", who: site, now: "正在量入口到第三排的距离", project: "冬日市集", place: placeOf("cloud"), source: "remote", startedAt: now - 6 * minute, progress: { done: 1, total: 5 }, spent: "1.6 万字元", background: 1 },
  { id: "budget", title: "核对预算，对照去年实际花费", phase: "limited", who: money, project: "冬日市集", place: placeOf("here"), source: "person", startedAt: now - 72 * minute, hold: { reason: "limit", text: "Meadow 的 5 小时额度用完了", until: now + 47 * minute }, progress: { done: 5, total: 6 }, changes: { files: 1, added: 24, removed: 24 }, spent: "31 万字元" },
  { id: "photos", title: "整理去年的 312 张照片，挑出能放上海报的", phase: "failed", who: finder, project: "海报", place: placeOf("studio"), source: "person", startedAt: now - 55 * minute, endedAt: now - 9 * minute, error: "共享相册连着三次读不出来，停在第 188 张", progress: { done: 188, total: 312 }, spent: "6.3 万字元", unread: true },
  { id: "weekly", title: "每周进度小结", phase: "queued", who: writer, project: "冬日市集", place: placeOf("cloud"), source: "schedule", hold: { reason: "slot", text: "同时只跑 4 件，前面还有 1 件" } },
  { id: "rain", title: "下雨时的备用安排", phase: "paused", who: lead, now: "停在“雨棚租借”", project: "冬日市集", place: placeOf("copy"), source: "person", startedAt: now - 3 * hour, progress: { done: 2, total: 6 }, spent: "3.9 万字元" },
  { id: "vendors", title: "把 43 份摊主报名表并成一张", phase: "done", who: finder, project: "冬日市集", place: placeOf("here"), source: "person", startedAt: now - 5 * hour, endedAt: now - 5 * hour + 14 * minute, progress: { done: 43, total: 43 }, changes: { files: 1, added: 43, removed: 0 }, spent: "7.2 万字元" },
  { id: "logo", title: "试三版市集的标志", phase: "stopped", who: writer, project: "海报", place: placeOf("copy"), source: "person", startedAt: now - 26 * hour, endedAt: now - 26 * hour + 8 * minute, spent: "1.1 万字元" },
];

export const seedStages = (now: number): Record<string, Stage[]> => ({
  form: [
    { id: "s1", title: "弄清楚要收哪些信息", state: "done", who: lead, startedAt: now - 24 * minute, endedAt: now - 21 * minute, description: "姓名、手机号、卖什么、要不要电" },
    { id: "s2", title: "搭出页面", state: "done", who: lead, startedAt: now - 21 * minute, endedAt: now - 11 * minute, description: "九个文件，电脑和手机两种排法" },
    { id: "s3", title: "填错时怎么说", state: "now", who: lead, startedAt: now - 11 * minute, description: "手机号、重复报名、断网" },
    { id: "s4", title: "换一位来检查", state: "todo", who: critic },
    { id: "s5", title: "你来看过再放出去", state: "blocked", description: "要等检查通过" },
  ],
  map: [
    { id: "m1", title: "量场地", state: "now", who: site, startedAt: now - 6 * minute },
    { id: "m2", title: "排摊位", state: "todo", who: site },
    { id: "m3", title: "标电源和通道", state: "todo", who: site },
  ],
  photos: [
    { id: "p1", title: "读照片", state: "failed", who: finder, startedAt: now - 55 * minute, endedAt: now - 9 * minute, description: "读到第 188 张" },
    { id: "p2", title: "去掉模糊和重复的", state: "blocked" },
    { id: "p3", title: "挑出十二张", state: "todo" },
  ],
});

export const seedCheckpoints = (now: number): Checkpoint[] => [
  { id: "c0", title: "开始之前", at: now - 24 * minute, changes: { files: 9, added: 412, removed: 38 } },
  { id: "c1", title: "定下要收的信息", at: now - 21 * minute, changes: { files: 9, added: 398, removed: 38 } },
  { id: "c2", title: "页面能打开了", at: now - 11 * minute, changes: { files: 3, added: 96, removed: 14 }, kept: true },
  { id: "c3", title: "加上手机号校验", at: now - 3 * minute, changes: { files: 0, added: 0, removed: 0 } },
];

export const seedBackground = (now: number): BackgroundItem[] => [
  { id: "server", kind: "program", title: "报名页面预览", command: "npm run preview", phase: "running", run: "form", startedAt: now - 19 * minute, address: "http://localhost:5178", tail: ["  报名页面已打开", "  本机  http://localhost:5178/", "", "14:02:11 更新 页面/报名.html", "14:06:40 更新 样式/手机.css", "14:09:02 更新 页面/报名.html"], omitted: 128, load: { cpu: 0.04, memory: "164 MB" } },
  { id: "phones", kind: "agent", title: "在六种手机尺寸上看一遍", phase: "running", run: "form", who: critic, now: "第 3 种：窄屏竖放", startedAt: now - 4 * minute, progress: { done: 2, total: 6 }, tail: ["390 宽：正常", "360 宽：提交按钮被键盘挡住，已记下"] },
  { id: "watch", kind: "watch", title: "盯着报名表有没有新的一行", phase: "waiting", run: "form", now: "上次看是 2 分钟前，没有变化", startedAt: now - 2 * hour },
  { id: "tests", kind: "command", title: "把填表的各种写法跑一遍", command: "npm test -- 报名", phase: "failed", run: "form", startedAt: now - 7 * minute, endedAt: now - 6 * minute, exitCode: 1, error: "38 项里有 1 项没过：座机号也能提交", tail: ["✓ 空着不能提交", "✓ 手机号少一位会提醒", "✗ 座机号不能当手机号", "    想要：提醒“请填手机号”", "    实际：提交成功", "", "37 过，1 没过，用了 41 秒"], omitted: 33, unread: true },
  { id: "tiles", kind: "command", title: "生成场地底图", command: "node 底图.mjs --比例 200", phase: "running", run: "map", startedAt: now - 90 * second, progress: { done: 12, total: 40 }, tail: ["第 12 块，共 40 块"], restarts: 1 },
  { id: "translate", kind: "agent", title: "通知翻成英文", phase: "done", run: "notice", who: writer, startedAt: now - 30 * minute, endedAt: now - 26 * minute, tail: ["译完，412 个词"] },
];

const past = (at: number, step: number, states: readonly ScheduleOutcome["state"][], texts: Partial<Record<ScheduleOutcome["state"], string>>): ScheduleOutcome[] =>
  states.map((state, own) => ({ id: `${at}-${own}`, at: at - (states.length - 1 - own) * step, state, ...(state === "done" ? { took: (70 + own * 23) * second } : {}), ...(texts[state] ? { text: texts[state] } : {}) }));

/** 过几天的某个时刻。 */
const at = (now: number, days: number, time: string, zone = "Asia/Shanghai") => toInstant(joinDateTime(addDays(todayIn(zone, now), days), time), zone);
/** 假的回答：不管规则怎么写，都说接下来五天各跑一次。 */
export const checkRule = (now: number) => (rule: ScheduleRule, zone: string): RuleCheck => {
  if (rule.kind === "event" || rule.kind === "manual") return {};
  if ("weekdays" in rule && rule.weekdays?.length === 0 || rule.kind === "monthly" && !rule.days.length) return { error: "至少选一天" };
  if ("times" in rule && !rule.times.length) return { error: "至少要有一个时刻" };
  const time = "times" in rule ? rule.times[0]! : rule.kind === "interval" ? rule.from ?? "00:00" : rule.at.slice(11) || "09:00";
  return { next: [1, 2, 3, 4, 5].map((days) => at(now, days, time, zone)), warning: rule.kind === "interval" && rule.minutes < 30 ? "跑得很密，会花不少额度" : undefined };
};

export const seedSchedules = (now: number): ScheduleData[] => [
  { id: "morning", title: "早间消息整理", prompt: "把昨晚到现在的摊主消息分成三类：要我决定的、能直接回的、只是知会的。能直接回的写好草稿，不要发出去。", rule: { kind: "daily", times: ["08:30"], weekdays: [1, 2, 3, 4, 5] }, zone: "Asia/Shanghai", on: true, next: [2, 3, 4, 5, 6].map((days) => at(now, days, "08:30")), who: writer, place: placeOf("cloud"), overlap: "skip", missed: "run-once", outcomes: past(now - 9 * hour, day, ["done", "done", "skipped", "done", "failed", "done", "done"], { failed: "邮箱要重新登录", skipped: "前一天的还没做完", done: "3 件要你决定，11 封草稿" }) },
  { id: "sheet", title: "对一遍报名表和收款", prompt: "报名表里有、收款里没有的，列一张单子。", rule: { kind: "interval", minutes: 120, from: "09:00", until: "21:00" }, zone: "Asia/Shanghai", on: true, next: [0, 1].flatMap((days) => [9, 11, 13, 15, 17, 19, 21].map((hours) => at(now, days, timeFrom(hours * 60)))).filter((one) => one > now), who: money, place: placeOf("here"), overlap: "skip", missed: "skip", outcomes: past(now - hour, 2 * hour, ["done", "done", "missed", "missed", "done", "done"], { missed: "那时电脑合着", done: "都对得上" }) },
  { id: "report", title: "每周进度小结", prompt: "写一页纸：做成了什么、还差什么、要谁决定。", rule: { kind: "daily", times: ["17:00"], weekdays: [5] }, zone: "Asia/Shanghai", on: true, next: [at(now, 6, "17:00")], who: writer, place: placeOf("cloud"), overlap: "queue", missed: "run-once", running: true, outcomes: past(now - 4 * day, 7 * day, ["done", "done", "done"], { done: "已经放进“周报”" }) },
  { id: "partner", title: "发给东京那边的进展", prompt: "三句话的日文进展，附上最新的场地图。", rule: { kind: "monthly", days: [1, 15], times: ["10:00"] }, zone: "Asia/Tokyo", on: true, next: [at(now, 6, "10:00", "Asia/Tokyo")], who: lead, place: placeOf("cloud"), outcomes: [] },
  { id: "signup", title: "有人报名就回一封确认", prompt: "按摊位种类选模板，写上摊位号和进场时间。", rule: { kind: "event", event: "signup", label: "报名表多了一行" }, zone: "Asia/Shanghai", on: true, who: writer, place: placeOf("cloud"), error: "所用的邮箱已经退出登录", outcomes: past(now - 26 * hour, 3 * hour, ["done", "done", "failed"], { failed: "邮箱要重新登录" }) },
  { id: "backup", title: "把照片备份到书房", rule: { kind: "daily", times: ["23:00"] }, zone: "Asia/Shanghai", on: false, who: finder, place: placeOf("studio"), outcomes: past(now - 6 * day, day, ["done", "done", "stopped"], {}) },
];

export const events = [{ id: "signup", label: "报名表多了一行" }, { id: "review", label: "有人要我看一眼" }, { id: "folder", label: "“收到的文件”里多了东西" }];

export const seedDevices = (now: number): RemoteDevice[] => [
  { id: "mac", name: "书桌上的电脑", kind: "desktop", reach: "full", state: "active", own: true },
  { id: "phone", name: "我的手机", kind: "phone", reach: "steer", state: "idle", description: "12 分钟前看过“报名页面”" },
  { id: "pad", name: "客厅的平板", kind: "tablet", reach: "view", state: "offline", seenAt: now - 2 * day },
];

export const seedAccounts = (now: number): AccountData[] => [
  { id: "grove", maker: "Grove", plan: "按量", using: 1, checkedAt: now - 6 * minute, windows: [{ id: "day", label: "今天", used: 0.12, level: "clear", resetsAt: now + 9 * hour, elapsed: 0.62, figure: "240 / 2,000 次" }] },
  { id: "orchard", maker: "Orchard", plan: "个人版", using: 3, checkedAt: now - 40 * second, windows: [
    { id: "5h", label: "5 小时", used: 0.58, level: "clear", resetsAt: now + 2.1 * hour, elapsed: 0.58 }, { id: "week", label: "每周", used: 0.44, level: "clear", resetsAt: now + 3.4 * day, elapsed: 0.51 },
    { id: "spring", label: "每周", scope: "Spring", used: 0.83, level: "close", resetsAt: now + 3.4 * day, elapsed: 0.51, runsOutAt: now + 18 * hour },
  ], extra: { on: false, figure: "本月上限 ¥100" } },
  { id: "brook", maker: "Brook", state: "unknown", using: 1, windows: [{ id: "week", label: "每周", resetsAt: now + 5 * day }] },
  { id: "meadow", maker: "Meadow", plan: "团队版", using: 2, checkedAt: now - 2 * minute, windows: [{ id: "5h", label: "5 小时", used: 1, level: "spent", resetsAt: now + 47 * minute, elapsed: 0.84 }, { id: "week", label: "每周", used: 0.71, level: "clear", resetsAt: now + 2 * day, elapsed: 0.71 }], extra: { on: true, used: 0.24, figure: "¥12 / ¥50" } },
];

export const crewAgents: CrewAgent[] = [
  { who: lead, state: "busy", limit: "clear", suits: ["lead", "build"], description: "长任务稳，擅长拆活" },
  { who: writer, state: "busy", limit: "clear", suits: ["words"], description: "中英都写得顺" },
  { who: site, state: "busy", limit: "unknown", suits: ["build", "look"], description: "会看图、会用浏览器" },
  { who: money, state: "free", limit: "spent", suits: ["build"], description: "算得准，47 分钟后有额度" },
  { who: critic, state: "free", limit: "clear", suits: ["check"], description: "爱挑毛病" },
  { who: finder, state: "off", suits: ["look"], description: "相册断开后没再连上" },
];

export const seedRoles: CrewRole[] = [
  { id: "lead", name: "统筹", duty: "拆活、分活、把结果合在一起", required: true, holders: ["lead"], backups: ["critic"] },
  { id: "build", name: "动手", duty: "做页面、改表格、画图", required: true, many: true, holders: ["money", "site"], backups: ["lead"], now: ["site"] },
  { id: "words", name: "文字", duty: "通知、说明、翻译", holders: ["writer"], backups: ["lead"] },
  { id: "look", name: "找资料", duty: "翻旧文件和相册", holders: ["finder"], backups: ["site"], now: ["site"] },
  { id: "check", name: "复核", duty: "从头看一遍，找出不对的地方", required: true, holders: ["critic"], backups: ["money"] },
];

export const handoff = (now: number): HandoffData => ({
  id: "h1", from: lead, to: critic, title: "检查报名页面", state: "working", at: now - 4 * minute, reason: "做的人不查自己做的",
  note: "先看填错时说的话清不清楚，再看手机上按钮会不会被键盘挡住。颜色不用看，定过了。", progress: { done: 2, total: 6 },
  items: [{ id: "f1", kind: "branch", label: "报名页面", description: "9 个文件" }, { id: "f2", kind: "decision", label: "不收身份证号" }, { id: "f3", kind: "decision", label: "手机号只收 11 位" }, { id: "f4", kind: "open", label: "座机号要不要提醒" }],
});

export const seedLegs = (now: number): BatonLeg[] => [
  { id: "l1", who: finder, role: "找资料", state: "done", text: "去年 43 位摊主的报名表", startedAt: now - 5 * hour, endedAt: now - 5 * hour + 14 * minute },
  { id: "l2", who: lead, role: "统筹", state: "done", text: "定下收哪些信息，搭出页面", startedAt: now - 24 * minute, endedAt: now - 11 * minute },
  { id: "l3", who: critic, role: "复核", state: "returned", text: "退回一次：座机号也能提交", startedAt: now - 11 * minute, endedAt: now - 7 * minute },
  { id: "l4", who: lead, role: "动手", state: "now", text: "补上手机号校验", startedAt: now - 7 * minute },
  { id: "l5", who: critic, role: "复核", state: "next", text: "再看一遍" },
  { id: "l6", who: writer, role: "文字", state: "next", text: "写页面上的说明" },
];

/** 看的是哪一版，过不过时由宿主算。 */
export type SeedVerdict = GateVerdict & { version?: string };
export const judged = (verdicts: readonly SeedVerdict[], version: string): GateVerdict[] => verdicts.map((one) => {
  const stale = one.version !== undefined && one.version !== version;
  return { ...one, stale, holds: one.required !== false && one.state !== "waived" && (one.state !== "passed" || stale) };
});
export const seedVerdicts = (now: number): SeedVerdict[] => [
  { id: "v1", who: critic, angle: "能不能用", state: "changes", open: 2, text: "座机号也能提交；窄屏上按钮被键盘挡住", version: "第 4 版", at: now - 7 * minute },
  { id: "v2", who: writer, angle: "读起来", state: "passed", text: "说法清楚，没有让人猜的地方", version: "第 3 版", at: now - 16 * minute },
  { id: "v3", who: money, angle: "数目", state: "todo", required: true },
  { id: "v4", who: site, angle: "看起来", state: "running", required: false, version: "第 5 版" },
];

export const seedRounds = (now: number): RepairRound[] => [
  { id: "r1", number: 1, who: critic, found: 6, fixed: 4, open: 2, text: "四处说法含糊，已经改掉", at: now - 18 * minute },
  { id: "r2", number: 2, who: critic, found: 2, fixed: 1, open: 3, text: "修按钮时又挤坏了手机号一栏", at: now - 12 * minute },
  { id: "r3", number: 3, who: critic, found: 1, fixed: 2, open: 2, text: "还剩座机号和键盘", at: now - 7 * minute },
];

export const loopAttempts = (now: number): Attempt[] => [
  { id: "a1", at: now - 19 * minute, text: "把手机号规则改成“1 开头 11 位”", result: "failed", sign: "座机号也能提交", description: "页面上拦住了，直接提交没拦住" },
  { id: "a2", at: now - 15 * minute, text: "在提交前再查一遍", result: "failed", sign: "座机号也能提交" },
  { id: "a3", at: now - 11 * minute, text: "换一个写法，规则不变", result: "failed", sign: "座机号也能提交" },
  { id: "a4", at: now - 7 * minute, text: "又换回第一种写法", result: "failed", sign: "座机号也能提交", description: "和第一次的结果一字不差" },
];

export const review = (now: number) => ({
  id: "rv", from: critic, subject: "报名页面 · 第 4 版", state: "changes" as const, at: now - 7 * minute, summary: "大体能用。有一处会收进错的号码，放出去之前要改。", covered: ["6 种手机尺寸", "38 种填法", "断网时提交"],
  findings: [
    { id: "f1", weight: "must" as const, title: "座机号也能提交", description: "填 `010-12345678` 会显示“报名成功”。页面上的检查没有传到真正保存的地方。", where: "页面/报名.html:88", state: "fixing" as const },
    { id: "f2", weight: "should" as const, title: "窄屏上提交按钮被键盘挡住", where: "样式/手机.css:41", state: "open" as const },
    { id: "f3", weight: "note" as const, title: "“摊位种类”可以按去年的数量排", state: "dismissed" as const, reply: "今年换了分类，去年的数量对不上" },
  ],
});

export const seedAlerts = (now: number): AlertData[] => [
  { id: "n1", kind: "needs-you", title: "场馆网站要短信验证", text: "登记押金做到一半，这一步得你亲手来", at: now - 2 * minute, from: site, source: { id: "deposit", name: "登记押金" }, actions: [{ id: "take", label: "我来做", primary: true }] },
  { id: "n2", kind: "needs-you", title: "撤场写 17:00 还是 18:00？", text: "场馆说 18:00 清场，预算表按 17:00 算的人工", at: now - 8 * minute, from: writer, source: { id: "notice", name: "给摊主的通知" }, actions: [{ id: "17", label: "17:00" }, { id: "18", label: "18:00" }] },
  { id: "n3", kind: "failed", title: "照片只整理到第 188 张", text: "共享相册连着三次读不出来", at: now - 9 * minute, from: finder, source: { id: "photos", name: "整理照片" }, actions: [{ id: "recover", label: "看看怎么办" }] },
  { id: "n4", kind: "limit", title: "Meadow 的 5 小时额度用完了", text: "“核对预算”停在最后一步，47 分钟后自己接着做", at: now - 14 * minute, source: { id: "budget", name: "核对预算" } },
  { id: "n5", kind: "handoff", title: "望舒退回了报名页面", text: "座机号也能提交", at: now - 7 * minute, from: critic, source: { id: "form", name: "报名页面" }, read: true },
  { id: "n6", kind: "schedule", title: "早间消息整理做好了", text: "3 件要你决定，11 封草稿", at: now - 9 * hour, from: writer, source: { id: "morning", name: "早间消息整理" }, read: true },
  { id: "n7", kind: "done", title: "43 份报名表已经并成一张", at: now - 5 * hour + 14 * minute, from: finder, source: { id: "vendors", name: "摊主报名表" }, read: true },
];

export const seedFailure = (now: number): FailureData => ({
  id: "photos", title: "共享相册读不出来", text: "读到第 188 张时相册断开了。远山自己试过三次，每次都停在同一张。", at: now - 9 * minute, who: finder,
  kept: ["前 187 张已经分好类", "挑中的 7 张在“候选”里"], lost: ["第 188 张的处理结果"], retries: { done: 3, total: 5 }, retryAt: now + 95 * second,
  attempts: [
    { id: "t1", at: now - 21 * minute, text: "等 10 秒再读", result: "failed" }, { id: "t2", at: now - 16 * minute, text: "重新连接相册", result: "failed", description: "连上了，读第 188 张时又断" },
    { id: "t3", at: now - 9 * minute, text: "换一条线路再连", result: "failed", description: "同一张，同一个报错" },
  ],
  options: [
    { id: "skip", title: "跳过第 188 张，接着往下", description: "大概是这一张坏了。跳过的会列成单子给你", recommended: true }, { id: "local", title: "改读我电脑上的备份", description: "备份停在去年十一月，少 26 张" },
    { id: "other", title: "换石桥来接着做", description: "分好的 187 张会一起交过去" }, { id: "again", title: "从头再来", description: "已经分好的 187 张会重新分", danger: true }, { id: "wait", title: "等相册修好", disabled: "相册没有说什么时候恢复" },
  ],
  raw: "AlbumReadError: connection reset while reading item 188/312\n    at readItem (album.mjs:204:13)\n    at async sortPhotos (sort.mjs:61:22)\n  cause: ECONNRESET",
});

export const carryItems: CarryItem[] = [
  { id: "goal", kind: "rule", label: "要做成什么样", description: "你最开始说的话和后来改过的两处", size: 1_200, fixed: true },
  { id: "decisions", kind: "decision", label: "已经定下的 6 件事", description: "手机号只收 11 位、不收身份证号……", size: 2_400, fixed: true },
  { id: "files", kind: "file", label: "正在改的 9 个文件", size: 46_000, brief: 9_000 },
  { id: "talk", kind: "talk", label: "到现在的对话", description: "61 句", size: 88_000, brief: 7_500 },
  { id: "output", kind: "output", label: "运行过的命令和输出", size: 52_000, brief: 3_800 },
  { id: "memory", kind: "memory", label: "项目里记住的事", size: 5_600, brief: 1_400 },
  { id: "old", kind: "file", label: "去年的报名表", description: "很久没翻过了", size: 34_000 },
];

const brief = { files: "brief", talk: "brief", output: "brief", memory: "brief" } as const;
/** 三种余地各配好的带法：都带、只带摘要、连摘要也留下。 */
export const carryPlans: Record<number, CarryPlan> = { 260_000: {}, 60_000: brief, 3_000: { files: "leave", talk: "leave", output: "leave", memory: "leave", old: "leave" } };

export const switchTargets: SwitchTarget[] = [
  { who: critic, window: 400_000, room: 320_000, limit: "clear", description: "装得下全部，额度也宽裕", recommended: true }, { who: writer, window: 120_000, room: 96_000, plan: brief, limit: "clear", description: "要把对话和输出压成摘要" },
  { who: site, window: 60_000, room: 48_000, plan: { ...brief, old: "leave" }, limit: "unknown", description: "只装得下要紧的", misses: [{ id: "shots", label: "对话里的两张截图", description: "这个型号看不了图" }] }, { who: money, window: 200_000, limit: "spent", blocked: "额度用完了，47 分钟后恢复" },
];

/** 每个去处检查出来的事。 */
export const moveChecks = (place: string, saved: boolean): MoveCheck[] => [
  { id: "work", title: saved ? "改动都存好了" : "有 3 个文件改了还没存下", state: saved ? "ok" : "stop", ...(saved ? {} : { description: "不存下，那边就看不到", fix: "现在存下" }) },
  { id: "tools", title: place === "box" ? "那边不能上网" : "要用的程序那边都有", state: place === "box" ? "note" : "ok", ...(place === "box" ? { description: "装新东西和查资料都做不了" } : {}) },
  { id: "server", title: "“报名页面预览”会停下", state: "note", description: "到了那边会重新打开，地址可能不一样" },
  { id: "keys", title: place === "cloud" ? "邮箱的登录不会带过去" : "登录都还在", state: place === "cloud" ? "note" : "ok", ...(place === "cloud" ? { description: "用到时会问你" } : {}) },
];

export const setupSteps = (at = 2): SetupStep[] => ["开一个新的环境", "取来文件", "装上要用的程序", "打开预览"].map((title, own) => ({
  id: `u${own}`, title, state: own < at ? "done" : own === at ? "running" : "todo",
}));

/** 最近二十四小时，每小时用掉多少。 */
export const usage = [2, 1, 0, 0, 0, 0, 0, 3, 14, 22, 19, 9, 6, 17, 28, 34, 31, 12, 8, 21, 40, 44, 38, 26];
