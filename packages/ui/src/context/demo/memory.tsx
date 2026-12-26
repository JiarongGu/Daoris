import { useRef, useState } from "react";
import type { Revision } from "../core/types.ts";
import { MemoryLibrary } from "../memory/library.tsx";
import { MemoryControls, MemoryImpact, MemoryImportDialog, MemorySummary, MethodTrials, SelfRuleReview, type ImpactedWork, type MemorySettings, type MethodTrial, type SelfRule } from "../memory/more.tsx";
import { MemoryNotice, MemoryReview, type MemorySuggestion } from "../memory/review.tsx";
import type { Memory } from "../memory/types.ts";
import { ago, checker, day, me, memories, scopes, writer } from "./data.ts";
import { Callout } from "../../foundation/feedback.tsx";
import { Piece, useStand } from "./kit.tsx";

const suggestions: MemorySuggestion[] = [
  { memory: { id: "n1", text: "成人票价写 45 元", kind: "fact", scope: scopes[1]!, trust: "observed", by: checker, origin: { id: "o1", kind: "web", title: "开放时间与票价公告", quote: "自三月一日起，成人票调整为 45 元，学生与六十岁以上半价。", at: ago(120) }, reason: "公告今天更新了" }, replaces: memories[2] },
  { memory: { id: "n2", text: "给家长看的说明另起一栏，不混在正文里", kind: "preference", scope: scopes[1]!, trust: "stated", by: writer, origin: { id: "o2", kind: "conversation", title: "第二章开头怎么写才不像说明书", quote: "这句是说给大人的，单独放一边。", at: ago(200) } } },
  { memory: { id: "n3", text: "所有对外文字都要先经过林知远同意", kind: "rule", scope: scopes[0]!, trust: "inferred", by: writer, origin: { id: "o3", kind: "task", title: "封底要不要放地图", at: ago(46) }, reason: "这次你要求先看一遍" }, conflict: { id: "x", text: "错别字和标点可以直接改，不用问", kind: "rule", scope: scopes[0]! } },
];

