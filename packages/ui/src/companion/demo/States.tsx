import { DeliveryMark } from "../deliver/ReturnBar.tsx";
import { useState } from "react";
import { WordsProvider } from "../../foundation/words.tsx";
import { Button, Segmented, Switch } from "../base.ts";
import {
  AppLinks, companionWords, DropIntake, LinkGate, MaterialList, NoticeStack, ReturnBar, RewritePanel, SessionReturn, TrayIcon, TrayPanel, WindowPicker,
  type CompanionStatus, type IncomingDrag, type LinkGateProps, type LinkReading, type Material, type ReturnDelivery,
} from "../index.ts";
import { apps, links, notices, paragraphs, results, sessions, shots, targets, tasks, trayItems, trayKeys, wait, ways } from "./data.ts";
import { Piece } from "./Kit.tsx";

const statuses: CompanionStatus[] = ["idle", "listening", "working", "needs-you", "paused", "offline", "trouble"];

const taken: Material[] = [
  { id: "a", kind: "selection", name: "选中的一段", from: apps.writer, text: paragraphs[1]!.text, takenAt: Date.now() - 240_000, state: "stale" },
  { id: "b", kind: "window", name: "到店统计.xlsx", from: apps.sheet, preview: shots.sheet, scope: "看得见的部分", takenAt: Date.now() - 60_000, follow: true },
  { id: "c", kind: "app", name: "收件箱", from: apps.mail, state: "failed", error: "应用没有回应" },
  { id: "d", kind: "files", name: "照片", files: [{ name: "入口.jpg", size: 2_400_000 }, { name: "结账台.jpg", size: 1_900_000 }], state: "reading", progress: 0.4 },
];

const deliveries: Record<ReturnDelivery["state"], [string, ReturnDelivery]> = {
  ready: ["可以放回", { state: "ready" }],
  sending: ["正在放", { state: "sending" }],
  sent: ["放好了", { state: "sent", undoable: true }],
  undone: ["撤回了", { state: "undone" }],
  conflict: ["原文改过", { state: "conflict", current: "下周先在河边店多开两个结账台，试七天。" }],
  failed: ["没放成", { state: "failed", error: "文稿正在保存，暂时不能写" }],
  unavailable: ["放不回", { state: "unavailable" }],
};

const gates: Record<string, [string, Pick<LinkGateProps, "state" | "session" | "place">, LinkReading]> = {
  ask: ["找到了", { state: "ask", session: sessions[1]! }, { ok: true, scheme: "demo", link: { session: "layout", from: "日历", draft: "先看靠窗的那种，顺便算一下能放几张桌子。" } }],
  checking: ["正在找", { state: "checking" }, { ok: true, scheme: "demo", link: { session: "layout" } }],
  missing: ["没有了", { state: "missing" }, { ok: true, scheme: "demo", link: { session: "old", draft: "接着上次的清单往下做" } }],
  elsewhere: ["在别处", { state: "elsewhere", place: "在“店里的电脑”上，那台现在没有开。" }, { ok: true, scheme: "demo", link: { session: "away" } }],
  invalid: ["看不懂", {}, { ok: false, fault: "scheme" }],
};

const drags: Record<string, [string, IncomingDrag | null]> = {
  none: ["没有拖动", null],
  window: ["拖来窗口", { kind: "window", name: "到店统计.xlsx", icon: "table" }],
  refused: ["不能收", { kind: "app", name: "密码本", refused: "这个应用不允许读取" }],
};

export function GatherStates() {
  const [drag, setDrag] = useState("window");
  const [state, setState] = useState<"ready" | "loading" | "failed" | "permission">("ready");
  const [list, setList] = useState(taken);
  const [connected, setConnected] = useState(links);
  return (
    <div className="du-companion-demo-grid">
      <Piece title="取来的内容" note="写着从哪里来、什么时候取的；来源变了就提醒重新取。">
        <MaterialList materials={list} limit={4} onRemove={(item) => setList((old) => old.filter((one) => one.id !== item.id))} onFollowChange={(item, follow) => setList((old) => old.map((one) => (one.id === item.id ? { ...one, follow } : one)))} onLocate={() => {}}
          onRefresh={async (item) => { await wait(600); setList((old) => old.map(({ error: _, ...one }) => (one.id === item.id ? { ...one, state: "ready" as const, takenAt: Date.now() } : one))); }} />
      </Piece>
      <Piece title="窗口与范围" note="选一个或几个，再定取多大。受保护和最小化的照样列出来。">
        <Segmented size="sm" aria-label="窗口列表的情形" value={state} onChange={setState} options={[{ value: "ready", label: "列好了" }, { value: "loading", label: "正在找" }, { value: "failed", label: "没列出来" }, { value: "permission", label: "还没许可" }]} />
        <WindowPicker targets={targets} state={state} followable onShare={() => wait(500)} onRefresh={async () => { await wait(500); setState("ready"); }} onGrant={() => setState("ready")} />
      </Piece>
      <Piece title="拖进来" note="从任务栏、窗口标题拖来的东西由宿主报告；文件、文字和网址网页自己收。">
        <Segmented size="sm" aria-label="拖动的情形" value={drag} onChange={setDrag} options={Object.entries(drags).map(([value, [label]]) => ({ value, label }))} />
        <DropIntake variant="panel" incoming={drags[drag]![1]} onDropped={() => wait(400)} />
      </Piece>
      <Piece title="连着的应用" note="一直看着的应用摆在明处，随时可以暂停、断开或不许写回。">
        <AppLinks links={connected} onPausedChange={(link, paused) => setConnected((old) => old.map((one) => (one.app.id === link.app.id ? { ...one, state: paused ? "paused" : "live" } : one)))}
          onWritableChange={(link, writable) => setConnected((old) => old.map((one) => (one.app.id === link.app.id ? { ...one, writable } : one)))}
          onDetach={(link) => setConnected((old) => old.filter((one) => one.app.id !== link.app.id))} onRetry={() => wait(500).then(() => { throw new Error("应用还是没有回应"); })} />
      </Piece>
    </div>
  );
}

