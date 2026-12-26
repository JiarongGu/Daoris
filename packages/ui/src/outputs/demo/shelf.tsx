// 不靠会话的清单：交出来的几件先露出自己的开头，代码、改动、资料和做过的事一样一行。
// 每一件都真的点得开，读的时候能前后翻，回来还在原处。“还在写”那一段很长，隔几秒有一件被重写，指着它的时候行不挪动。内容是编的，不写文件。
import { useEffect, useState, type ReactNode } from "react";
import { PreviewFrame } from "../../artifacts/index.ts";
import { CodeView, DiffView, diffText } from "../../developer/index.ts";
import { Markdown } from "../../documents/index.ts";
import { Segmented } from "../../forms/index.ts";
import { ZoomPane } from "../../media/index.ts";
import { createShelfMemory, leadingPeeks, ReadingHead, Shelf, ShelfSplit, type ShelfActList, type ShelfItem, type ShelfMemory, type ShelfPeek } from "../index.ts";
import { cover, edits, page, recordLines, report, statsLines } from "./data.ts";

const opened = Date.now(), ago = (minutes: number) => opened - minutes * 60_000;
const answer = "全年的借阅核对好了。\n\n- 八月最忙，借出 143 次\n- 晚还的多数只晚一两天\n\n原来那份合计少算了 9 次，报告里已经改过来。", thanks = "# 给读者的信\n\n谢谢你把书按时还回来，也谢谢在还书条上写感想的人。\n\n明年每个月留一晚，只读诗。\n";
const nameOf = (path: string) => path.split("/").at(-1)!, folderOf = (path: string) => path.split("/").slice(0, -1).join("/");
/** 真接上时要去读文件，这里等一等再给。 */
const later = (path: string, peek: ShelfPeek | undefined): ShelfItem["peek"] => ({ key: path, load: async () => { await new Promise((done) => setTimeout(done, 500)); return peek; } });