export function MemoryDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [list, setList] = useState<Memory[]>(memories);
  const [queue, setQueue] = useState(suggestions);
  const undo = useRef<{ queue: MemorySuggestion[]; list: Memory[] }>(undefined);
  const [settings, setSettings] = useState<MemorySettings>({ enabled: true, learn: true, review: true, history: true, share: true });
  const [importing, setImporting] = useState(false);
  const [works, setWorks] = useState<ImpactedWork[]>([
    { origin: { id: "w1", kind: "task", title: "冬季号第三章", by: writer, at: ago(40 * day) }, state: "unknown", used: "风过松枝" },
    { origin: { id: "w2", kind: "task", title: "冬季号封底", by: writer, at: ago(38 * day) }, state: "unknown", used: "风过松枝" },
    { origin: { id: "w3", kind: "task", title: "寒假活动海报", by: writer, at: ago(30 * day) }, state: "fine", note: "海报上没有落款" },
  ]);
  const [methods, setMethods] = useState<MethodTrial[]>([
    { id: "t1", title: "先让孩子试读，再定稿", text: "每章写完找两个孩子读一遍，记下在哪里停住。", stage: "trial", wins: 5, losses: 1, needed: 5, ready: true, against: "返工从平均 3 次降到 1 次", by: writer, scope: scopes[1], evidence: [{ id: "ev1", kind: "task", title: "第一章", note: "改了两处难词" }, { id: "ev2", kind: "task", title: "第二章", note: "放弃了时间线的写法" }] },
    { id: "t2", title: "校对不看写作过程", text: "校对只拿到成稿和资料，不看讨论。", stage: "trial", wins: 1, losses: 0, needed: 4, by: checker },
    { id: "t3", title: "图注由画图的人先写", text: "插画师交图时附一句说明。", stage: "retired", wins: 1, losses: 3 },
  ]);
  const [rules, setRules] = useState<SelfRule[]>([
    { id: "s1", text: "改动任何文字之前都先问一遍", by: writer, at: ago(14 * day), reason: "有一次改了标题，你说“先问我”。它把这句话用到了所有文字上。", effects: { asked: 27, slowed: 40 }, excessive: true, examples: [{ id: "x1", kind: "conversation", title: "封底要不要放地图", note: "问能不能把“的”改成“地”" }, { id: "x2", kind: "task", title: "核对开放时间与票价", note: "问能不能补一个句号" }] },
    { id: "s2", text: "数字没有来源就标“待核”", by: checker, at: ago(50 * day), effects: { blocked: 3 } },
  ]);
  const [noted, setNoted] = useState(true);
  const change = (id: string, next: Partial<Memory>) => setList((old) => old.map((each) => (each.id === id ? { ...each, ...next } : each)));
  const revise = (memory: Memory, revision: Omit<Revision, "id" | "at">): Revision[] => [{ ...revision, id: crypto.randomUUID(), at: Date.now() }, ...(memory.revisions ?? [])];
  return (
    <>
      <Piece wide name="MemoryReview" note="键盘 A 记住、E 修改、R 不要、Z 撤销；第三条是它推断过头的">
        <MemoryReview suggestions={stage === "empty" ? [] : queue} scopes={scopes} onOpenOrigin={(origin) => say(`onOpenOrigin(${origin.title})`)}
          onAnswer={async (item, answer) => {
            await act(`onAnswer(${answer.kind})`, 200);
            undo.current = { queue, list };
            setQueue((old) => old.filter((each) => each !== item));
            if (answer.kind === "accept") setList((old) => [{ ...item.memory, text: answer.text, scope: answer.scope, updatedAt: Date.now() }, ...old.map((each) => (each.id === item.replaces?.id ? { ...each, status: "superseded" as const, conflicts: undefined } : each))]);
          }}
          onAcceptAll={async (all) => { await act(`onAcceptAll(${all.length} 条)`); setList((old) => [...all.map((each) => ({ ...each.memory, updatedAt: Date.now() })), ...old]); setQueue([]); }}
          onUndo={async () => { await act("onUndo()", 150); if (undo.current) { setQueue(undo.current.queue); setList(undo.current.list); } }} />
      </Piece>
      <Piece wide name="MemoryLibrary" note="点一条展开来龙去脉和修订；撤回的收在最后，可以恢复">
        <MemoryLibrary memories={stage === "ready" ? list : []} scopes={scopes} loading={status === "loading"} error={status === "error" ? "记忆暂时读不到，已经带进对话的不受影响。" : undefined} onRetry={retry} onAdd={() => say("onAdd()")} notice={!settings.enabled && <Callout size="sm" tone="warning">记忆已关闭。这里的内容不会用到新的对话里。</Callout>}
          onCorrect={async (memory, next) => { await act(`onCorrect(${memory.id})`); change(memory.id, { text: next.text, updatedAt: Date.now(), status: "active", revisions: revise(memory, { text: next.text, action: "corrected", by: me, reason: next.reason || undefined }) }); }}
          onWithdraw={async (chosen, reason) => { await act(`onWithdraw(${chosen.length} 条)`); chosen.forEach((memory) => change(memory.id, { status: "withdrawn", updatedAt: Date.now(), revisions: revise(memory, { text: "", action: "withdrawn", by: me, reason: reason || undefined }) })); }}
          onRestore={async (memory, revision) => { await act(`onRestore(${memory.id})`); const text = revision?.text ?? memory.text; change(memory.id, { text, status: "active", updatedAt: Date.now(), revisions: revise(memory, { text, action: "restored", by: me }) }); }}
          onConfirm={async (memory) => { await act("onConfirm()", 200); change(memory.id, { status: "active", revisions: revise(memory, { text: memory.text, action: "confirmed", by: me }) }); }}
          onPin={async (memory, pinned) => { await act(`onPin(${pinned})`, 200); change(memory.id, { pinned }); }} onScopeChange={async (memory, scope) => { await act(`onScopeChange(${scope.kind})`, 200); change(memory.id, { scope, revisions: revise(memory, { text: memory.text, action: "moved", by: me }) }); }}
          onForget={async (memory) => { await act("onForget()"); setList((old) => old.filter((each) => each.id !== memory.id)); }} onOpenOrigin={(origin) => say(`onOpenOrigin(${origin.title})`)} onResolve={(memory) => say(`onResolve(${memory.id})`)}
          renderDetails={(memory) => memory.id === "m1" && <MemoryImpact works={works} onOpen={(work) => say(`onOpen(${work.origin.title})`)}
            onSkip={(work) => { setWorks((old) => old.map((each) => (each === work ? { ...each, state: "skipped" } : each))); }}
            onRecheck={async (chosen) => { const ids = chosen.map((each) => each.origin.id); const set = (state: ImpactedWork["state"], note?: string) => setWorks((old) => old.map((each) => (ids.includes(each.origin.id) ? { ...each, state, note } : each))); set("checking"); await act(`onRecheck(${ids.length} 项)`, 1400).catch((error: Error) => { set("unknown"); throw error; }); set("wrong", "落款还是“风过松枝”，已经开了一件修改的任务"); }} />} />
      </Piece>
      <Piece wide name="MemorySummary" note="直接说要改什么；失败时写好的话还在">
        <MemorySummary updatedAt={ago(3 * 60)} behind={2} loading={status === "loading"} error={status === "error" ? "概要没有读到。" : undefined} onRetry={retry} onAsk={(text) => act(`onAsk(${text})`, 900)} onRefresh={() => act("onRefresh()", 1200)} onOpenSection={(section) => say(`onOpenSection(${section.title})`)}
          sections={stage === "ready" ? [{ id: "1", title: "在做的事", text: "在自然馆负责春季展览。最要紧的是三月中旬付印的导览手册，同时在给新展柜定照明标准。", sources: 6 }, { id: "2", title: "怎么合作", text: "喜欢先听结论。改动要标出来。拿不准的地方希望一次问清楚，不要分几次来问。", sources: 9 }, { id: "3", title: "文字上的习惯", text: "写给孩子，句子短。先写能看见的，再写为什么。图注先写动作。", sources: 8 }] : []} />
      </Piece>
      <Piece name="SelfRuleReview" note="目的 9：智能体把一句话用过了头，能看见也能收回">
        <SelfRuleReview rules={stage === "empty" ? [] : rules} onOpen={(origin) => say(`onOpen(${origin.title})`)} onKeep={async (rule) => { await act("onKeep()", 200); setRules((old) => old.map((each) => (each.id === rule.id ? { ...each, kept: true } : each))); }} onNarrow={async (rule, text) => { await act("onNarrow()"); setRules((old) => old.map((each) => (each.id === rule.id ? { ...each, text, excessive: false, kept: true } : each))); }} onDrop={async (rule) => { await act("onDrop()"); setRules((old) => old.filter((each) => each.id !== rule.id)); }} />
      </Piece>
      <Piece name="MethodTrials" note="目的 5：证据够了才说可以推广">
        <MethodTrials methods={stage === "empty" ? [] : methods} onOpenEvidence={(origin) => say(`onOpenEvidence(${origin.title})`)} onAdopt={async (method) => { await act(`onAdopt(${method.title})`); setMethods((old) => old.map((each) => (each.id === method.id ? { ...each, stage: "adopted" } : each))); }} onRetire={async (method) => { await act(`onRetire(${method.title})`); setMethods((old) => old.map((each) => (each.id === method.id ? { ...each, stage: "retired" } : each))); }} />
      </Piece>
      <Piece name="MemoryControls" note="关掉总开关，其余跟着停，选择仍留着">
        <MemoryControls settings={settings} onChange={async (next) => { await act(`onChange(${JSON.stringify(next)})`, 200); setSettings((old) => ({ ...old, ...next })); }} onImport={() => setImporting(true)} onExport={() => act("onExport()")} onReset={async () => { await act("onReset()", 800); setList([]); }} locked={{ share: "由馆办公室统一打开" }} />
      </Piece>
      <Piece name="MemoryNotice" note="对话里的一行，不打断">
        <div className="du-context-stack du-context-stack-tight">
          {noted ? <MemoryNotice kind="saved" text="给家长看的说明另起一栏，不混在正文里" scope={scopes[1]} onView={() => say("onView()")} onUndo={async () => { await act("onUndo()", 300); setNoted(false); }} /> : <MemoryNotice kind="withdrawn" text="给家长看的说明另起一栏，不混在正文里" onUndo={() => setNoted(true)} />}
          <MemoryNotice kind="updated" text="成人票价写 45 元" onView={() => say("onView()")} />
        </div>
      </Piece>
      {importing && <MemoryImportDialog scopes={scopes} isKnown={(text) => list.some((each) => each.text === text)} onClose={() => setImporting(false)} onImport={async (texts, scope) => { await act(`onImport(${texts.length} 条)`, 700); setList((old) => [...texts.map((text) => ({ id: crypto.randomUUID(), text, kind: "fact" as const, scope, updatedAt: Date.now(), origin: { id: "import", kind: "import" as const, title: "从别的助手导入" } })), ...old]); }} />}
    </>
  );
}
