/* 其余几页：开始、选择、附件、排队与送达、语音、建议。每个状态都摆出来看。 */
import { useState, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { AttachmentTray } from "../attach/AttachmentTray.tsx";
import { ContextBreakdown, ContextMeter } from "../attach/ContextMeter.tsx";
import { QuoteStrip } from "../attach/QuoteStrip.tsx";
import { PromptComposer } from "../composer/PromptComposer.tsx";
import { SendButton, StopButton } from "../composer/SendControl.tsx";
import { emptyDraft } from "../core/draft.ts";
import { DraftView } from "../editor/DraftView.tsx";
import { AccountList, AccountPicker } from "../pickers/AccountPicker.tsx";
import { BudgetPicker } from "../pickers/BudgetPicker.tsx";
import { EffortPicker } from "../pickers/EffortPicker.tsx";
import { ModelCatalogue } from "../pickers/ModelCatalogue.tsx";
import { ModelPicker, RunPicker } from "../pickers/ModelPicker.tsx";
import { PermissionPicker } from "../pickers/PermissionPicker.tsx";
import { PlacePicker } from "../pickers/PlacePicker.tsx";
import { fitRun } from "../pickers/run.ts";
import { RunReadout } from "../pickers/RunReadout.tsx";
import { RunRoster } from "../pickers/RunRoster.tsx";
import { RunSwitch } from "../pickers/RunSwitch.tsx";
import { DeliveryReceipt, DeliveryTrail } from "../queue/DeliveryReceipt.tsx";
import { ComposerNotice } from "../queue/Notice.tsx";
import { PromptQueue } from "../queue/PromptQueue.tsx";
import { PermissionRequest, QuestionRequest } from "../request/RequestDock.tsx";
import { RequestList } from "../request/RequestList.tsx";
import { PromptHistory } from "../suggest/History.tsx";
import { PromptLibrary } from "../suggest/Library.tsx";
import { ShortcutSheet } from "../suggest/ShortcutSheet.tsx";
import { FollowUps, StarterPrompts } from "../suggest/Starters.tsx";
import { IntentSwitch, TaskFields } from "../suggest/TaskFields.tsx";
import type { BudgetValue, Delivery, PlaceOption, PromptDraft, PromptQuote, QueuedPrompt, RunChoice, VoiceState } from "../types.ts";
import { DictationPanel } from "../voice/Dictation.tsx";
import { quietVoice } from "../voice/state.ts";
import { VoiceCall } from "../voice/VoiceCall.tsx";
import * as sample from "./data.ts";
import { Segments } from "../../foundation/segments.tsx";
import { useLocalVoice } from "./useLocalVoice.ts";

export function Panel({ title, note, children, wide }: { title: string; note?: string; children: ReactNode; wide?: boolean }) {
  return <section className="du-prompt-demo-panel" data-wide={wide || undefined}><h3>{title}</h3>{note && <p>{note}</p>}<div>{children}</div></section>;
}

const roles: PlaceOption[] = [{ id: "writer", name: "主笔", detail: "负责动手" }, { id: "reader", name: "审阅", detail: "只看不改" }];

export function Beginning() {
  const [intent, setIntent] = useState("chat");
  const [draft, setDraft] = useState<PromptDraft>(emptyDraft);
  const [sent, setSent] = useState("");
  const [folder, setFolder] = useState<string | null>("book"), [branch, setBranch] = useState<string | null>("main"), [where, setWhere] = useState<string | null>("copy");
  const [branches, setBranches] = useState(sample.branches);
  const [role, setRole] = useState<string | null>("writer"), [due, setDue] = useState<string | null>(null), [begin, setBegin] = useState("now");
  const [run, setRun] = useState<RunChoice>({ model: "yuan-m", effort: "medium" });
  const task = intent === "task";
  return (
    <div className="du-prompt-demo-home">
      <h2>今天想做什么？</h2>
      <PromptComposer variant="hero" draft={draft} onDraftChange={setDraft} onFiles={files => setSent(`收到 ${files.length} 个文件（示例不保存）`)}
        placeholder={task ? "写清楚要做成什么样，做到什么算完成" : "问点什么，或者交代一件事"} sources={sample.sourcesWith({ onClear: () => setDraft(emptyDraft), onCompact: () => undefined })}
        onSubmit={({ text }) => { setSent(`${task ? begin === "now" ? "任务已开始" : "任务已登记" : "已发送"}：${text}`); }}
        run={{ models: sample.models, value: run, onChange: setRun, efforts: sample.efforts }} start={<IntentSwitch label="用途" value={intent} onChange={setIntent} options={[{ value: "chat", label: "对话", icon: "chat" }, { value: "task", label: "任务", icon: "checklist" }]} />}
        head={task ? <TaskFields label="任务设置" fields={[
          { id: "role", label: "交给", icon: "agent", options: roles, value: role, onChange: setRole },
          { id: "begin", label: "何时开始", icon: "play", options: [{ id: "now", name: "马上开始" }, { id: "later", name: "只登记", detail: "放进任务列表，等人来领" }], value: begin, onChange: setBegin },
          { id: "due", label: "截止", icon: "calendar", value: due, empty: "没有截止", width: 230, panel: close => <div className="du-prompt-panel-section du-prompt-demo-dates">{["今天", "明天", "周五", "没有截止"].map(day => <Button key={day} size="sm" onClick={() => { setDue(day === "没有截止" ? null : day); close(); }}>{day}</Button>)}</div> },
        ]} /> : undefined}
        foot={<PlacePicker folders={sample.folders} folder={folder} onFolder={setFolder} onOtherFolder={() => setSent("这里由应用打开文件夹选择")} branches={branches} branch={branch} onBranch={setBranch} onCreateBranch={name => { setBranches(all => [{ id: name, name, detail: "新建" }, ...all]); setBranch(name); }} wheres={sample.wheres} where={where} onWhere={setWhere} />} />
      {sent && <p role="status" className="du-prompt-demo-result">{sent}</p>}
      <StarterPrompts items={sample.starters} onPick={(_, next) => setDraft(typeof next === "string" ? [next] : next)} />
    </div>
  );
}

export function Choosing() {
  const [run, setRun] = useState<RunChoice>({ model: "yuan-l", effort: "max", account: "a1", tier: "standard" });
  const [many, setMany] = useState<RunChoice>({ model: "yuan-l", effort: "high" });
  const [budget, setBudget] = useState<BudgetValue>({ unit: "minutes", limit: 60 });
  const [permission, setPermission] = useState("edit");
  const [account, setAccount] = useState<string | null>("a2");
  const model = sample.models.find(item => item.id === run.model);
  const [now, setNow] = useState<RunChoice>({ model: "yuan-l", effort: "medium" }), [next, setNext] = useState<RunChoice>(), [listed, list] = useState(false);
  const of = (id: string) => sample.models.find(item => item.id === id), coming = next ?? now;
  return (
    <div className="du-prompt-demo-grid">
      <Panel title="合在一枚里" note="换到不支持当前强度的模型时，自动落到最近的一档；账号不属于它时回到自动。"><RunPicker models={sample.models} value={run} onChange={setRun} efforts={sample.efforts} tiers={sample.tiers} accounts={sample.accounts} onSignIn={() => undefined} /></Panel>
      <Panel title="几百个" note="左边按厂商看，上面直接搜。山海没有列出来的，可以照着写名字。"><RunPicker models={sample.manyModels} makers={sample.manyMakers} recent={["yuan-l", "tai-9"]} value={many} onChange={setMany} onName={name => setMany({ ...many, model: name })} efforts={sample.efforts} /></Panel>
      <Panel title="分开放">
        <ModelPicker models={sample.models} value={run.model} onChange={id => setRun(fitRun({ ...run, model: id }, sample.models, sample.efforts))} />
        <EffortPicker efforts={sample.efforts} value={run.effort} model={model} onChange={effort => setRun({ ...run, effort })} /><AccountPicker accounts={sample.accounts} value={account} onChange={setAccount} onSignIn={() => undefined} />
        <BudgetPicker units={sample.budgetUnits} value={budget} onChange={setBudget} used={budget?.unit === "minutes" ? 52 : undefined} /><PermissionPicker modes={sample.permissionModes} value={permission} onChange={setPermission} folds={false} />
      </Panel>
      <Panel title="对话进行中" note="两枚各换各的。选好以后等这一轮做完，等着时写将要用的那一个。">
        <RunSwitch label="模型和推理强度" name={of(now.model)?.name ?? now.model} next={next && { name: of(next.model)?.name ?? next.model }} open={listed} onOpen={() => list(true)}
          effort={{ efforts: sample.efforts, model: of(coming.model), value: coming.effort, now: now.effort, strayed: "上一条回答实际用的是低一档", note: "模型不变，从下一条回答起。", onChange: effort => setNext({ ...coming, effort }) }} />
        <ModelCatalogue open={listed} onOpenChange={list} models={sample.models} efforts={sample.efforts} value={now} wanted={next} note={choice => ({ text: choice.model === now.model ? "模型不变，从下一条回答起。" : "它要先读入前面的对话，这一轮做完就换上。" })} onChange={setNext} />
        <RunRoster label="三位的模型" onPick={() => list(true)} seats={sample.people.slice(0, 3).map((who, i) => ({ who, now: of(now.model)?.name ?? "", ...i === 1 ? { next: "高" } : {}, ...i === 2 ? { unavailable: "已经离开" } : {} }))}>三位的模型</RunRoster>
        {next && <><Button size="sm" onClick={() => { setNow(next); setNext(undefined); }}>这一轮做完了</Button><Button size="sm" variant="ghost" onClick={() => setNext(undefined)}>取消</Button></>}
      </Panel>
      <Panel title="边界"><ModelPicker models={sample.models} value="已下架的模型" onChange={() => undefined} /><ModelPicker models={[]} value={undefined} onChange={() => undefined} /><ModelPicker models={sample.models} value="yuan-l" onChange={() => undefined} disabled /><EffortPicker efforts={sample.efforts} value="high" model={sample.models[2]} onChange={() => undefined} /></Panel>
      <Panel title="想要的与实际的" note="没有报告的写未报告，不拿所选的顶替。">
        <RunReadout wanted={{ model: "yuan-l", effort: "high" }} ran={{ model: "yuan-l", effort: "high" }} models={sample.models} efforts={sample.efforts} /><RunReadout wanted={{ model: "yuan-l", effort: "max" }} ran={{ model: "yuan-m", effort: "high", reason: "额度用完，按你排的顺序换了下一个。" }} models={sample.models} efforts={sample.efforts} /><RunReadout wanted={{ model: "tai-9", effort: "high" }} ran={{}} models={sample.models} efforts={sample.efforts} />
      </Panel>
      <Panel title="账号与额度" note="每一段额度各自显示，不相加。"><div className="du-prompt-demo-inset"><AccountList accounts={sample.accounts} value={account} onChange={setAccount} onSignIn={() => new Promise(done => setTimeout(done, 900))} onRefresh={() => new Promise(done => setTimeout(done, 700))} onManage={() => undefined} /></div></Panel>
    </div>
  );
}

export function Carrying() {
  const [items, setItems] = useState(sample.attachmentStates);
  const [quotes, setQuotes] = useState<PromptQuote[]>([{ id: "q1", from: "青山", text: "这里的关闭要放在写入之后，否则偶尔会丢。", note: "照这个改" }, { id: "q2", text: "春季活动分成三场，每场不超过四十人，提前一周公布地点。" }]);
  const [use, setUse] = useState(sample.contextUse);
  const compact = () => { setUse({ ...use, compacting: true }); return new Promise<void>(done => setTimeout(() => { setUse({ ...sample.contextUse, used: 42_000, parts: [{ id: "sum", label: "摘要", tokens: 9_000 }, { id: "tools", label: "工具说明", tokens: 18_000 }, { id: "rules", label: "项目指令与记忆", tokens: 15_000 }] }); done(); }, 1400)); };
  return (
    <div className="du-prompt-demo-grid">
      <Panel wide title="附件的各种状态" note="左右键在卡片间走，Delete 移除。失败的点一下重试。"><AttachmentTray items={items} limit={20} onRemove={id => setItems(all => all.filter(item => item.id !== id))} onRetry={id => setItems(all => all.map(item => item.id === id ? { ...item, state: "loading" } : item))} onOpen={() => undefined} onUnpack={() => undefined} onClear={() => setItems([])} />{!items.length && <Button size="sm" onClick={() => setItems(sample.attachmentStates)}>放回示例</Button>}</Panel>
      <Panel title="引用"><QuoteStrip quotes={quotes} onGo={() => undefined} onRemove={id => setQuotes(all => all.filter(item => item.id !== id))} onNote={(id, note) => setQuotes(all => all.map(item => item.id === id ? { ...item, note } : item))} /></Panel>
      <Panel title="文字里的标记"><DraftView draft={["请 ", { id: "a", kind: "agent", label: "青山", text: "@青山" }, " 看看 ", { id: "b", kind: "file", label: "报名表.tsx", text: "@报名表.tsx" }, " 和 ", { id: "c", kind: "file", label: "旧规则.md", text: "@旧规则.md", missing: "文件已被移走" }, "，用 ", { id: "d", kind: "command", label: "审阅", text: "/审阅" }, " 走一遍"]} /></Panel>
      <Panel title="上下文用量"><div className="du-prompt-demo-inset du-prompt-panel-section"><ContextBreakdown use={use} onCompact={compact} /></div></Panel>
      <Panel title="小圆环"><ContextMeter use={{ limit: 200_000 }} /><ContextMeter use={{ used: 24_000, limit: 200_000 }} /><ContextMeter use={{ used: 172_000, limit: 200_000, compactsAt: 0.85 }} /><ContextMeter use={{ used: 199_000, limit: 200_000 }} /><ContextMeter use={{ used: 199_000, limit: 200_000, compacting: true }} /></Panel>
    </div>
  );
}

const at = Date.now();
const someone = (i: number) => sample.people[i]!;
const deliveries: { title: string; list: Delivery[] }[] = [
  { title: "一位，都走完了", list: [{ id: "d1", to: someone(0), stage: "accepted", at: { sent: at - 90_000, delivered: at - 89_000, read: at - 60_000, accepted: at - 58_000 }, reply: "收到，今天下午给你。" }] },
  { title: "几位，步子不一", list: [{ id: "d2", to: someone(0), stage: "read", at: { sent: at - 60_000, delivered: at - 59_000, read: at - 20_000 } }, { id: "d3", to: someone(1), stage: "delivered", at: { sent: at - 60_000, delivered: at - 58_000 } }] },
  { title: "停在半路", list: [{ id: "d4", to: someone(2), stage: "sent", at: { sent: at - 60_000 }, problem: "对方没有在运行" }] }, { title: "还没发出", list: [{ id: "d5", to: someone(1), stage: "none" }] },
];

function Asking() {
  const [left, setLeft] = useState(["permission", "question"]);
  const done = (id: string) => new Promise<void>(end => setTimeout(() => { setLeft(all => all.filter(item => item !== id)); end(); }, 600));
  const { permissionAsk: ask, questionAsk: questions } = sample, first = questions[0]!;
  const items = [
    { id: "permission", from: ask.from, title: `${ask.from.name}请你批准`, about: "报名系统", preview: ask.title, deadline: ask.deadline },
    { id: "question", from: first.from, title: `${first.from.name}问你`, about: "报名系统", preview: first.title, since: at - 26 * sample.minute },
  ].filter(item => left.includes(item.id));
  return left.length ? <RequestList items={items}>{({ id }) => id === "permission" ? <PermissionRequest permission={ask} overComposer={false} onAnswer={() => done(id)} /> : <QuestionRequest questions={questions} onSubmit={() => done(id)} />}</RequestList>
    : <Button size="sm" onClick={() => setLeft(["permission", "question"])}>放回示例</Button>;
}

export function Lining() {
  const [items, setItems] = useState<QueuedPrompt[]>([
    { id: "1", text: "顺便把错别字也改了", state: "steering" }, { id: "2", text: "改完以后跑一遍测试，把结果贴给我", state: "waiting", attachments: 2 }, { id: "3", text: "给小林写一段说明，解释为什么会丢备注", state: "waiting", to: someone(1) },
    { id: "4", text: "明早提醒我看结果", state: "waiting", due: at + 14 * sample.hour }, { id: "5", text: "把旧数据迁过来", state: "held", problem: "要先等上一条做完" }, { id: "6", text: "上传到云盘", state: "failed", problem: "云盘没有登录" },
  ]);
  const [paused, setPaused] = useState(false);
  const drop = (id: string) => setItems(all => all.filter(item => item.id !== id));
  return (
    <div className="du-prompt-demo-grid">
      <Panel wide title="排队" note="拖动左边的把手，或聚焦它按 Alt 加上下键。"><div className="du-prompt-demo-dock"><PromptQueue items={items} limit={6} paused={paused} onPausedChange={setPaused} onReorder={ids => setItems(all => ids.map(id => all.find(item => item.id === id)!))} onRemove={drop} onEdit={drop} onSendNow={drop} onSteer={id => setItems(all => all.map(item => item.id === id ? { ...item, state: "steering" } : item))} onRetry={id => new Promise<void>(done => setTimeout(() => { setItems(all => all.map(item => { if (item.id !== id) return item; const { problem: _, ...rest } = item; return { ...rest, state: "waiting" }; })); done(); }, 800))} /><div className="du-prompt-demo-ledge" /></div></Panel>
      <Panel wide title="几件事一起等着" note="答完一件，后面的一件自己展开。"><Asking /></Panel>
      <Panel title="送达情况" note="只画确认过的步骤。按开看每一位。">{deliveries.map(item => <div key={item.title} className="du-prompt-demo-line"><span>{item.title}</span><DeliveryReceipt deliveries={item.list} onRetry={() => new Promise(done => setTimeout(done, 700))} onNudge={() => undefined} onWithdraw={() => undefined} /></div>)}</Panel>
      <Panel title="展开的一位"><DeliveryTrail delivery={deliveries[2]!.list[0]!} onRetry={() => new Promise(done => setTimeout(done, 700))} onWithdraw={() => undefined} /></Panel>
      <Panel title="提醒"><div className="du-prompt-demo-dock"><ComposerNotice tone="accent" icon="sparkle" acts={<Button size="xs">看看</Button>} onDismiss={() => undefined}>这个对话可以转成任务继续</ComposerNotice><div className="du-prompt-demo-ledge" /></div></Panel>
      <Panel title="发送与停下"><SendButton label="发送" onPress={() => undefined} /><SendButton label="发送" blocked="先写点什么" onPress={() => undefined} /><SendButton label="正在发送" busy onPress={() => undefined} /><StopButton onPress={() => undefined} /><StopButton stopping onPress={() => undefined} /></Panel>
      <Panel wide title="小输入条与停用"><PromptComposer variant="compact" onSubmit={() => undefined} placeholder="回一句" shortcuts={false} /><PromptComposer variant="compact" activity="running" defaultDraft="写了字，停下和发送各是各的" onStop={() => undefined} onSubmit={() => undefined} shortcuts={false} /><PromptComposer disabled defaultDraft="这个对话已经归档，不能再说话" onSubmit={() => undefined} shortcuts={false} /></Panel>
    </div>
  );
}

const frozen = (change: Partial<VoiceState>): VoiceState => ({ ...quietVoice, ...change });

export function Speaking() {
  const voice = useLocalVoice();
  const [accepted, setAccepted] = useState("");
  const [kind, setKind] = useState<"dictation" | "call">("call");
  const [device, setDevice] = useState<string | null>("m1"), [tone, setTone] = useState<string | null>("v1");
  const idle = voice.state.phase === "off";
  return (
    <div className="du-prompt-demo-grid">
      <Panel wide title="走一遍" note="声音和文字都由定时器送出，不使用麦克风。">
        <div className="du-prompt-demo-controls"><Segments size="sm" label="种类" value={kind} onChange={id => { voice.reset(); setKind(id as "call"); }} options={[{ value: "call", label: "通话" }, { value: "dictation", label: "听写" }]} />
          <Button size="sm" onClick={kind === "call" ? voice.call : voice.dictate}>{idle ? "开始" : "从头再来"}</Button><Button size="sm" disabled={idle} onClick={() => voice.send({ type: "reconnect" })}>连接不稳</Button><Button size="sm" disabled={idle} onClick={() => voice.fail("network")}>断网</Button><Button size="sm" onClick={() => voice.fail("denied")}>没有权限</Button></div>
        {kind === "call" ? <VoiceCall state={voice.state} levels={voice.levels} name="墨言" onHangUp={voice.hangUp} onMutedChange={muted => voice.send({ type: "mute", muted })} onRestart={voice.call} onClose={voice.reset} onType={voice.hangUp} devices={[{ id: "m1", name: "内置麦克风" }, { id: "m2", name: "耳机" }]} device={device} onDevice={setDevice} voices={[{ id: "v1", name: "清朗" }, { id: "v2", name: "低缓" }]} voice={tone} onVoice={setTone} />
          : !idle && <div className="du-prompt-box"><DictationPanel state={voice.state} levels={voice.levels} autoFocus={false} onDiscard={voice.reset} onAccept={text => { setAccepted(text); voice.reset(); }} onPause={voice.pause} onResume={voice.resume} onRetry={voice.dictate} /></div>}
        {accepted && <p role="status" className="du-prompt-demo-result">采用了：{accepted}</p>}
      </Panel>
      <Panel title="听写的几种状态">{[frozen({ phase: "asking" }), frozen({ phase: "listening", spent: 4000 }), frozen({ phase: "paused", text: "把报名表的备注改成必填，", partial: "另外", spent: 12_400 }), frozen({ phase: "finishing", text: "把报名表的备注改成必填，", partial: "另外在提交", spent: 15_000 }), frozen({ phase: "failed", problem: "network", text: "说到一半的话还在", spent: 9_000 }), frozen({ phase: "failed", problem: "denied" })].map((state, i) => <div key={i} className="du-prompt-box"><DictationPanel state={state} autoFocus={false} onAccept={() => undefined} onDiscard={() => undefined} onPause={() => undefined} onResume={() => undefined} onRetry={() => undefined} /></div>)}</Panel>
      <Panel title="接在输入栏上的通话">{[frozen({ phase: "connecting" }), frozen({ phase: "speaking", spent: 74_000, captions: [{ id: "1", who: "agent", text: "可以先把室内的场地留着", done: false }] }), frozen({ phase: "listening", muted: true, spent: 80_000 }), frozen({ phase: "ended", spent: 312_000 }), frozen({ phase: "failed", problem: "no-device" })].map((state, i) => <VoiceCall key={i} look="bar" state={state} name="墨言" onHangUp={() => undefined} onMutedChange={() => undefined} onRestart={() => undefined} onClose={() => undefined} />)}</Panel>
    </div>
  );
}

export function Suggesting() {
  const [picked, setPicked] = useState("");
  const [records, setRecords] = useState(sample.records);
  return (
    <div className="du-prompt-demo-grid">
      {picked && <p role="status" className="du-prompt-demo-result" data-wide="">填入：{picked}</p>}
      <Panel wide title="开头建议"><StarterPrompts items={sample.starters} onPick={item => setPicked(item.title)} /><StarterPrompts look="chips" items={sample.starters.map(({ category: _, ...item }) => item)} count={5} title={false} onPick={item => setPicked(item.title)} /></Panel>
      <Panel title="接着问"><FollowUps items={[{ id: "1", text: "先修好它" }, { id: "2", text: "还有别的地方会这样吗？" }]} onPick={setPicked} onDismiss={() => undefined} /><FollowUps items={[]} busy onPick={() => undefined} /></Panel>
      <Panel title="快捷键"><div className="du-prompt-demo-inset"><ShortcutSheet /></div></Panel>
      <Panel title="说过的话"><div className="du-prompt-demo-inset du-prompt-demo-tall"><PromptHistory records={records} onPick={draft => setPicked(draft.map(part => typeof part === "string" ? part : part.label).join(""))} onPin={(id, pinned) => setRecords(all => all.map(item => item.id === id ? { ...item, pinned } : item))} onRemove={id => setRecords(all => all.filter(item => item.id !== id))} /></div></Panel>
      <Panel title="提示词"><div className="du-prompt-demo-inset du-prompt-demo-tall"><PromptLibrary templates={sample.templates} onUse={setPicked} onManage={() => undefined} /></div></Panel>
    </div>
  );
}