type Work = { path: string; at: number; changed?: string; lines?: readonly [number, number]; /** 哪几轮写过，新的在前。 */ turns?: readonly number[]; peek?: ShelfItem["peek"]; body: ReactNode };
const code = ({ path, after }: { path: string; after: string }) => <CodeView path={path} value={after} />;
const works: readonly Work[] = [
  { path: "交付/全年借阅.md", at: ago(3), changed: "新文件", peek: { type: "markdown", text: report(true) }, body: <Markdown text={report(true)} /> },
  { path: edits.month.path, at: ago(6), changed: "有更改", lines: [9, 4], turns: [3, 1], body: code(edits.month) },
  { path: "交付/封面.svg", at: ago(8), changed: "新文件", peek: later("封面", { type: "image", src: cover }), body: <ZoomPane src={cover} alt="十二个月的借阅画成一排书脊" variant="plain" /> },
  { path: "交付/借阅记录-2025.csv", at: ago(12), peek: later("记录", { type: "table", rows: recordLines.slice(0, 8).map((line) => line.split(",")) }), body: <CodeView path="借阅记录-2025.csv" value={recordLines.join("\n")} /> },
  { path: "活动照片/一起读书的下午，靠窗的那一排座位.jpg", at: ago(15), peek: later("照片", undefined), body: <p>这张照片没能读出来，可以在文件夹里打开原图。</p> },
  { path: "交付/年度回顾.html", at: ago(20), changed: "有更改", lines: [31, 12], turns: [3, 2, 1], peek: later("网页", { type: "page", html: page }), body: <PreviewFrame html={page} title="年度回顾的网页" /> },
  { path: "交付/给读者的信.md", at: ago(24), peek: { type: "markdown", text: thanks }, body: <Markdown text={thanks} /> },
  { path: "寄出/给读者的信.md", at: ago(25), changed: "有更改", lines: [2, 2], body: <Markdown text={thanks} /> },
  { path: edits.total.path, at: ago(26), changed: "有更改", lines: [3, 1], body: code(edits.total) },
];
const others: readonly { path: string; lines?: readonly [number, number] }[] = [{ path: edits.css.path, lines: [7, 2] }, { path: edits.html.path }];
const months = ["一月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "十二月"];
/** 很多同名的：每年每月一份，得靠文件夹分清。 */
const ledgers = [2021, 2022, 2023, 2024, 2025, 2026].flatMap((year) => months.map((month) => `登记/${year}/${month}/借阅明细和逾期情况.csv`));
/** 几处交回来的，话的开头一样，文件的名字也一样。 */
const backs = [
  { id: "back/gate", name: "核对集合时间", from: "湖畔 / 筹备 · 核对集合时间", says: "已核对，见附件。\n\n集合改到周日 06:40，桥的北侧。", files: ["核对.md"] },
  { id: "back/boat", name: "核对渡船班次", from: "湖畔 / 筹备 · 核对渡船班次", says: "已核对，见附件。\n\n首班 07:10，末班 17:30，周日加开一班。", files: ["核对.md"] },
  { id: "back/star", name: "星光的安排", from: "星光 / 筹备", says: "周六 19:25，在银河门碰头。", files: ["通知.md", "备用/通知.md", "核对.md", "名单.csv", "路线.md"] },
];
/** 照片读不到，会退回一行，所以多留一张。 */
const peeks = 5;
const inOrder = [...leadingPeeks(works, peeks).cards, ...leadingPeeks(works, peeks).rows].map(({ path }) => path);
const changed = [...works.filter((one) => one.changed).map(({ path }) => path), ...others.map(({ path }) => path)];

type Open = { path: string; change?: boolean };
type Scene = "many" | "back" | "words" | "long";

function Body({ path, change }: Open) {
  const edit = Object.values(edits).find((one) => one.path === path);
  if (path === "answer") return <Markdown text={answer} />;
  if (path === "steps") return <CodeView path="统计.log" value={statsLines.slice(-6).join("\n").replace(/\u001b\[\d+m/g, "")} />;
  const back = backs.find(({ id }) => path === id);
  if (back) return <Markdown text={back.says} />;
  if (change) return edit ? <DiffView file={diffText(edit.before, edit.after, { path })} /> : <p>整个文件都是新写的，直接打开它来读。</p>;
  return works.find((one) => one.path === path)?.body ?? (edit ? code(edit) : <Markdown text={report(true)} />);
}

export function ShelfDemo({ onSay }: { onSay: (words: string) => void }) {
  const [scene, setScene] = useState<Scene>("many"), [open, setOpen] = useState<Open>();
  const [memories] = useState<Record<Scene, ShelfMemory>>(() => ({ many: createShelfMemory(), back: createShelfMemory(), words: createShelfMemory(), long: createShelfMemory() }));
  const [ledger, write] = useState<readonly { path: string; at: number }[]>();
  useEffect(() => {
    if (scene !== "long") return;
    // 先等一等才取到，之后隔几秒重写一件，写好的到最前面。
    const first = setTimeout(() => write((had) => had ?? ledgers.map((path, i) => ({ path, at: ago(60 + i) }))), 900);
    const again = setInterval(() => write((had) => had && [{ path: had[had.length - 1]!.path, at: Date.now() }, ...had.slice(0, -1)]), 4000);
    return () => { clearTimeout(first); clearInterval(again); };
  }, [scene]);
  const place = (path: string, turns: readonly number[] = []): ShelfActList => [
    turns.length > 1 ? { id: "source", icon: "chat", label: "它在哪几轮里出现过", pinned: true, entries: turns.map((turn) => ({ id: String(turn), label: `第 ${turn} 轮`, onSelect: () => onSay(`回到第 ${turn} 轮`) })) }
      : { id: "source", icon: "chat", label: "回到对话里的位置", pinned: true, run: () => onSay(`回到提到 ${nameOf(path)} 的那句话`) },
    { id: "path", icon: "link", label: "复制路径", run: async () => { await new Promise((done) => setTimeout(done, 300)); return "已复制路径"; } },
    { id: "lost", icon: "folderOpen", label: "在文件夹中显示", run: () => { throw new Error("这个文件夹已经移走了"); } },
  ];
  const file = ({ path, at, changed, lines, turns, peek }: Pick<Work, "path" | "changed" | "lines" | "turns" | "peek"> & { at?: number }): ShelfItem => ({
    id: path, name: nameOf(path), title: path, place: folderOf(path), description: turns && `写过 ${turns.length} 次`, at, peek, actions: place(path, turns), onOpen: () => setOpen({ path }),
    mark: changed !== undefined && { label: changed, title: `查看 ${nameOf(path)} 的更改`, added: lines?.[0], removed: lines?.[1], onOpen: () => setOpen({ path, change: true }) },
  });
  const handedBack: ShelfItem = { id: "answer", icon: "chat", name: "交回的结果", at: ago(2), onOpen: () => setOpen({ path: "answer" }) };
  const steps = { id: "steps", title: "各步操作的返回", folded: true, items: [{ id: "steps", icon: "terminal" as const, name: "重新统计", description: "核对了 12 个月，没有重复的记录", at: ago(27), onOpen: () => setOpen({ path: "steps" }) }] };
  const list = <>
    <Segmented<Scene> size="sm" aria-label="交回了什么" value={scene} onChange={(next) => { setScene(next); setOpen(undefined); }} options={[{ value: "many", label: "交了很多" }, { value: "back", label: "几处交回" }, { value: "words", label: "只有一段话" }, { value: "long", label: "还在写" }]} />
    <Shelf key={scene} label="这次的结果" current={open?.path} waiting={scene === "long" && !ledger} groups={scene === "long" ? [
      { id: "files", title: "文件", items: ledger?.map(({ path, at }) => ({ id: path, name: nameOf(path), title: path, place: folderOf(path), at, actions: place(path), onOpen: () => setOpen({ path }) })) ?? [] },
    ] : scene === "back" ? [
      { id: "parts", title: "分出去的几件", peeks: 0, items: backs.flatMap(({ id, name, from, says, files }, n): ShelfItem[] => [
        { id, icon: "chat", name, from, says, at: ago(30 + n * 5), actions: place(name), onOpen: () => setOpen({ path: id }) },
        ...files.map((path) => ({ id: `${id}/${path}`, name: nameOf(path), place: folderOf(path), title: `${from} · ${path}`, from, under: true, note: "1.8 KB", actions: place(path), onOpen: () => setOpen({ path: `${id}/${path}` }) }))]) },
    ] : scene === "words" ? [
      { id: "answer", items: [{ ...handedBack, description: "第 1 轮", peek: { type: "markdown", text: answer, breaks: true } }] }, steps,
    ] : [
      { id: "answer", items: [{ ...handedBack, description: "全年的借阅核对好了。" }] },
      { id: "files", title: "文件", peeks, stat: { added: 45, removed: 19 }, items: works.map(file), actions: [{ id: "browse", icon: "folderOpen", label: "浏览文件夹", pinned: true, run: () => onSay("打开文件夹") }] },
      { id: "others", title: "文件夹里的其他更改", stat: { added: 7, removed: 2 }, items: others.map(({ path, lines }) => ({ ...file({ path }), mark: lines ? { label: "有更改", title: "", added: lines[0], removed: lines[1] } : { label: "新文件", title: "" }, onOpen: () => setOpen({ path, change: true }) })) },
      { id: "handed", title: "交给它的文件", items: [{ id: "old", name: "旧的登记本.pdf", description: "4.2 MB", note: "第 2 版", at: ago(90), onOpen: () => onSay("打开旧的登记本") }] },
      steps,
    ]} />
  </>;
  const run = open?.change ? changed : scene === "long" ? ledger?.map(({ path }) => path) ?? [] : scene === "back" ? backs.flatMap(({ id, files }) => [id, ...files.map((path) => `${id}/${path}`)]) : inOrder, at = open ? run.indexOf(open.path) : -1;
  const back = backs.find(({ id }) => open?.path.startsWith(id)), name = !open ? "结果" : open.path === back?.id ? back.name : open.path === "answer" ? "交回的结果" : open.path === "steps" ? "重新统计" : nameOf(open.path), kept = !open || ["answer", "steps"].includes(open.path);
  return (
    <ShelfSplit memory={memories[scene]} list={list} reading={open && `${open.change ? "change" : "file"}/${open.path}`} label={name}>
      {open && <>
        <ReadingHead name={name} title={kept ? name : open.path} description={back ? back.from : kept ? undefined : folderOf(open.path)} back={{ label: "回到结果", onBack: () => setOpen(undefined) }} {...(kept ? { icon: open.path === "steps" ? "terminal" : "chat" } as const : {})}
          steps={at >= 0 && { at: at + 1, total: run.length, onStep: (by) => setOpen({ path: run[at + by]!, change: open.change }) }}
          actions={kept ? [] : [open.change ? { id: "file", icon: "file", label: "打开文件", pinned: true, run: () => setOpen({ path: open.path }) }
            : changed.includes(open.path) && { id: "change", icon: "diff", label: "查看更改", pinned: true, run: () => setOpen({ path: open.path, change: true }) }, ...place(open.path, works.find((one) => one.path === open.path)?.turns)]} />
        <Body {...open} />
      </>}
    </ShelfSplit>
  );
}
