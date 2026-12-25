// 一页看全各种处境：空着、等着、没取到、没成、取不到了、截短了。每一格都能真的按。
import { useCallback, useRef, useState } from "react";
import { OutputExcerpt, OutputLayout, OutputsProvider, type OutputItem, type OutputPiece } from "../index.ts";
import { page, recordLines, statsLines } from "./data.ts";

const opened = Date.now(), ago = (seconds: number) => opened - seconds * 1000;
const base = { session: "states", turn: "all", kind: "command" as const };
const lines = (from: number, count: number) => statsLines.slice(from, from + count).join("\n");

const first: readonly OutputItem[] = [
  { ...base, id: "cut", title: "输出很长，只给了末尾", state: "done", place: "输出/统计-2025.log", startedAt: ago(320), endedAt: ago(311), exitCode: 0, content: { type: "terminal", text: lines(statsLines.length - 40, 40) }, extent: { unit: "line", shown: 40, total: statsLines.length, part: "tail" } },
  { ...base, id: "unknown", title: "还不知道一共多少", state: "done", startedAt: ago(290), endedAt: ago(281), exitCode: 0, content: { type: "terminal", text: lines(2, 24) }, extent: { unit: "line", shown: 24, part: "head", dropped: true } },
  { ...base, id: "table", kind: "sheet", title: "借阅记录", state: "done", note: "先给 60 行", place: "借阅记录-2025.csv", startedAt: ago(280), endedAt: ago(275), content: { type: "table", columns: [{ key: "day", title: "日期", width: 120 }, { key: "book", title: "书名" }, { key: "reader", title: "借给", width: 84 }, { key: "days", title: "天数", align: "end", width: 76 }], rows: rowsOf(1, 60) }, extent: { unit: "row", shown: 60, total: recordLines.length - 1 } },
  { ...base, id: "silent", title: "做完了，没有输出", state: "done", command: "cp -r 页面 交付/网页", startedAt: ago(242), endedAt: ago(241.6), exitCode: 0, content: { type: "terminal", text: "" } },
  { ...base, id: "waiting", title: "刚开始，还没有输出", state: "running", now: "正在连上存照片的硬盘", startedAt: ago(8) },
  { ...base, id: "slow", kind: "document", title: "打开时慢慢取", state: "done", startedAt: ago(200), endedAt: ago(190) },
  { ...base, id: "unreachable", kind: "document", title: "内容没有取到", state: "done", startedAt: ago(180), endedAt: ago(172) },
  { ...base, id: "failed", title: "没有做成", state: "failed", startedAt: ago(160), endedAt: ago(157), exitCode: 1, problem: "找不到字体文件「思源宋体」，没有生成封面", content: { type: "terminal", text: "读 封面.svg\n\u001b[31m✗\u001b[0m 找不到字体文件「思源宋体」" } },
  { ...base, id: "gone", kind: "image", title: "旧的封面草稿", state: "gone", startedAt: ago(9000), endedAt: ago(8990), problem: "三天前清理临时文件时一起删掉了" },
  { ...base, id: "queued", title: "排着队", state: "queued" },
  { ...base, id: "stopped", title: "做到一半停下了", state: "stopped", problem: "你在第 9 张时停下了它", startedAt: ago(120), endedAt: ago(110), content: { type: "terminal", text: Array.from({ length: 9 }, (_, n) => `活动照片/00${n + 1}.jpg  压好了`).join("\n") } },
  { ...base, id: "opaque", kind: "file", title: "活动照片.zip", state: "done", size: 23_400_000, startedAt: ago(90), endedAt: ago(60) },
];

function rowsOf(from: number, count: number) {
  return recordLines.slice(from, from + count).map((line) => { const [day = "", book = "", reader = "", days = ""] = line.split(","); return { day, book, reader, days: Number(days) }; });
}
const wait = (ms: number, signal: AbortSignal) => new Promise<void>((done, fail) => { const timer = setTimeout(done, ms); signal.addEventListener("abort", () => { clearTimeout(timer); fail(new Error("已经不需要了")); }); });

export function States({ onSay }: { onSay: (words: string) => void }) {
  const [items, setItems] = useState(first);
  const tried = useRef(0);
  const load = useCallback(async (item: OutputItem, { part, signal }: { part: "preview" | "whole"; signal: AbortSignal }): Promise<OutputPiece | undefined> => {
    if (part === "whole") {
      await wait(900, signal);
      if (item.id === "table") return { content: { type: "table", columns: item.content?.type === "table" ? item.content.columns : [], rows: rowsOf(1, recordLines.length) } };
      if (item.id === "cut") return { content: { type: "terminal", text: statsLines.join("\n") } };
      return undefined;
    }
    await wait(item.id === "slow" ? 2600 : 700, signal);
    if (item.id === "unreachable" && !tried.current++) throw new Error("放文件的硬盘没有接上。接好后再试一次。");
    if (item.id === "opaque" || item.id === "waiting") return undefined;
    return { content: { type: "markdown", text: item.id === "slow" ? "## 慢慢取来的\n\n内容不大，只是放得远。取的时候别的都能照常看。" : "## 这次取到了\n\n硬盘接好了，内容就在这里。" } };
  }, []);
  const retry = async (item: OutputItem) => {
    const put = (next: Partial<OutputItem>) => setItems((all) => all.map((one) => one.id === item.id ? { ...one, ...next } : one));
    put({ state: "running", startedAt: Date.now(), endedAt: undefined, problem: undefined, exitCode: undefined, content: undefined, now: "正在重新做" });
    await new Promise((done) => setTimeout(done, 1500));
    put({ state: "done", endedAt: Date.now(), now: undefined, content: item.id === "gone" ? { type: "code", path: "封面.html", text: page.slice(0, 420) } : { type: "terminal", text: "\u001b[32m✓\u001b[0m 这次做成了" } });
  };
  return (
    <OutputsProvider session="states" items={items} onLoad={load} onRetry={retry} onStop={(item) => setItems((all) => all.map((one) => one.id === item.id ? { ...one, state: "stopped", endedAt: Date.now(), problem: "你停下了它" } : one))}
      onSave={(item) => onSay(`取回「${item.title}」，示例不写文件`)} onOpenPlace={(item) => onSay(`打开 ${item.place}`)}>
      <OutputLayout defaultWidth={480}>
        <div className="du-outputs-demo-states">{items.map((item) => <OutputExcerpt key={item.id} item={item} lines={7} />)}</div>
      </OutputLayout>
    </OutputsProvider>
  );
}
