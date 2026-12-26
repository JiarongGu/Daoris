/*
  两个会话的一段经过，全在本机演。没有智能体，没有命令真的运行，也不碰文件和网络。
  “工作中”按真实的快慢走一遍，“收尾”把同一段经过一口气放完。
*/
import { createElement, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { PreviewFrame } from "../../artifacts/index.ts";
import type { ActivityData, ConversationEntry, Quote, ToolCallData } from "../../conversation/index.ts";
import { TerminalBuffer } from "../../developer/index.ts";
import { joinOutputs, outputsFromConversation, type OutputContent, type OutputItem } from "../index.ts";
import { cook, cover, edits, lead, me, monthColumns, monthRows, number, page, quoteColumns, quoteRows, quoteTotal, recordLines, report, statsLines, total } from "./data.ts";

export type Session = "review" | "kitchen";
export type Mode = "working" | "wrapped";
export const sessions: readonly { id: Session; title: string; description: string }[] = [{ id: "review", title: "读书会年度回顾", description: "南巷读书会" }, { id: "kitchen", title: "厨房改造预算", description: "家里的事" }];

interface Scene { entries: readonly ConversationEntry[]; extras: readonly OutputItem[] }
type Scenes = Record<Session, Scene>;
type Step = readonly [at: number, run: (now: number) => void];

const minute = 60_000;
const place = (session: string, id: string) => `${session}\n${id}`;
const call = (id: string, kind: ToolCallData["kind"], target: string, more: Partial<ToolCallData> = {}): ToolCallData => ({ id, kind, target, state: "done", ...more });
const said = (id: string, at: number, text: string, from = lead, more: { state?: "streaming"; quote?: Quote } = {}): ConversationEntry => ({ id, kind: "message", at, message: { id, from, text, ...more } });
const work = (id: string, at: number, calls: ToolCallData[], from = lead): ConversationEntry => ({ id, kind: "work", at, work: { id, from, calls } });
const site: OutputContent = { type: "custom", render: () => createElement(PreviewFrame, { html: page, title: "年度回顾的网页" }) };

/** 命令的输出太长，对话里只带末尾一截，完整的在这个文件里。 */
const facts: Record<string, Partial<OutputItem>> = {
  [place("review", "stats")]: { title: "重新统计全年的借阅", place: "输出/统计-2025.log" },
  [place("review", "read")]: { place: "借阅记录-2025.csv", extent: { unit: "line", shown: 4, total: recordLines.length, part: "head" } },
  [place("review", "serve")]: { title: "本地预览", address: "http://localhost:4173" },
  [place("review", "compress")]: { title: "压缩活动照片", place: "输出/压缩照片.log" },
  [place("review", "check")]: { title: "核对报告里的数字" }, [place("review", "check-2")]: { title: "再核对一次" }, [place("review", "copy")]: { title: "把网页放进交付文件夹" }, [place("review", "clean")]: { title: "去掉重复的借阅记录" },
  [place("kitchen", "stats")]: { title: "逐项对照两份报价", place: "输出/对照.log" }, [place("kitchen", "compress")]: { title: "留意瓷砖降价" },
};
const behind = new Set(["serve", "compress"]);

const kitchen = (now: number): Scene => {
  const at = now - 42 * minute;
  return {
    entries: [
      said("ask", at, "两家的报价差在哪里？做张表给我，最好能看出为什么差。", me),
      work("work", at + 4000, [
        call("read-a", "read", "报价/南巷.txt", { startedAt: at + 4000, endedAt: at + 4600, output: { type: "text", path: "报价/南巷.txt", text: quoteRows.map((row) => `${row.part}  ${row.a}`).join("\n") } }),
        call("stats", "command", "node 对照.mjs", { startedAt: at + 6000, endedAt: at + 9100, exitCode: 0, output: { type: "terminal", text: `对照 ${quoteRows.length} 项\n${quoteRows.map((row) => `${row.part.padEnd(6, "　")}  ${row.gap > 0 ? "南巷贵" : "河沿贵"} ${Math.abs(row.gap)}`).join("\n")}\n南巷 ${quoteTotal("a")}  河沿 ${quoteTotal("b")}` } }),
        call("compress", "command", "node 看价格.mjs --每 60 分钟", { state: "running", startedAt: at + 12000 }),
      ], cook),
      said("answer", at + 22000, `两家合计只差 **${number(Math.abs(quoteTotal("a") - quoteTotal("b")))} 元**，但差的地方不一样。河沿的水电多估了 12 米，可以请他们重新量；南巷的台面更厚，所以橱柜贵一些。\n\n瓷砖这周可能降价，我在后台看着。`, cook),
    ],
    extras: [{ id: "report", session: "kitchen", turn: "ask", entry: "answer", kind: "sheet", title: "两家报价对照", state: "done", startedAt: at + 14000, endedAt: at + 20000, series: "报价", version: 1, note: `${quoteRows.length} 行`, size: 2100, place: "交付/报价对照.csv", content: { type: "table", columns: quoteColumns, rows: quoteRows } }],
  };
};

const before = (now: number): Scene => {
  const at = now - 26 * minute;
  return {
    entries: [
      said("ask-1", at, "先把去年的借阅记录理一理，按月汇总成一张表。", me),
      work("work-1", at + 3000, [
        call("read", "read", "借阅记录-2025.csv", { startedAt: at + 3000, endedAt: at + 3500, output: { type: "text", path: "借阅记录-2025.csv", text: recordLines.slice(0, 4).join("\n") } }),
        call("find", "search", "重复的记录", { startedAt: at + 4000, endedAt: at + 4400, output: { type: "matches", total: 23, matches: [{ path: "借阅记录-2025.csv", line: 208, text: "2025-03-02,草房子,豆子,10" }, { path: "借阅记录-2025.csv", line: 209, text: "2025-03-02,草房子,豆子,10" }, { path: "借阅记录-2025.csv", line: 771, text: "2025-08-11,小王子,一禾,14" }, { path: "借阅记录-2025.csv", line: 772, text: "2025-08-11,小王子,一禾,14" }] } }),
        call("clean", "command", "node 统计/去重.mjs 借阅记录-2025.csv", { startedAt: at + 6000, endedAt: at + 7400, exitCode: 0, output: { type: "terminal", text: `读入 ${number(total + 23)} 行\n去掉重复 23 行\n\u001b[32m✓\u001b[0m 剩下 ${number(total)} 行` } }),
      ]),
      said("answer-1", at + 15000, `理好了。去掉 23 行重复的，全年是 **${number(total)} 次**借阅，按月汇总在表里。`),
    ],
    extras: [{ id: "sheet", session: "review", turn: "ask-1", entry: "answer-1", kind: "sheet", title: "年度借阅汇总", state: "done", startedAt: at + 9000, endedAt: at + 12000, note: `${monthRows.length} 行`, size: 1480, place: "交付/年度借阅汇总.csv", content: { type: "table", columns: monthColumns, rows: monthRows } }],
  };
};

export function useStory(mode: Mode) {
  const [scenes, setScenes] = useState<Scenes>(() => ({ review: before(Date.now()), kitchen: kitchen(Date.now()) }));
  const [doing, setDoing] = useState<Partial<Record<Session, ActivityData>>>({});
  const buffers = useRef(new Map<string, TerminalBuffer>());
  const timers = useRef(new Map<string, ReturnType<typeof setTimeout>>());

  const change = useCallback((session: Session, how: (scene: Scene) => Scene) => setScenes((all) => ({ ...all, [session]: how(all[session]) })), []);
  const add = useCallback((session: Session, entry: ConversationEntry) => change(session, (scene) => ({ ...scene, entries: [...scene.entries, entry] })), [change]);
  const say = useCallback((session: Session, id: string, text: string, done: boolean) => change(session, (scene) => ({ ...scene, entries: scene.entries.map((entry) => {
    if (entry.id !== id || entry.kind !== "message") return entry;
    const { state: _, ...message } = entry.message;
    return { ...entry, message: { ...message, text, ...(done ? {} : { state: "streaming" as const }) } };
  }) })), [change]);
  const calls = useCallback((session: Session, how: (one: ToolCallData) => ToolCallData) => change(session, (scene) => ({ ...scene, entries: scene.entries.map((entry) => {
    if (entry.kind !== "work") return entry;
    const next = entry.work.calls.map(how);
    return next.every((one, at) => one === entry.work.calls[at]) ? entry : { ...entry, work: { ...entry.work, calls: next } };
  }) })), [change]);
  const patch = useCallback((session: Session, id: string, next: Partial<ToolCallData>) => calls(session, (one) => one.id === id ? { ...one, ...next } : one), [calls]);
  const begin = useCallback((session: Session, entry: string, one: ToolCallData) => change(session, (scene) => ({ ...scene, entries: scene.entries.map((was) => was.id === entry && was.kind === "work" ? { ...was, work: { ...was.work, calls: [...was.work.calls, one] } } : was) })), [change]);
  const put = useCallback((item: OutputItem) => change(item.session as Session, (scene) => ({ ...scene, extras: scene.extras.some((one) => one.id === item.id) ? scene.extras.map((one) => one.id === item.id ? item : one) : [...scene.extras, item] })), [change]);
  const pipe = useCallback((session: Session, id: string) => { const buffer = new TerminalBuffer({ limit: 400 }); buffers.current.set(place(session, id), buffer); return buffer; }, []);

  const stopTimer = useCallback((name: string) => { clearTimeout(timers.current.get(name)); timers.current.delete(name); }, []);
  /** 隔一会儿做一次，直到它说做完了。 */
  const keep = useCallback((name: string, every: number, work: (count: number) => boolean) => {
    let count = 0;
    const next = () => { if (work(count++)) timers.current.set(name, setTimeout(next, every)); else timers.current.delete(name); };
    timers.current.set(name, setTimeout(next, every));
  }, []);
  const perform = useCallback((name: string, steps: readonly Step[], fast: boolean) => {
    const line = [...steps].sort((a, b) => a[0] - b[0]);
    const start = Date.now() - (fast ? line.at(-1)![0] : 0);
    if (fast) { for (const [at, run] of line) run(start + at); return; }
    let next = 0;
    const go = () => {
      while (next < line.length && start + line[next]![0] <= Date.now()) { line[next]![1](start + line[next]![0]); next++; }
      if (next < line.length) timers.current.set(name, setTimeout(go, Math.max(0, start + line[next]![0] - Date.now()))); else timers.current.delete(name);
    };
    go();
  }, []);

  const watchPhotos = useCallback((from: number) => {
    const all = 64, buffer = buffers.current.get(place("review", "compress"))!;
    const one = (n: number) => { const size = 3.1 + n * 7 % 23 / 10; buffer.writeLine(`活动照片/${String(n).padStart(3, "0")}.jpg  ${size.toFixed(1)} MB → ${Math.round(size * 96)} KB`); };
    for (let n = 1; n <= from; n++) one(n);
    const finish = (now: number) => {
      buffer.writeLine(`\u001b[32m✓\u001b[0m ${all} 张都压好了`);
      patch("review", "compress", { state: "done", endedAt: now, exitCode: 0 });
      put({ id: "photos", background: true, session: "review", turn: "ask-2", entry: "work-3", kind: "file", title: "活动照片（压缩后）.zip", state: "done", startedAt: now - 800, endedAt: now, note: `${all} 张`, size: 23_400_000, place: "交付/活动照片.zip" });
    };
    if (from >= all) { finish(Date.now()); return; }
    keep("review\ncompress", 700, (count) => { one(from + count + 1); if (from + count + 1 < all) return true; finish(Date.now()); return false; });
  }, [keep, patch, put]);

  const main = useCallback((fast: boolean): Step[] => {
    const s: Session = "review", steps: Step[] = [];
    const now = (text: string) => (at: number) => setDoing((all) => ({ ...all, [s]: { id: "turn", who: lead, state: "running", now: text, startedAt: all[s]?.startedAt ?? at } }));
    const at = (ms: number, ...runs: ((now: number) => void)[]) => { for (const run of runs) steps.push([ms, run]); };
    const type = (ms: number, id: string, text: string, pieces: number, every: number) => {
      at(ms, (t) => add(s, said(id, t, "", lead, { state: "streaming" })));
      for (let n = 1; n <= pieces; n++) at(ms + n * every, () => say(s, id, text.slice(0, Math.ceil(text.length * n / pieces)), n === pieces));
    };
    const report2 = (state: "running" | "done", version: number, text: string, from: number, end?: number): OutputItem => ({ id: `report-${version}`, session: s, turn: "ask-2", entry: version === 1 ? "work-4" : "work-5", kind: "report", title: "年度回顾", series: "年度回顾", version, state, startedAt: from, ...(end ? { endedAt: end, size: 5200 + version * 40 } : {}), place: "交付/年度回顾.md", content: { type: "markdown", text } });

    at(0, (t) => add(s, said("ask-2", t, "做成一份年度回顾：一篇报告、一张封面，再加一个能在本地打开的网页。活动照片太大，顺手压一下。", me)), now("在看去年的写法"));
    type(500, "say-1", "先看去年怎么写的，再把全年的借阅重新算一遍，免得数字对不上。", 6, 90);
    at(1300, (t) => add(s, work("work-2", t, [call("last", "read", "2024/年度回顾.md", { state: "running", startedAt: t })])));
    at(2000, (t) => patch(s, "last", { state: "done", endedAt: t, output: { type: "text", path: "2024/年度回顾.md", language: "markdown", text: "# 这一年，我们借了 1,058 次书\n\n读书会的第五年。" } }));
    at(2300, (t) => { pipe(s, "stats"); add(s, work("work-3", t, [call("stats", "command", "node 统计/全年.mjs --年 2025 --逐条", { state: "running", startedAt: t })])); }, now("在统计全年的借阅"));
    const chunks = 84, size = Math.ceil(statsLines.length / chunks);
    for (let n = 0; n < chunks; n++) at(2600 + n * 95, () => buffers.current.get(place(s, "stats"))!.write(`${statsLines.slice(n * size, (n + 1) * size).join("\n")}\n`));
    at(3200, (t) => { const buffer = pipe(s, "serve"); buffer.writeLine("正在打开 页面/"); begin(s, "work-3", call("serve", "command", "node 预览.mjs 页面", { state: "running", startedAt: t })); });
    at(4000, () => { buffers.current.get(place(s, "serve"))!.writeLine("本地预览已打开  http://localhost:4173"); keep("review\nserve", 5200, (n) => { buffers.current.get(place(s, "serve"))?.writeLine(["GET /  200  4 毫秒", "GET /样式.css  200  1 毫秒", "页面有改动，已重新载入"][n % 3]!); return true; }); });
    at(4600, (t) => { pipe(s, "compress").writeLine("找到 64 张照片"); begin(s, "work-3", call("compress", "command", "node 压缩照片.mjs 活动照片 --宽 1600", { state: "running", startedAt: t })); watchPhotos(fast ? 64 : 0); });
    at(10800, (t) => patch(s, "stats", { state: "done", endedAt: t, exitCode: 0, output: { type: "terminal", text: statsLines.slice(-12).join("\n"), omitted: statsLines.length - 12 } }));
    type(11100, "say-2", `数字核对过了：全年 ${number(total)} 次借阅，八月最忙。现在写报告，封面同时在画。`, 6, 90);
    at(11400, (t) => put({ id: "cover", session: s, turn: "ask-2", entry: "work-4", kind: "image", title: "封面", state: "running", startedAt: t, now: "正在把十二个月画成书脊" }));
    at(14200, (t) => put({ id: "cover", session: s, turn: "ask-2", entry: "work-4", kind: "image", title: "封面", state: "done", startedAt: t - 2800, endedAt: t, note: "960 × 600", size: 8300, place: "交付/封面.svg", content: { type: "image", src: cover, alt: "十二个月的借阅量画成书架上高低不同的书脊", width: 960, height: 600 } }));
    at(11900, now("在写报告和网页"));
    const files = [edits.html, edits.css, edits.month], ids = ["edit-1", "edit-2", "edit-3"];
    at(12000, (t) => add(s, work("work-4", t, [])));
    files.forEach(({ path, before, after }, n) => {
      at(12300 + n * 1500, (t) => begin(s, "work-4", call(ids[n]!, n ? "edit" : "create", path, { state: "running", startedAt: t })));
      at(13400 + n * 1500, (t) => patch(s, ids[n]!, { state: "done", endedAt: t, output: { type: "diff", path, ...(n ? { before } : {}), after } }));
    });
    const first = report(false), parts = 40;
    for (let n = 0; n <= parts; n++) at(12100 + n * 165, (t) => put(report2(n < parts ? "running" : "done", 1, first.slice(0, Math.ceil(first.length * n / parts)), t - n * 165, n < parts ? undefined : t)));
    at(19000, (t) => { pipe(s, "check").writeLine("读 交付/年度回顾.md"); begin(s, "work-4", call("check", "command", "node 统计/核对.mjs 交付/年度回顾.md", { state: "running", startedAt: t })); }, now("在核对报告里的数字"));
    at(20000, () => buffers.current.get(place(s, "check"))!.write("\u001b[32m✓\u001b[0m 四个季度的借出相加\n\u001b[32m✓\u001b[0m 晚还和新书\n"));
    at(21000, (t) => { buffers.current.get(place(s, "check"))!.write(`\u001b[31m✗\u001b[0m 全年合计：报告写 ${number(total - 9)}，汇总表是 ${number(total)}\n  统计/报告.mjs:4\n`); patch(s, "check", { state: "failed", endedAt: t, exitCode: 1, error: `全年合计对不上：报告写 ${number(total - 9)}，汇总表是 ${number(total)}`, output: { type: "terminal", text: `✗ 全年合计：报告写 ${number(total - 9)}，汇总表是 ${number(total)}\n  统计/报告.mjs:4` } }); });
    type(21400, "say-3", "合计写死成了旧数。改成从每月的数加出来，再出一版。", 5, 90);
    at(22100, (t) => add(s, work("work-5", t, [call("edit-4", "edit", edits.total.path, { state: "running", startedAt: t })])), now("在改合计的算法"));
    at(23000, (t) => patch(s, "edit-4", { state: "done", endedAt: t, output: { type: "diff", ...edits.total } }));
    at(23100, (t) => put(report2("running", 2, first.slice(0, 260), t)));
    at(24600, (t) => put({ ...report2("done", 2, report(true), t - 1500, t), note: "改正了合计" }));
    at(24900, (t) => { pipe(s, "check-2").writeLine("读 交付/年度回顾.md"); begin(s, "work-5", call("check-2", "command", "node 统计/核对.mjs 交付/年度回顾.md", { state: "running", startedAt: t })); });
    at(26100, (t) => { buffers.current.get(place(s, "check-2"))!.writeLine("\u001b[32m✓\u001b[0m 18 处数字都对得上"); patch(s, "check-2", { state: "done", endedAt: t, exitCode: 0, output: { type: "terminal", text: "✓ 18 处数字都对得上" } }); });
    at(26400, (t) => begin(s, "work-5", call("copy", "command", "cp -r 页面 交付/网页", { state: "running", startedAt: t })), now("在整理交付的文件"));
    at(26800, (t) => { patch(s, "copy", { state: "done", endedAt: t, exitCode: 0, output: { type: "terminal", text: "" } }); put({ id: "page", session: s, turn: "ask-2", entry: "work-5", kind: "page", title: "年度回顾的网页", state: "done", startedAt: t - 100, endedAt: t, note: "能离线打开", size: 4100, place: "交付/网页/index.html", thumbnail: cover, content: site }); });
    type(27200, "answer-2", `年度回顾做好了，都在下面。\n\n- **报告**按去年的结构写，合计改正过一次，第 2 版是对的\n- **封面**上每一本书的高矮，就是那个月借出的多少\n- **网页**可以离线打开，按一下书脊能看那个月\n\n照片还在后台压，好了会自己出现在这里。预览也还开着，看完可以停掉。`, 12, 110);
    at(28800, (t) => { add(s, { id: "turn-2", kind: "turn", at: t, turn: { id: "turn-2", from: lead, state: "done", startedAt: t - 28800, endedAt: t } }); setDoing((all) => ({ ...all, [s]: undefined })); });
    return steps;
  }, [add, begin, keep, patch, pipe, put, say, watchPhotos]);

  useEffect(() => {
    const own = timers.current, now = Date.now();
    buffers.current.clear();
    setDoing({});
    setScenes({ review: before(now), kitchen: kitchen(now) });
    const prices = pipe("kitchen", "compress");
    prices.writeLine("留意 3 款瓷砖，比报价低就说一声");
    keep("kitchen\ncompress", 3000, (n) => { prices.writeLine(`第 ${n + 1} 次  米白 ${38 + n % 3} 元  灰绿 ${42 - n % 2} 元  深蓝 45 元`); return true; });
    perform("review", main(mode === "wrapped"), mode === "wrapped");
    return () => { for (const timer of own.values()) clearTimeout(timer); own.clear(); };
  }, [mode, main, keep, perform, pipe]);

  /** 停下正在做的这一轮。后台的不受影响。 */
  const halt = useCallback((session: Session) => {
    stopTimer(session);
    const now = Date.now(), going = (state: string) => state === "running" || state === "queued";
    calls(session, (one) => going(one.state) && !behind.has(one.id) ? { ...one, state: "stopped", endedAt: now, error: "你让它停下了" } : one);
    change(session, (scene) => ({
      extras: scene.extras.map((item) => going(item.state) ? { ...item, state: "stopped", endedAt: now, error: "你让它停下了" } : item),
      entries: [...scene.entries.map((entry) => entry.kind === "message" && entry.message.state === "streaming" ? { ...entry, message: { ...entry.message, state: "stopped" as const } } : entry), { id: `turn-${now}`, kind: "turn", at: now, turn: { id: `turn-${now}`, state: "stopped", endedAt: now } }],
    }));
    setDoing((all) => ({ ...all, [session]: undefined }));
  }, [calls, change, stopTimer]);

  const stop = useCallback(async (item: OutputItem) => {
    const session = item.session as Session;
    if (!item.background) return halt(session);
    await new Promise((done) => setTimeout(done, 350));
    stopTimer(`${session}\n${item.id}`);
    patch(session, item.id, { state: "stopped", endedAt: Date.now(), error: "你停下了它" });
  }, [halt, patch, stopTimer]);

  const retry = useCallback(async (item: OutputItem) => {
    const session = item.session as Session;
    const buffer = pipe(session, item.id);
    patch(session, item.id, { state: "running", startedAt: Date.now(), endedAt: undefined, exitCode: undefined, error: undefined, output: undefined });
    buffer.writeLine("重新开始");
    timers.current.set(`${session}\n${item.id}`, setTimeout(() => {
      buffer.writeLine("\u001b[32m✓\u001b[0m 这次都对得上");
      patch(session, item.id, { state: "done", endedAt: Date.now(), exitCode: 0, output: { type: "terminal", text: "✓ 这次都对得上" } });
    }, 1800));
  }, [patch, pipe]);

  /** 人接着说一句：再出一版，旧的一版还在。 */
  const send = useCallback((session: Session, text: string, quote?: Quote) => {
    const id = `ask-${Date.now()}`, own = session === "review", who = own ? lead : cook, name = own ? "年度回顾" : "报价", step = `work-${id}`, run = `run-${id}`;
    const latest = scenes[session].extras.findLast((item) => item.series === name), version = (latest?.version ?? 0) + 1;
    perform(session, [
      [0, (t) => { add(session, said(id, t, text, me, quote ? { quote } : {})); setDoing((all) => ({ ...all, [session]: { id: "turn", who, state: "running", now: `在改《${latest?.title ?? name}》`, startedAt: t } })); }],
      [600, (t) => { pipe(session, run); add(session, work(step, t, [call(run, "command", `node 改一版.mjs ${name}`, { state: "running", startedAt: t })], who)); }],
      ...Array.from({ length: 8 }, (_, n): Step => [900 + n * 260, () => buffers.current.get(place(session, run))!.writeLine(`第 ${n + 1} 段  ${n === 7 ? "按你说的改了" : "没有变化"}`)]),
      [3200, (t) => {
        patch(session, run, { state: "done", endedAt: t, exitCode: 0, output: { type: "terminal", text: "8 段，改了 1 段" } });
        put({ ...latest!, id: `made-${id}`, turn: id, entry: step, version, note: "按你说的改过", startedAt: t - 600, endedAt: t, ...(own ? { content: { type: "markdown", text: report(true, text) } } : {}) });
      }],
      [3500, (t) => { add(session, said(`answer-${id}`, t, `改好了，这是第 ${version} 版。前面几版都留着，随时可以换回去看。`, who)); setDoing((all) => ({ ...all, [session]: undefined })); }],
    ], false);
  }, [scenes, add, patch, perform, pipe, put]);

  // 终端和好懂的名字接在这里；函数不变，没动过的产出就还是同一个对象。
  const [adjust] = useState(() => (item: OutputItem): OutputItem => {
    const key = place(item.session, item.id), buffer = buffers.current.get(key);
    return { ...item, ...facts[key], ...(buffer ? { content: { type: "terminal", buffer } } : {}) };
  });
  const review = useMemo(() => outputsFromConversation("review", scenes.review.entries, { adjust, background: (one) => behind.has(one.id) }), [scenes.review.entries, adjust]);
  const home = useMemo(() => outputsFromConversation("kitchen", scenes.kitchen.entries, { adjust, background: (one) => behind.has(one.id) }), [scenes.kitchen.entries, adjust]);
  const items = useMemo(() => joinOutputs(review.items, scenes.review.extras, home.items, scenes.kitchen.extras), [review, home, scenes]);
  const turns = useMemo(() => [...home.turns, ...review.turns], [review, home]);
  return { scenes, items, turns, doing, stop, retry, send, halt };
}
