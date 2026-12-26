import { useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { GuidanceComposer, type GuidanceReach } from "../instructions/GuidanceComposer.tsx";
import { InstructionEditor } from "../instructions/InstructionEditor.tsx";
import { InstructionStack } from "../instructions/InstructionStack.tsx";
import { RevisionHistory } from "../parts/History.tsx";
import type { Revision } from "../core/types.ts";
import { ago, day, instructionText, layers, me, su, writer } from "./data.ts";
import { Segments } from "../../foundation/Segments.tsx";
import { Piece, useStand } from "./Kit.tsx";

const reaches: GuidanceReach[] = [
  { id: "agent", label: "这个智能体", description: "只对松萝，只管这一次", icon: "chat" },
  { id: "task", label: "这件任务的所有人", description: "现在在做的和以后接手的都会看到", icon: "people", action: "改任务" },
  { id: "project", label: "这个项目", description: "以后每次对话都会带上", icon: "folder", needsReason: true, effect: "新开始的工作立即使用。正在写第二章的松萝用的还是开始时的内容，需要的话请再单独告诉它。" },
  { id: "role", label: "这个角色", description: "以后做文案的都会照做，校对看不到", icon: "agent", needsReason: true, effect: "只有文案会看到。独立校对不受影响，仍然按自己的判断来读。" },
];

export function InstructionsDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [saved, setSaved] = useState({ text: instructionText, at: ago(6 * day), by: me });
  const [incoming, setIncoming] = useState<{ text: string; by: typeof su; at: number }>();
  const [stack, setStack] = useState(layers);
  const [mode, setMode] = useState<"add" | "correct">("add");
  const [history, setHistory] = useState<Revision[]>([
    { id: "r3", text: instructionText, action: "corrected", at: ago(6 * day), by: me, reason: "试读时有孩子问学名是什么" },
    { id: "r2", text: instructionText.replace("物种第一次出现时写中文名，括号里写学名。", "物种只写中文名。"), action: "corrected", at: ago(28 * day), by: su, reason: "口吻统一" },
    { id: "r1", text: "读者是第一次来的家庭。\n\n句子短一点。\n开放时间和票价以公告为准。", action: "created", at: ago(90 * day), by: me },
  ]);
  const text = stage === "ready" ? saved.text : "";
  return (
    <>
      <Piece wide name="InstructionEditor" note="Ctrl+S 保存。先改几个字，再按“模拟同事保存”，会先给你看差别">
        <div className="du-context-stack">
          <div className="du-context-actions"><Button size="sm" onClick={() => setIncoming({ text: `${saved.text}\n每页最多三个数字。`, by: su, at: Date.now() })}>模拟同事保存</Button></div>
          <InstructionEditor key={stage} countTokens={(one) => Math.round(one.length * 1.2)} value={text} loading={status === "loading"} error={status === "error" ? "没有读到这份指令，先别急着重写。" : undefined} onRetry={retry} savedAt={saved.at} savedBy={saved.by} limit={400} incoming={incoming} onTakeIncoming={() => { if (incoming) setSaved({ text: incoming.text, at: incoming.at, by: incoming.by }); setIncoming(undefined); say("onTakeIncoming()"); }}
            onSave={async (next) => { await act("onSave()"); setSaved({ text: next, at: Date.now(), by: me }); setHistory((old) => [{ id: crypto.randomUUID(), text: next, action: "corrected", at: Date.now(), by: me }, ...old]); setIncoming(undefined); }}
            issues={text.includes("不用“我们”") ? [{ id: "i1", tone: "warning", message: "“语气参考.md”里有三处用了“我们”，和这一条不一致。", quote: "不用“我们”" }, { id: "i2", message: "官网公告已经在知识里并设成总是带上，这一条可以省去。", quote: "一律以官网公告为准" }] : []}
            templates={[{ id: "t1", label: "写给孩子的文字", hint: "句长、用词和提问", text: "每段不超过三句。\n遇到难词，马上用一句话解释。" }, { id: "t2", label: "引用与核对", hint: "来源、数字和专名", text: "数字和专名写出来源，查不到就标“待核”。" }]} />
        </div>
      </Piece>
      <Piece wide name="InstructionStack" note="点标题展开；切到“合起来看”检查最终生效的内容">
        <InstructionStack layers={stage === "ready" ? stack : []} loading={status === "loading"} error={status === "error" ? "读取指令时断开了。" : undefined} onRetry={retry} onEdit={(layer) => say(`onEdit(${layer.title})`)} onAdd={() => say("onAdd()")} onToggle={async (layer, enabled) => { await act(`onToggle(${layer.title}, ${enabled})`, 200); setStack((old) => old.map((each) => (each.id === layer.id ? { ...each, enabled } : each))); }} />
      </Piece>
      <Piece name="GuidanceComposer" note="说一句话，选它管到哪里。长期记住的需要原因">
        <div className="du-context-stack">
          <Segments label="方式" value={mode} onChange={setMode} options={[{ value: "add", label: "补充" }, { value: "correct", label: "改正" }]} />
          <GuidanceComposer key={mode} reaches={reaches} defaultReach={mode === "correct" ? "project" : "agent"} replaces={mode === "correct" ? { text: "手册的成人票价写 40 元", by: writer, at: ago(9 * day) } : undefined} similar={mode === "add" ? [{ id: "m4", text: "图注先写动作，再写名字" }] : []} onUseSimilar={(id) => { say(`onUseSimilar(${id})`); setMode("correct"); }}
            onSubmit={(draft) => act(`onSubmit(${draft.reach}, ${draft.text.slice(0, 12)})`)} onCancel={() => say("onCancel()")} />
        </div>
      </Piece>
      <Piece name="RevisionHistory" note="指令、记忆和决定共用；对比按字标出">
        <RevisionHistory revisions={stage === "empty" ? [] : history} onRestore={async (revision) => { await act(`onRestore(${revision.id})`); setHistory((old) => [{ ...revision, id: crypto.randomUUID(), action: "restored", at: Date.now(), by: me, reason: undefined }, ...old]); setSaved({ text: revision.text, at: Date.now(), by: me }); }} />
      </Piece>
    </>
  );
}
