import { useEffect, useRef, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { ContextBudget, type BudgetPlan } from "../window/budget.tsx";
import { CompactionMark, CompactionPanel, type CompactionItem, type CompactionPhase } from "../window/compaction.tsx";
import { ContextFlow, HandoverPreview } from "../window/handover.tsx";
import { ContextInventory } from "../window/inventory.tsx";
import { usedTokens, type ContextUsage } from "../window/types.ts";
import { ContextMap } from "../window/usage.tsx";
import { builder, checker, contextParts, entries, usage, writer } from "./data.ts";
import { GaugeDemo } from "./gauge.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { Piece, useStand } from "./kit.tsx";

const scale = (factor: number): ContextUsage => ({ ...usage, shares: usage.shares.map((share) => (share.id === "messages" ? { ...share, tokens: Math.round(share.tokens * factor) } : share)) });
const levels = { normal: usage, tight: scale(1.5), full: scale(1.95), unknown: { ...usage, limit: undefined, reserved: undefined, compactAt: undefined, measured: "estimate" as const } };

export function WindowDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [level, setLevel] = useState<keyof typeof levels>("tight");
  const [list, setList] = useState(entries);
  const [plan, setPlan] = useState<BudgetPlan>({ instructions: 6000 });
  const [phase, setPhase] = useState<CompactionPhase>({ kind: "idle" });
  const [auto, setAuto] = useState({ enabled: true, at: 0.8 });
  const [items, setItems] = useState<CompactionItem[]>([
    { id: "a", label: "项目指令与固定的记忆", tokens: 4200, fate: "keep", locked: "一定保留" },
    { id: "b", label: "最近 6 轮对话", tokens: 18_400, fate: "keep", description: "正在改的第二章" },
    { id: "c", label: "更早的 32 轮对话", tokens: 53_000, summarized: 3800, fate: "summarize", description: "第一稿到第三稿的讨论" },
    { id: "d", label: "三次读取整份图片说明", tokens: 29_000, fate: "drop", description: "需要时可以再读" },
  ]);
  const timer = useRef<ReturnType<typeof setInterval>>(undefined);
  useEffect(() => () => clearInterval(timer.current), []);
  const run = async (focus: string) => {
    await act(`onStart(${focus || "没有特别要求"})`, 200);
    const steps = ["正在找出定下来的事", "正在归纳三稿之间的取舍", "正在核对名字和数字"];
    let at = 0;
    setPhase({ kind: "running", progress: 0, step: steps[0] });
    clearInterval(timer.current);
    timer.current = setInterval(() => {
      at += 1;
      if (at >= 24) {
        clearInterval(timer.current);
        setPhase({ kind: "review", summary: "定下来的\n· 第二章叫“湿地的早晨”，六页，每页留一个问题\n· 开头写雾，不写太阳；翠鸟放在最后一页\n· 每章最后一行写“风过白桦”\n\n放弃的\n· 用时间线串起来：孩子试读时跳着看，串不住\n\n还没定的\n· 封底要不要放地图，等林知远决定" });
      } else setPhase({ kind: "running", progress: at / 24, step: steps[Math.floor(at / 8)] });
    }, 130);
  };
  return (
    <>
      <GaugeDemo />
      <Piece name="ContextMap" note="点“对话”或“工具”看里面；右上切换方格">
        <div className="du-context-stack">
          <Segments label="占用" value={level} onChange={setLevel} options={[{ value: "normal", label: "充足" }, { value: "tight", label: "快满" }, { value: "full", label: "放不下" }, { value: "unknown", label: "不知道上限" }]} />
          <ContextMap usage={levels[level]} onOpenPart={(share, part) => say(`onOpenPart(${share}, ${part})`)} />
        </div>
      </Piece>
      <Piece name="ContextBudget" note="拖动就是指定，其余自动让位；拖过头会提示">
        <ContextBudget total={184_000} value={plan} onSave={async (next) => { await act(`onSave(${Object.keys(next).length} 项指定)`); setPlan(next); }}
          presets={[{ id: "long", label: "长对话", hint: "多留给来回讨论", plan: { knowledge: 30_000, messages: 130_000 } }, { id: "read", label: "读大量资料", hint: "多留给知识", plan: { knowledge: 110_000, messages: 50_000 } }]}
          shares={[{ id: "instructions", label: "指令", hue: 2, min: 1000, max: 20_000, needed: 2300 }, { id: "memory", label: "记忆", hue: 1, max: 20_000, needed: 1900 }, { id: "knowledge", label: "知识", hue: 3, needed: 52_000, description: "全文带上的，加上查找取用的" }, { id: "messages", label: "对话", hue: 7, min: 20_000, needed: 107_000 }]} />
      </Piece>
      <Piece wide name="ContextInventory" note="票价公告已过期，可以就地换新；任务和指令锁住，只能去源头改">
        <ContextInventory parts={contextParts} entries={stage === "ready" ? list : []} status={status} error="没能读到这个智能体的上下文。" onRetry={retry} onOpen={(origin) => say(`onOpen(${origin.title})`)}
          onPin={async (chosen, pinned) => { await act(`onPin(${chosen.length} 项, ${pinned})`, 200); setList((old) => old.map((each) => (chosen.some((one) => one.id === each.id) ? { ...each, pinned } : each))); }}
          onExclude={async (chosen, excluded) => { await act(`onExclude(${chosen.length} 项, ${excluded})`, 300); setList((old) => old.map((each) => (chosen.some((one) => one.id === each.id) ? { ...each, state: excluded ? "dropped" : "in" } : each))); }}
          onUpdate={async (entry) => { await act(`onUpdate(${entry.title})`); setList((old) => old.map((each) => (each.id === entry.id ? { ...each, stale: undefined } : each))); }}
          renderAfter={(part) => part.id === "said" && <div><Button size="sm" variant="ghost" icon="plus" onClick={() => say("补充一句")}>补充一句</Button></div>} />
      </Piece>
      <Piece name="CompactionPanel" note="开始之后可以停，要点可以改，完成后可以恢复">
        <CompactionPanel limit={200_000} items={stage === "empty" ? [] : items} phase={phase} auto={auto} onAutoChange={setAuto} onFateChange={(item, fate) => setItems((old) => old.map((each) => (each.id === item.id ? { ...each, fate } : each)))} onStart={run}
          onStop={() => { clearInterval(timer.current); setPhase({ kind: "idle" }); say("onStop()"); }} onApply={async () => { await act("onApply()"); setPhase({ kind: "done", before: 104_600, after: 26_400, at: Date.now() }); }} onUndo={async () => { await act("onUndo()"); setPhase({ kind: "idle" }); }} />
      </Piece>
      <Piece name="HandoverPreview" note="换一种交法，看接手的少了什么">
        <HandoverPreview targets={stage === "empty" ? [] : [{ ...builder, id: "b2", name: "苍耳", role: "文案，空闲" }, { ...checker, blocked: "正在独立校对这一章，不能看到写作过程" }]} defaultNote="第二章写到第五页。翠鸟那段放最后，别再试时间线的写法。" onCancel={() => say("onCancel()")} onHandOver={(next) => act(`onHandOver(${next.way}, ${next.target})`)}
          ways={[
            { id: "here", label: "在这个对话里接着做", description: "看得到之前所有的来回", icon: "chat", tokens: usedTokens(levels.normal), parts: [{ id: "1", label: "任务和后来的修改", state: "same" }, { id: "2", label: "对话全文", state: "same" }, { id: "3", label: "开始时的指令和记忆", state: "same", detail: "之后改过的不会更新" }, { id: "4", label: "留给它的话", state: "new" }, { id: "5", label: "昨天改正的票价", state: "lost" }] },
            { id: "fresh", label: "重新开始这件任务", description: "干净的上下文，用最新的指令", icon: "refresh", tokens: 9800, parts: [{ id: "1", label: "任务和后来的修改", state: "same" }, { id: "2", label: "指令和记忆", state: "latest" }, { id: "3", label: "已经写好的稿子", state: "same" }, { id: "4", label: "留给它的话", state: "new" }, { id: "5", label: "这次对话的来回", state: "lost", detail: "需要的话写进留言" }] },
          ]} />
      </Piece>
      <Piece name="ContextFlow" note="停在曲线上，或聚焦后按方向键">
        <ContextFlow limit={200_000} compactAt={160_000} onSelect={(point) => say(`onSelect(${point.id})`)}
          points={stage === "empty" ? [] : [24, 38, 61, 79, 96, 121, 143, 158, 34, 47, 66, 90, 104, 118, 131, 29, 41, 58].map((tokens, at) => ({ id: `第 ${at + 1} 轮`, tokens: tokens * 1000, ...(at === 8 ? { event: "compacted" as const, label: "自动整理，腾出 124k" } : at === 15 ? { event: "handed" as const, label: `交给${writer.name}` } : at === 3 ? { event: "added" as const, label: "加入图片说明" } : {}) }))} />
      </Piece>
      <Piece wide name="CompactionMark" note="放在对话中间的分界"><CompactionMark reason="auto" before={158_000} after={34_000} at={Date.now() - 5_400_000} kept={["项目指令", "最近 6 轮", "第二章现在的稿子"]} summary={"开头写雾，不写太阳；翠鸟放在最后一页。\n时间线的写法试过，孩子跳着看，放弃了。"} onUndo={() => act("onUndo()")} /></Piece>
    </>
  );
}
