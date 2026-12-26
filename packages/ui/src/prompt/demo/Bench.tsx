/* 整条输入栏放在一小段对话下面，能写、能发、能打断。 */
import { useEffect, useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { EditComposer } from "../composer/EditComposer.tsx";
import { PromptComposer } from "../composer/PromptComposer.tsx";
import type { PromptEditorHandle } from "../editor/PromptEditor.tsx";
import { DraftView } from "../editor/DraftView.tsx";
import { emptyDraft } from "../core/draft.ts";
import { RunReadout } from "../pickers/RunReadout.tsx";
import { DeliveryReceipt } from "../queue/DeliveryReceipt.tsx";
import { ComposerNotice, ComposerLimitNotice } from "../queue/Notice.tsx";
import { PermissionRequest, QuestionRequest } from "../request/RequestDock.tsx";
import { FollowUps } from "../suggest/Starters.tsx";
import type { BudgetValue, PromptAttachment, PromptDraft, PromptQuote, RunChoice, SwitchOption } from "../types.ts";
import type { MenuEntryList } from "../../navigation/index.ts";
import * as sample from "./data.ts";
import { useLocalAgent } from "./useLocalAgent.ts";
import { Segments } from "../../foundation/Segments.tsx";
import { useLocalVoice } from "./useLocalVoice.ts";

const scenes = [{ value: "plain", label: "平常" }, { value: "near", label: "接近限额" }, { value: "limit", label: "已达限额" }, { value: "offline", label: "断线" }, { value: "permission", label: "等你批准" }, { value: "question", label: "向你提问" }, { value: "refuse", label: "发送失败" }];
const widths = [{ value: "100%", label: "自适应" }, { value: "560px", label: "560" }, { value: "390px", label: "390" }];

let made = 0;
const fresh = () => `x${++made}`;

export function Bench() {
  const agent = useLocalAgent();
  const voice = useLocalVoice();
  const editor = useRef<PromptEditorHandle>(null);
  const flow = useRef<HTMLDivElement>(null);
  const [scene, setScene] = useState("plain");
  const [width, setWidth] = useState("100%");
  const [sendKey, setSendKey] = useState<"enter" | "mod+enter">("enter");
  const [draft, setDraft] = useState<PromptDraft>(emptyDraft);
  const [attachments, setAttachments] = useState<PromptAttachment[]>([]);
  const [quotes, setQuotes] = useState<PromptQuote[]>([]);
  const [run, setRun] = useState<RunChoice>({ model: "yuan-l", effort: "high", account: null, tier: "standard" });
  const [budget, setBudget] = useState<BudgetValue>(null);
  const [permission, setPermission] = useState("ask");
  const [switches, setSwitches] = useState<SwitchOption[]>([{ id: "web", label: "访问网络", icon: "globe", on: true }, { id: "outside", label: "写到文件夹以外", icon: "folder", on: false, description: "下载目录、桌面等" }]);
  const [tools, setTools] = useState({ web: true, study: false, mail: true, disk: false, tone: "plain" });
  const [context, setContext] = useState(sample.contextUse), [compacting, setCompacting] = useState(false);
  const [records, setRecords] = useState(sample.records);
  const [to, setTo] = useState<string[]>([]);
  const [resumes, setResumes] = useState(false);
  const [follow, setFollow] = useState(true);
  const [editing, setEditing] = useState<string>();
  const [calling, setCalling] = useState(false);

  useEffect(() => { const node = flow.current; if (node) node.scrollTop = node.scrollHeight; }, [agent.said]);
  const compact = () => { setCompacting(true); setTimeout(() => { setCompacting(false); setContext(use => ({ ...use, shares: use.shares.filter(part => part.id !== "files").map(part => part.id === "talk" ? { ...part, tokens: 9_000 } : part) })); }, 1600); };
  const sources = useMemo(() => sample.sourcesWith({ onClear: () => agent.setSaid([]), onCompact: compact }), []);

  const add = (files: File[]) => files.forEach(file => {
    const id = fresh();
    const image = file.type.startsWith("image/");
    // 示例只读本地文件的名字和大小，图片在页面里预览，不上传。
    setAttachments(all => [...all, { id, name: file.name, size: file.size, state: "loading", progress: 0.2, ...(image ? { kind: "image" as const, preview: URL.createObjectURL(file) } : {}) }]);
    setTimeout(() => setAttachments(all => all.map(item => item.id === id ? { ...item, progress: 0.75 } : item)), 400);
    setTimeout(() => setAttachments(all => all.map(item => { if (item.id !== id) return item; const { progress: _, ...rest } = item; return file.size > 100_000_000 ? { ...rest, state: "failed" as const, error: "超过 100 MB" } : { ...rest, state: "ready" as const }; })), 900);
  });
  const pasted = useRef(new Map<string, string>());
  const tones = [{ value: "plain", label: "平常" }, { value: "short", label: "简短" }, { value: "teach", label: "讲解", description: "多说为什么" }];
  const entries: MenuEntryList = [
    { id: "shot", label: "截图（放一张示例图）", icon: "monitor", onSelect: () => setAttachments(all => [...all, { id: fresh(), name: "截图.png", kind: "screenshot", preview: sample.scenery[1]!, size: 312_000 }]) },
    { id: "quote", label: "引用上一条回答", icon: "quote", onSelect: () => setQuotes(all => [...all, { id: fresh(), from: "墨言", text: "报名表的备注丢失，是因为连接在写入之前就关闭了。" }]) },
    { type: "separator" },
    { id: "web", label: "搜索网页", icon: "globe", checked: tools.web, keepOpen: true, onSelect: () => setTools({ ...tools, web: !tools.web }) }, { id: "study", label: "深入研究", description: "多花些时间，附上来源", icon: "book", checked: tools.study, keepOpen: true, onSelect: () => setTools({ ...tools, study: !tools.study }) },
    { id: "tone", label: "语气", description: tones.find(({ value }) => value === tools.tone)?.label, icon: "edit", entries: [{ type: "choice", id: "tone", value: tools.tone, options: tones, onChange: tone => setTools({ ...tools, tone }) }] },
    { id: "links", label: "连接器", icon: "plug", entries: [{ id: "mail", label: "邮件", icon: "mail", checked: tools.mail, keepOpen: true, onSelect: () => setTools({ ...tools, mail: !tools.mail }) }, { id: "disk", label: "云盘", icon: "cloud", checked: tools.disk, keepOpen: true, onSelect: () => setTools({ ...tools, disk: !tools.disk }) }, { id: "board", label: "看板", icon: "grid", checked: false, disabledReason: "登录已过期" }] },
  ];
  const window5h = { id: "5h", label: "五小时额度", resets: Date.now() + 47 * sample.minute };
  const running = agent.activity === "running" || agent.activity === "stopping";
  const request = scene === "permission" ? <PermissionRequest permission={sample.permissionAsk} waiting={1} drafted={draft.length > 0} details={<pre className="du-prompt-demo-pre">{"数据/报名-旧/2024.csv\n数据/报名-旧/2023.csv\n数据/报名-旧/说明.txt"}</pre>} onAnswer={answer => new Promise<void>(done => setTimeout(() => { setScene("plain"); agent.setSaid(all => [...all, { id: fresh(), mine: false, draft: [answer.effect === "allow" ? "好，已按你的允许继续。" : `好，不删。${answer.note ? `按你说的：${answer.note}` : ""}`] }]); done(); }, 700))} />
    : scene === "question" ? <QuestionRequest questions={sample.questionAsk} onSubmit={() => new Promise<void>(done => setTimeout(() => { setScene("plain"); done(); }, 500))} /> : undefined;

  return (
    <div className="du-prompt-demo-stack">
      <div className="du-prompt-demo-controls">
        <Segments size="sm" label="情景" options={scenes} value={scene} onChange={setScene} />
        <Segments size="sm" label="宽度" options={widths} value={width} onChange={setWidth} />
        <Segments size="sm" label="发送键" options={[{ value: "enter", label: "回车发送" }, { value: "mod+enter", label: "Ctrl 回车发送" }]} value={sendKey} onChange={id => setSendKey(id as "enter")} />
      </div>
      <div className="du-prompt-demo-window" style={{ width }}>
        <div ref={flow} className="du-prompt-demo-flow" tabIndex={0} aria-label="示例对话">
          {agent.said.length === 0 && <p className="du-prompt-demo-empty">已清空。</p>}
          {agent.said.map(item => editing === item.id ? (
            <EditComposer key={item.id} draft={item.draft} sources={sources} onCancel={() => setEditing(undefined)} onSave={({ draft: next }) => { setEditing(undefined); agent.setSaid(all => all.map(one => one.id === item.id ? { ...one, draft: next } : one)); }} />
          ) : (
            <div key={item.id} className="du-prompt-demo-said" data-mine={item.mine || undefined}>
              <DraftView draft={item.draft} />
              {item.mine && <footer>{item.extra && <small>{item.extra}</small>}<Button size="xs" variant="ghost" icon="edit" onClick={() => setEditing(item.id)}>修改</Button>{item.deliveries && <DeliveryReceipt deliveries={item.deliveries} onNudge={() => undefined} onWithdraw={() => agent.setSaid(all => all.filter(one => one.id !== item.id))} />}</footer>}
            </div>
          ))}
          {running && <p className="du-prompt-demo-working" role="status">墨言正在做事…</p>}
          {!running && follow && agent.said.length > 0 && <FollowUps items={[{ id: "f1", text: "先修好它" }, { id: "f2", text: "再补一个测试" }, { id: "f3", text: "还有别的地方会这样吗？" }]} onDismiss={() => setFollow(false)} onSelect={(text, send) => { if (send) agent.run([text]); else { setDraft([text]); editor.current?.focus("end"); } }} />}
        </div>
        <PromptComposer editorRef={editor} draft={draft} onDraftChange={setDraft} activity={scene === "offline" ? "offline" : agent.activity} attachments={attachments} quotes={quotes} sendKey={sendKey} limit={4000}
          modes={[{ id: "shell", prefix: "!", name: "直接运行命令", icon: "terminal", placeholder: "输入命令，回车运行（示例不会真的运行）", code: true }, { id: "note", prefix: "#", name: "记一笔", icon: "book", placeholder: "写下以后都要记得的事" }]}
          onSubmit={submission => {
            if (scene === "refuse") return new Promise<void>((_, refuse) => setTimeout(() => refuse(new Error("对方暂时收不到，内容还在这里")), 900));
            agent.submit(submission);
            setAttachments(all => all.filter(item => item.kept));
            setQuotes([]);
            setRecords(all => [{ id: fresh(), draft: submission.draft, at: Date.now(), where: "读书会网站" }, ...all]);
            return undefined;
          }}
          onStop={agent.stop} onFiles={add} sources={sources} ghost={draft.length === 0 && agent.said.length === 1 && follow ? "先修好它，再补一个测试" : undefined}
          onLongText={text => { const id = fresh(); pasted.current.set(id, text); setAttachments(all => [...all, { id, name: "粘贴的内容", kind: "paste", excerpt: text.slice(0, 280), lines: text.split("\n").length, size: new Blob([text]).size }]); }}
          attach={{ onRemove: id => setAttachments(all => all.filter(item => item.id !== id)), onRetry: id => setAttachments(all => all.map(item => item.id === id ? { ...item, state: "ready" } : item)), onOpen: () => undefined, onClear: () => setAttachments([]), onUnpack: id => { setAttachments(all => all.filter(item => item.id !== id)); editor.current?.insert(pasted.current.get(id) ?? sample.paste, "paste"); } }}
          quote={{ onRemove: id => setQuotes(all => all.filter(item => item.id !== id)), onNote: (id, note) => setQuotes(all => all.map(item => item.id === id ? { ...item, note } : item)), onNavigate: () => { flow.current?.scrollTo({ top: 0, behavior: "smooth" }); } }}
          to={{ people: sample.people.map((who, i) => ({ who, ...(i === 1 ? { note: "正在审阅另一处改动" } : i === 2 ? { unavailable: "今天已经收工" } : {}) })), value: to, onChange: setTo, everyone: "墨言（主笔）" }}
          tools={entries} permission={{ modes: sample.permissionModes, value: permission, onChange: setPermission, switches, onSwitch: (id, on) => setSwitches(all => all.map(item => item.id === id ? { ...item, on } : item)), onManage: () => undefined }}
          budget={{ units: sample.budgetUnits, value: budget, onChange: setBudget, ...(budget?.unit === "turns" ? { used: 4 } : {}) }}
          run={{ models: sample.models, value: run, onChange: setRun, efforts: sample.efforts, tiers: sample.tiers, accounts: sample.accounts, onSignIn: () => new Promise(done => setTimeout(done, 900)), onRefreshAccount: () => new Promise(done => setTimeout(done, 700)), onManageAccounts: () => undefined }}
          context={{ usage: context, onCompact: compact, compaction: compacting ? { state: "running", text: "正在压缩" } : undefined }}
          dictation={{ state: calling ? { ...voice.state, phase: "off" } : voice.state, levels: voice.levels, onStart: voice.dictate, onRelease: () => voice.send({ type: "pause", at: Date.now() }), onDiscard: voice.reset, onAccept: voice.reset, onPause: voice.pause, onResume: voice.resume, onRetry: voice.dictate, ...(calling ? { unavailable: "通话中不能同时听写" } : {}) }}
          onCall={() => { setCalling(true); voice.call(); }} {...(calling ? { call: { state: voice.state, levels: voice.levels, name: "墨言", onHangUp: voice.hangUp, onMutedChange: muted => voice.send({ type: "mute", muted }), onRestart: voice.call, onClose: () => { setCalling(false); voice.reset(); } } } : {})}
          send={{ later: [{ id: "hour", label: "一小时后", at: Date.now() + sample.hour }, { id: "morning", label: "明早九点", at: new Date(new Date().setHours(33, 0, 0, 0)).getTime() }] }}
          queue={{ items: agent.queue, paused: agent.paused, onPausedChange: agent.setPaused, onReorder: ids => agent.setQueue(all => ids.map(id => all.find(item => item.id === id)!)), onRemove: id => agent.setQueue(all => all.filter(item => item.id !== id)),
            onEdit: id => { const item = agent.queue.find(one => one.id === id); if (item) { setDraft([item.text]); agent.setQueue(all => all.filter(one => one.id !== id)); editor.current?.focus("end"); } },
            onSendNow: id => { const item = agent.queue.find(one => one.id === id); if (item) { agent.setQueue(all => all.filter(one => one.id !== id)); agent.run([item.text]); } },
            onSteer: id => { agent.setQueue(all => all.map(one => one.id === id ? { ...one, state: "steering" } : one)); setTimeout(() => agent.setQueue(all => all.filter(one => one.id !== id)), 2200); } }}
          history={{ records, onPin: (id, pinned) => setRecords(all => all.map(item => item.id === id ? { ...item, pinned } : item)), onRemove: id => setRecords(all => all.filter(item => item.id !== id)) }} library={{ templates: sample.templates, onManage: () => undefined }}
          notice={scene === "near" ? <ComposerLimitNotice window={{ ...window5h, used: 0.88 }} actions={<Button size="xs" onClick={() => setRun({ ...run, model: "yuan-m", effort: "medium" })}>换成远山 中</Button>} onDismiss={() => setScene("plain")} />
            : scene === "limit" ? <ComposerLimitNotice window={{ ...window5h, used: 1 }} resumes={resumes} onResumesChange={setResumes} actions={<Button size="xs" onClick={() => { setRun({ model: "tai-9", effort: "high", account: null }); setScene("plain"); }}>改用云台 九</Button>} />
            : scene === "offline" ? <ComposerNotice tone="danger" icon="globe" description="草稿照常保存，连上以后就能发送">连接断开了</ComposerNotice> : undefined}
          blocked={scene === "limit" && !resumes ? "五小时额度已达限额，换一个账号或模型，或打开自动继续" : undefined} request={request} requestKey={scene}
          footer={<span>示例只在这个页面里运行，不连接模型，也不使用麦克风</span>}
          footEnd={agent.said.length > 2 && !running ? <RunReadout wanted={run} models={sample.models} efforts={sample.efforts} accounts={sample.accounts} tiers={sample.tiers} ran={run.model === "yuan-l" ? { model: "yuan-m", effort: "high", account: "a1", reason: "远山 大 的额度已用完，这一轮改用了远山 中。" } : { model: run.model }} /> : undefined} />
      </div>
    </div>
  );
}
