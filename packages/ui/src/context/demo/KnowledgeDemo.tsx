import { useState } from "react";
import { KnowledgeLibrary } from "../knowledge/KnowledgeLibrary.tsx";
import { KnowledgeCapacity, KnowledgeDetail, KnowledgeNoteDialog, KnowledgeProbe } from "../knowledge/More.tsx";
import type { KnowledgeItem, KnowledgePassage } from "../knowledge/types.ts";
import { ago, day, knowledge, me } from "./data.ts";
import { Segments } from "../../foundation/Segments.tsx";
import { Piece, useStand } from "./Kit.tsx";

const passages: KnowledgePassage[] = [
  { id: "p1", itemId: "k3", title: "馆藏图片说明", locator: "NH-0412", text: "翠鸟悬停在水面上方约一米，头朝下，正准备入水。拍摄于湿地北岸，清晨六点二十分。", score: 0.87, taken: true },
  { id: "p2", itemId: "k1", title: "春季展览策划案.docx", locator: "第 7 页", text: "第二单元“湿地的早晨”以翠鸟捕鱼收尾，孩子可以在水族箱前找到同一种小鱼。", score: 0.74, taken: true },
  { id: "p3", itemId: "k7", title: "和印厂确认纸张", locator: "第 14 条消息", text: "翠鸟那页蓝色面积大，建议用涂布纸，否则颜色会发灰。", score: 0.41, taken: false },
];

export function KnowledgeDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [items, setItems] = useState(knowledge);
  const [opened, setOpened] = useState<string>();
  const [noting, setNoting] = useState(false);
  const [fill, setFill] = useState<"fits" | "near" | "search" | "full">("search");
  const change = (ids: string[], next: Partial<KnowledgeItem>) => setItems((old) => old.map((each) => (ids.includes(each.id) ? { ...each, ...next } : each)));
  const now = items.find((each) => each.id === opened);
  const used = { fits: 38_000, near: 92_000, search: 164_000, full: 520_000 }[fill];
  const capacity = <KnowledgeCapacity used={used} inlineLimit={100_000} storeLimit={500_000} groups={[{ id: "f", label: "文件", tokens: used * 0.36, hue: 3 }, { id: "d", label: "文件夹", tokens: used * 0.55, hue: 5 }, { id: "o", label: "其他", tokens: used * 0.09, hue: 7 }]} />;
  return (
    <>
      <Piece wide name={now ? "KnowledgeDetail" : "KnowledgeLibrary"} note={now ? "核对智能体实际读到了什么" : "把文件拖进来；悬停出现复选框，Shift 连选，Ctrl+A 全选"}>
        {now ? (
          <KnowledgeDetail item={now} onBack={() => setOpened(undefined)} onUseChange={async (use) => { await act(`onUseChange(${use})`, 200); change([now.id], { use }); }} onOpenSource={() => say("onOpenSource()")} onOpenUse={(origin) => say(`onOpenUse(${origin.title})`)}
            details={now.status === "failed" ? undefined : { passages: [{ id: "1", locator: "第 1 页", text: "春季展览以“早晨”为线索，从湿地走到山林，再回到城市的窗台。" }, { id: "2", locator: "第 3 页", text: "目标观众是六到十岁的孩子和陪同的大人。每个单元留一个可以动手找的问题。" }, { id: "3", locator: "第 7 页", text: "第二单元“湿地的早晨”以翠鸟捕鱼收尾，孩子可以在水族箱前找到同一种小鱼。" }, { id: "4", locator: "第 9 页", text: "展厅光线偏暗，手册字号不小于十二点。" }], usedIn: now.cited ? [{ id: "u1", kind: "conversation", title: "第二章开头怎么写才不像说明书", quote: "策划案里说这一单元以翠鸟收尾", at: ago(8) }, { id: "u2", kind: "task", title: "核对开放时间与票价", at: ago(day) }] : [] }}
            error={now.status === "failed" ? now.error ?? "" : undefined} onRetry={() => say("onRetry()")} />
        ) : (
          <KnowledgeLibrary items={stage === "ready" ? items : []} loading={status === "loading"} error={status === "error" ? "读取资料列表时断开了。" : undefined} onRetry={retry} onOpen={(item) => { say(`onOpen(${item.title})`); setOpened(item.id); }} onAddNote={() => setNoting(true)}
            sources={[{ id: "url", label: "网址", icon: "globe", hint: "定期检查有没有更新", onSelect: () => say("网址") }, { id: "drive", label: "共享盘", icon: "cloud", onSelect: () => say("共享盘") }]}
            onAddFiles={async (files) => { await act(`onAddFiles(${files.length} 个)`, 300); setItems((old) => [...files.map((file) => ({ id: crypto.randomUUID(), kind: "file" as const, title: file.name, source: "从电脑上传", bytes: file.size, status: "ready" as const, use: "search" as const, updatedAt: Date.now(), by: me })), ...old]); }}
            onUseChange={async (list, use) => { await act(`onUseChange(${list.length} 份, ${use})`, 200); change(list.map((each) => each.id), { use }); }}
            onRefresh={async (list) => { change(list.map((each) => each.id), { status: "syncing", progress: undefined, error: undefined }); await act(`onRefresh(${list.length} 份)`, 1500).catch((error: Error) => { change(list.map((each) => each.id), { status: "failed", error: error.message }); throw error; }); change(list.map((each) => each.id), { status: "ready", updatedAt: Date.now() }); }}
            onRemove={async (list) => { await act(`onRemove(${list.length} 份)`); setItems((old) => old.filter((each) => !list.includes(each))); }}>
            {stage === "ready" && capacity}
          </KnowledgeLibrary>
        )}
      </Piece>
      <Piece name="KnowledgeCapacity" note="放得下、快满、改为查找、存满">
        <div className="du-context-stack"><Segments label="占用" value={fill} onChange={setFill} options={[{ value: "fits", label: "放得下" }, { value: "near", label: "快满" }, { value: "search", label: "改为查找" }, { value: "full", label: "存满" }]} />{capacity}</div>
      </Piece>
      <Piece name="KnowledgeProbe" note="查“翠鸟”有结果，查别的词没有">
        <KnowledgeProbe examples={["翠鸟在哪里拍的", "停车场几点关门"]} onOpen={(each) => say(`onOpen(${each.title})`)} onAlways={(each) => act(`onAlways(${each.title})`, 300)} onSearch={async (query) => { await act(`onSearch(${query})`, 420); return query.includes("翠鸟") ? passages : []; }} />
      </Piece>
      {noting && <KnowledgeNoteDialog onClose={() => setNoting(false)} onSubmit={async (note) => { await act(`onSubmit(${note.title})`); setItems((old) => [{ id: crypto.randomUUID(), kind: "note", title: note.title, status: "ready", use: "always", tokens: note.text.length, updatedAt: Date.now(), by: me }, ...old]); }} />}
    </>
  );
}