export function RewriteStates() {
  const [task, setTask] = useState("rewrite");
  const [at, setAt] = useState<ReturnDelivery["state"]>("ready");
  const [said, setSaid] = useState("");
  const original = paragraphs[0]!.text;
  const texts = results.p1![task === "rewrite" ? "short" : "en"]!;
  return (
    <div className="du-companion-demo-grid">
      <Piece wide title="比较与采纳" note="点一处改动就留下原文，再点一次采纳。翻译默认并排。也可以自己动手改。">
        <RewritePanel original={original} source={apps.writer} tasks={tasks("short", "en")} task={task} onTaskChange={setTask} ways={ways}
          versions={texts.map((text, index) => ({ id: `${task}-${index}`, text, by: "示例模型" }))}
          onAdopt={async (adoption, way) => { await wait(300); setSaid(`${way}：采纳 ${adoption.accepted} / ${adoption.total} 处${adoption.edited ? "，改过字" : ""}。${adoption.text}`); }} />
        {said && <p role="status" className="du-companion-demo-said">{said}</p>}
      </Piece>
      <Piece wide title="放回来源" note="每一步都由宿主报告。放不回去时，结果总能复制走。">
        <Segmented size="sm" aria-label="回送的情形" value={at} onChange={setAt} options={Object.entries(deliveries).map(([value, [label]]) => ({ value: value as ReturnDelivery["state"], label }))} />
          <DeliveryMark delivery={deliveries[at][1]} />
          <ReturnBar target={apps.writer} ways={ways} delivery={deliveries[at][1]} text={results.p2!.short![0]!} onLocate={() => {}} onUndo={async () => { await wait(400); setAt("undone"); }}
          onReturn={async (_, options) => { setAt("sending"); await wait(700); setAt(options?.force || at !== "failed" ? "sent" : "ready"); }} />
      </Piece>
    </div>
  );
}

export function ReturnStates() {
  const [gate, setGate] = useState("ask");
  const [english, setEnglish] = useState(false);
  const [list, setList] = useState(notices);
  const [held, setHeld] = useState(false);
  const [, props, reading] = gates[gate]!;
  const drop = (ids: readonly string[]) => setList((old) => old.filter((item) => !ids.includes(item.id)));
  return (
    <WordsProvider locale={english ? "en" : "zh"}>
      <div className="du-companion-demo-grid">
        <Piece title="收到外来的链接" note="链接谁都能写，所以先问一声。带来的文字全部摆出来，只进输入框。">
          <Segmented size="sm" aria-label="链接的情形" value={gate} onChange={setGate} options={Object.entries(gates).map(([value, [label]]) => ({ value, label }))} />
          <LinkGate key={gate} reading={reading} {...props} onOpen={() => wait(900)} onNew={() => wait(500)} onFind={() => {}} onCancel={() => setGate("ask")} />
        </Piece>
        <Piece title="回到会话" note="停在哪里一眼看得到，地址可以贴到别处。">
          <SessionReturn session={sessions[0]!} places={["main", "here"]} onOpen={() => {}} />
        </Piece>
        <Piece title="桌面通知" note={held ? "指针或焦点在上面，先别自己消失。" : "同一处来的叠成一叠。上下键走动，R 回复，Delete 收起。"}>
          <NoticeStack notices={list} speak={false} onHoldChange={setHeld} onDismiss={drop} snoozes={[{ id: "hour", label: "一小时后" }, { id: "tomorrow", label: "明天上午" }]} onSnooze={(notice) => drop([notice.id])} onOpen={() => {}} onAction={async (notice) => { await wait(400); drop([notice.id]); }}
            onReply={async (_, text) => { await wait(600); if (text.includes("失败")) throw new Error("没有送到，字还在"); }} />
          {list.length < notices.length && <Button size="sm" variant="ghost" icon="undo" onClick={() => setList(notices)}>重新放出来</Button>}
        </Piece>
        <Piece title="托盘" note="图标的形状各不相同，去掉颜色也分得清。">
          <ul className="du-companion-demo-marks">{statuses.map((status) => <li key={status}><TrayIcon status={status} size={20} decorative /><span>{(english ? companionWords.en : companionWords.zh).status[status]}</span></li>)}</ul>
          <TrayPanel items={trayItems} shortcuts={trayKeys} onPausedChange={() => wait(400)} onOpen={() => {}} onAction={() => wait(400)} />
        </Piece>
      </div>
      <Switch checked={english} onChange={setEnglish} label="换成英文" />
    </WordsProvider>
  );
}
