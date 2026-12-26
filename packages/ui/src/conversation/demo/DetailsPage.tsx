import { useState } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { RailRow, RailRows, RailSection } from "../../context/rail/Rail.tsx";
import { ConversationDetails, ConversationDetailsButton, MinimizedPanels, type ConversationChanges, type ConversationCorner, type ConversationEnvironment, type ConversationPanel, type ConversationWork } from "../index.ts";

const minute = 60_000;
const place: ConversationEnvironment = {
  name: "书房的主机", icon: "monitor", facts: [
    { id: "folder", label: "文件夹", value: "D:/花房/春季活动", copy: "D:/花房/春季活动" },
    { id: "who", label: "谁在做", value: "青山", openable: true },
    { id: "access", label: "怎样授权", value: "改文件前先问" },
  ],
};
const changes: ConversationChanges = {
  since: "和开始时比", files: [
    { path: "页面/报名表.tsx", added: 48, removed: 12 }, { path: "页面/场次.tsx", kind: "created", added: 96 }, { path: "旧稿/报名表.md", kind: "deleted", removed: 40 },
    { path: "资料/海报.png", note: "第 3 版" }, { path: "页面/样式.css", added: 9, removed: 3 }, { path: "说明/怎样报名.md", kind: "moved" }, { path: "页面/提醒.tsx", kind: "created", added: 31 },
  ],
  checks: [{ id: "types", label: "类型", state: "done" }, { id: "tests", label: "测试", state: "failed", description: "2 条没过" }, { id: "review", label: "复核", state: "queued" }],
};
const works = (): ConversationWork[] => [
  { id: "server", kind: "program", title: "预览服务", phase: "running", now: "已经打开 5173 端口", startedAt: Date.now() - 42 * minute },
  { id: "pictures", kind: "command", title: "压缩照片", phase: "running", progress: { done: 18, total: 40 }, startedAt: Date.now() - 3 * minute },
  { id: "mail", kind: "watch", title: "等场地回信", phase: "failed", error: "信箱没有回应，已经停下", startedAt: Date.now() - 90 * minute, endedAt: Date.now() - 20 * minute },
  { id: "old", kind: "agent", title: "整理去年的名单", phase: "done", startedAt: Date.now() - 80 * minute, endedAt: Date.now() - 60 * minute },
  { id: "older", kind: "command", title: "检查链接", phase: "stopped", startedAt: Date.now() - 70 * minute, endedAt: Date.now() - 66 * minute },
];
const small: ConversationPanel[] = [
  { id: "log", title: "预览服务", icon: "terminal", state: "running", description: "就绪，用时 412 毫秒", preview: <pre style={{ margin: 0, fontSize: "var(--du-text-2xs)" }}>{"就绪，用时 412 毫秒\n打开 http://localhost:5173"}</pre> },
  { id: "page", title: "报名页", icon: "globe", preview: <div style={{ height: 64, background: "var(--du-accent-soft)" }} /> },
];

export function DetailsPage({ onSay }: { onSay: (text: string) => void }) {
  const [work, setWork] = useState(works), [panels, setPanels] = useState(small), [open, setOpen] = useState(true), [corner, setCorner] = useState<ConversationCorner>("bottom-right");
  const act = {
    onFact: (id: string) => onSay("看 " + id), onOpenChange: (path: string) => onSay("打开 " + path), onReviewChanges: () => onSay("逐处查看"), onOpenCheck: (id: string) => onSay("看检查 " + id), onOpenWork: (id: string) => onSay("看 " + id),
    onStopWork: (id: string) => setWork(now => now.map(one => one.id === id ? { ...one, phase: "stopped", endedAt: Date.now() } : one)), onRestartWork: (id: string) => setWork(now => now.map(one => one.id === id ? { ...one, phase: "running", error: undefined, startedAt: Date.now(), endedAt: undefined } : one)),
    onDismissWork: (id: string) => setWork(now => now.filter(one => one.id !== id)),
    panels, onRestorePanel: (id: string) => onSay("放大 " + id), onClosePanel: (id: string) => setPanels(now => now.filter(one => one.id !== id)),
  };
  const beside = { width: 320, height: 720, borderRadius: "var(--du-radius-lg)", boxShadow: "inset 0 0 0 1px var(--du-line)", overflow: "hidden" } as const;
  return <div style={{ display: "flex", flexWrap: "wrap", alignItems: "flex-start", gap: "var(--du-space-6)" }}>
    <div style={beside}><ConversationDetails environment={place} changes={changes} work={work} onClose={() => setOpen(false)} {...act}>
      <RailSection id="notes" title="宿主自己的一组"><RailRows><RailRow icon="text" label="给下一位的话" detail="两条" onOpen={() => onSay("看留言")} /></RailRows></RailSection>
    </ConversationDetails></div>
    <div style={beside}><ConversationDetails environment={{ ...place, state: "lost", error: "那台电脑没有回应，可能睡着了。" }} changes={{ files: [] }} onReconnect={() => new Promise(done => setTimeout(done, 900))} /></div>
    <div style={beside}><ConversationDetails onClose={() => undefined} /></div>
    <div style={{ display: "grid", gap: "var(--du-space-3)", width: 320 }}>
      <span style={{ display: "flex", gap: "var(--du-space-2)" }}>
        <ConversationDetailsButton environment={place} changes={changes} work={work} open={open} onToggle={() => setOpen(!open)} />
        <ConversationDetailsButton changes={changes} open={false} onToggle={() => undefined} />
        <ConversationDetailsButton open={false} onToggle={() => undefined} />
        <IconButton size="sm" icon="refresh" label="重来" onClick={() => { setWork(works()); setPanels(small); }} />
      </span>
      <div style={{ ...beside, position: "relative", height: 360 }}><MinimizedPanels floating panels={panels} corner={corner} onCornerChange={setCorner} onRestore={act.onRestorePanel} onClose={act.onClosePanel} /></div>
    </div>
  </div>;
}
