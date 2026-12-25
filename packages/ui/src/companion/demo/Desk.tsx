import { useRef, useState } from "react";
import { AttachmentTray, Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerShelf, SendControl, type PromptEditorHandle, type PromptSubmission } from "../../prompt/index.ts";
import { Button, Floating, IconButton } from "../base.ts";
import {
  AppMark, AppShelf, CompanionHandle, CompanionWindow, dockSpot, DropIntake, GatherBar, LinkGate, materialAttachment, MaterialList, NoticeStack, readSessionLink, RegionPicker, RewritePanel, SelectionPopup, SessionSwitch,
  SharingBar, TrayIcon, TrayPanel, trayStatus, WindowPicker,
  type Adoption, type AppLink, type DesktopNotice, type DockSpot, type DroppedStuff, type GatherSource, type HandleMove, type LinkReading, type Material, type RegionPick, type ReturnDelivery, type SelectionAction, type SourceApp, type WindowShare,
} from "../index.ts";
import { apps, desktop, notices as firstNotices, paragraphs, sessions, shots, sources, targets, tasks, trayItems, trayKeys, wait, ways } from "./data.ts";
import { useTimers } from "./kit.tsx";
import { useRewrite } from "./useRewrite.ts";

const actions: SelectionAction[] = [
  { id: "translate", label: "翻译", icon: "globe" },
  { id: "rewrite", label: "改写", icon: "edit" },
  { id: "add", label: "加入小窗", icon: "plus" },
  { id: "read", label: "念出来", icon: "speaker", unavailable: "没有找到能用的声音" },
  { id: "note", label: "记下来", icon: "bookmark", detail: "存到这个项目的笔记里" },
];

type View = "talk" | "rewrite" | "windows" | "link";
interface Turn { id: number; who: "me" | "them"; text: string }
/* expect 是来源里此刻应有的文字：放回之后变成放进去的那份，对不上才算别人改过。 */
interface Job { paragraph: string; text: string; expect: string }

/** 整条流程：选中文字或取材，唤起小窗，改写后放回，再从通知、托盘和链接回到会话。 */
export function Desk() {
  const after = useTimers();
  const stage = useRef<HTMLDivElement>(null);
  const editor = useRef<PromptEditorHandle>(null);
  const trayButton = useRef<HTMLSpanElement>(null);
  const count = useRef(0);
  const [open, setOpen] = useState(false);
  const [pinned, setPinned] = useState(false);
  const [view, setView] = useState<View>("talk");
  const [spot, setSpot] = useState<DockSpot>({ edge: "right", offset: 0.4 });
  const [shift, setShift] = useState({ dx: 0, dy: 0 });
  const [region, setRegion] = useState(false);
  const [tray, setTray] = useState(false);
  const [paused, setPaused] = useState(false);
  const [doc, setDoc] = useState(paragraphs);
  const [picked, setPicked] = useState<{ id: string; keyed: boolean }>();
  const [job, setJob] = useState<Job>();
  const [task, setTask] = useState("rewrite");
  const [tone, setTone] = useState("short");
  const [language, setLanguage] = useState("en");
  const [delivery, setDelivery] = useState<ReturnDelivery>({ state: "ready" });
  const [undo, setUndo] = useState<typeof paragraphs>();
  const [materials, setMaterials] = useState<Material[]>([]);
  const [linked, setLinked] = useState<AppLink[]>([]);
  const [session, setSession] = useState<string | null>(null);
  const [turns, setTurns] = useState<Turn[]>([]);
  const [busy, setBusy] = useState(false);
  const [notices, setNotices] = useState<DesktopNotice[]>(firstNotices.slice(0, 3));
  const [reading, setReading] = useState<LinkReading>();
  const [said, setSaid] = useState("");
  const rewrite = useRewrite();

  const next = () => ++count.current;
  const show = (to: View) => { setView(to); setOpen(true); };
  const add = (...list: Omit<Material, "id" | "takenAt">[]) => { setMaterials((old) => [...old, ...list.map((item) => ({ ...item, id: `m${next()}`, takenAt: Date.now() }))]); show("talk"); };
  const connect = (app: SourceApp) => setLinked((old) => (old.some((link) => link.app.id === app.id) ? old : [...old, { app, state: "live", scope: "当前窗口", readAt: Date.now(), writable: true }]));

  /* ---- 选中与改写 ---- */
  const keyOf = (what: string, with_ = { tone, language }) => (what === "translate" ? with_.language : with_.tone);
  const begin = (paragraph: string, what: string) => {
    const text = doc.find((item) => item.id === paragraph)?.text ?? "";
    setJob({ paragraph, text, expect: text });
    setTask(what);
    setDelivery({ state: "ready" });
    rewrite.write(paragraph, keyOf(what), true);
    show("rewrite");
  };
  const act = (action: SelectionAction) => {
    if (!picked) return;
    const { id } = picked;
    setPicked(undefined);
    if (action.id === "add") add({ kind: "selection", name: "选中的一段", from: apps.writer, text: doc.find((item) => item.id === id)?.text ?? "" });
    else if (action.id === "note") setSaid("已记到项目笔记（示例）");
    else begin(id, action.id);
  };
  const adopt = async (adoption: Adoption, way: string, options?: { force: boolean }) => {
    if (!job) return;
    setDelivery({ state: "sending", way });
    await wait(500);
    const current = doc.find((item) => item.id === job.paragraph)?.text;
    if (way === "replace" && current !== job.expect && !options?.force) { setDelivery({ state: "conflict", way, ...(current ? { current } : {}) }); return; }
    setUndo(doc);
    setDoc(doc.flatMap((item) => (item.id !== job.paragraph ? [item] : way === "replace" ? [{ ...item, text: adoption.text }] : [item, { id: `p-new-${next()}`, text: adoption.text }])));
    if (way === "replace") setJob({ ...job, expect: adoption.text });
    setDelivery({ state: "sent", way, undoable: true, at: Date.now() });
  };
  const disturb = () => setDoc((old) => old.map((item) => (item.id === (job?.paragraph ?? "p1") ? { ...item, text: `${item.text}（店长补充：周日下午最挤。）` } : item)));

  /* ---- 取材 ---- */
  const gather = (source: GatherSource) => {
    if (source.id === "selection") add({ kind: "selection", name: "选中的一段", from: apps.writer, text: doc[0]!.text });
    if (source.id === "screenshot") { setOpen(false); setRegion(true); }
    if (source.id === "window") show("windows");
  };
  const capture = async (pick: RegionPick) => {
    await wait(250);
    setRegion(false);
    add({ kind: "screenshot", name: pick.target ? `${pick.target.title} 的截图` : "桌面截图", rect: pick.rect, preview: pick.target?.preview ?? shots.desktop, ...(pick.target?.app ? { from: pick.target.app } : {}) });
  };
  const share = ({ targets: chosen, scope, follow }: WindowShare) => add(...chosen.map((target): Omit<Material, "id" | "takenAt"> => ({
    kind: "window", name: target.title, follow, ...(target.app ? { from: target.app } : {}), ...(target.preview ? { preview: target.preview } : {}), ...(scope ? { scope: scope === "whole" ? "整份内容" : "看得见的部分" } : {}),
  })));
  const dropped = ({ apps: fresh, files, text, link }: DroppedStuff) => {
    for (const app of fresh) { const known = Object.values(apps).find((item) => item.id === app.id) ?? app; connect(known); add({ kind: "app", name: known.title ?? known.name, from: known, follow: true }); }
    if (files.length) add({ kind: "files", name: files.length === 1 ? files[0]!.name : `${files.length} 个文件`, files: files.map(({ name, size }) => ({ name, size })) });
    else if (link) add({ kind: "link", name: link, text: link });
    else if (text && !fresh.length) add({ kind: "selection", name: "拖来的文字", text });
  };

  /* ---- 会话 ---- */
  const submit = ({ text }: PromptSubmission) => {
    const taken = materials.length;
    setTurns((old) => [...old, { id: next(), who: "me", text: text || "看看这些材料" }]);
    setMaterials((old) => old.filter((item) => item.follow));
    setBusy(true);
    after(() => {
      setBusy(false);
      setTurns((old) => [...old, { id: next(), who: "them", text: `${taken ? `看过 ${taken} 样材料了。` : ""}周末客流多了一成，卡在结账。要不要先把这句放进周报？` }]);
      setNotices((old) => [...old, { id: `n${next()}`, kind: "done", title: "周报的第二节写好了", at: Date.now(), source: { id: "weekly", name: "整理门店周报" }, reply: { suggestions: ["接着写第三节", "先放着"] } }]);
    }, 1400);
  };
  const enter = (id: string | null, draft?: string | null) => {
    setSession(id);
    const found = sessions.find((item) => item.id === id);
    setTurns(found?.last ? [{ id: next(), who: "them", text: found.last }] : []);
    show("talk");
    // 带来的文字只放进输入框，发不发由人决定。
    if (draft) after(() => editor.current?.insert(draft), 60);
  };
  const receive = (address: string) => { setReading(readSessionLink(address, { schemes: ["demo"] })); show("link"); };
  const target = reading?.ok ? sessions.find((item) => item.id === reading.link.session) : undefined;

  /* ---- 把手 ---- */
  const move = ({ dx, dy, phase }: HandleMove) => {
    if (phase === "move") { setShift({ dx, dy }); return; }
    const size = stage.current?.getBoundingClientRect();
    setShift({ dx: 0, dy: 0 });
    if (!size) return;
    const side = spot.edge === "left" || spot.edge === "right";
    const at = { x: side ? (spot.edge === "left" ? 22 : size.width - 22) : spot.offset * size.width, y: side ? spot.offset * size.height : spot.edge === "top" ? 22 : size.height - 22 };
    setSpot(dockSpot({ x: at.x + dx, y: at.y + dy }, size));
  };
  const items = notices.some((notice) => notice.id === "n1") ? trayItems : trayItems.slice(1);
  const status = trayStatus(items, { paused });
  const side = spot.edge === "left" || spot.edge === "right";
  const source: SourceApp | undefined = job && { ...apps.writer, state: doc.find((item) => item.id === job.paragraph)?.text !== job.expect ? "changed" : "ready" };

  return (
    <div className="du-companion-demo-desk">
      <div className="du-companion-demo-tools" role="group" aria-label="让桌面上发生点什么">
        <Button size="sm" variant="solid" icon="chat" onClick={() => show("talk")}>唤起小窗</Button>
        <Button size="sm" icon="crop" onClick={() => { setOpen(false); setRegion(true); }}>截屏</Button>
        <Button size="sm" icon="edit" onClick={disturb}>别人改了原文</Button>
        <Button size="sm" icon="link" onClick={() => receive(`demo://session/weekly?from=${encodeURIComponent("邮件")}&draft=${encodeURIComponent("把第二节缩成三句话，数字都保留。")}`)}>收到一个链接</Button>
        <Button size="sm" icon="bell" onClick={() => setNotices((old) => [...old, { ...firstNotices[3]!, id: `n${next()}`, at: Date.now() }])}>来一条通知</Button>
      </div>
      <div ref={stage} className="du-companion-demo-stage">
        <div className="du-companion-demo-app du-companion-demo-writer">
          <header><AppMark app={apps.writer} size="xs" />门店周报.docx</header>
          <div className="du-companion-demo-page">
            <h4>一、本周情况</h4>
            {doc.map((item) => (
              <p key={item.id} data-paragraph={item.id} data-picked={picked?.id === item.id || undefined} tabIndex={0} aria-keyshortcuts="Enter"
                onMouseUp={() => { if (ready(item.id) && window.getSelection()?.toString()) setPicked({ id: item.id, keyed: false }); }}
                onDoubleClick={() => { if (ready(item.id)) setPicked({ id: item.id, keyed: false }); }}
                onKeyDown={(event) => { if (event.key === "Enter" && ready(item.id)) { event.preventDefault(); setPicked({ id: item.id, keyed: true }); } }}>{item.text}</p>
            ))}
          </div>
          <footer>选一段文字，或者走到段落上按回车。例子按整段处理。{said && <b role="status">{said}</b>}</footer>
        </div>

        <SelectionPopup open={picked !== undefined} keyed={picked?.keyed} anchor={() => stage.current?.querySelector(`[data-paragraph="${picked?.id}"]`) ?? null} from={() => stage.current}
          actions={actions} limit={3} source={apps.writer} onAction={act} onMute={() => { setPicked(undefined); setSaid("以后不在文稿里出现（示例）"); }} onDismiss={() => setPicked(undefined)}
          onAsk={(text) => { const from = doc.find((item) => item.id === picked?.id); setPicked(undefined); if (from) add({ kind: "selection", name: "选中的一段", from: apps.writer, text: from.text }); after(() => editor.current?.insert(text), 60); }} />

        <div className="du-companion-demo-notices">
          <NoticeStack notices={notices} max={2} onDismiss={(ids) => setNotices((old) => old.filter((item) => !ids.includes(item.id)))}
            onSnooze={(notice, until) => setNotices((old) => old.map((item) => (item.id === notice.id ? { ...item, snoozedUntil: until } : item)))}
            onOpen={(notice) => { setNotices((old) => old.filter((item) => item.id !== notice.id)); enter(notice.source?.id ?? null); }}
            onAct={async (notice) => { await wait(400); setNotices((old) => old.filter((item) => item.id !== notice.id)); }}
            onReply={async () => { await wait(500); }} />
        </div>

        {open && (
          <div className="du-companion-demo-float">
            <DropIntake onDropped={dropped}>
              <CompanionWindow label="桌面小窗" status={busy ? "working" : "idle"} pinned={pinned} onPinnedChange={setPinned} onHide={() => setOpen(false)} onExpand={() => setSaid("会在主窗口打开（示例）")} bodyHeight={520}
                heading={view === "talk" ? <SessionSwitch sessions={sessions} value={session} onChange={(id) => enter(id)} /> : <Button size="xs" variant="ghost" icon="arrowLeft" onClick={() => setView("talk")}>回到对话</Button>}
                notice={linked.length > 0 ? <SharingBar links={linked} onStop={() => { setLinked([]); setMaterials((old) => old.filter((item) => item.kind !== "app")); }} /> : undefined}
                composer={view === "talk" ? (
                  <Composer variant="compact" editorRef={editor} activity={busy ? "running" : "idle"} attachments={materials.map((item) => materialAttachment(item))} onSubmit={submit} onStop={() => setBusy(false)}
                    onFiles={(files) => add({ kind: "files", name: files.length === 1 ? files[0]!.name : `${files.length} 个文件`, files: files.map(({ name, size }) => ({ name, size })) })}>
                    <ComposerBox>
                      {materials.length > 0 && <ComposerShelf><AttachmentTray items={materials.map((item) => materialAttachment(item))} onRemove={(id) => setMaterials((old) => old.filter((item) => item.id !== id))} /></ComposerShelf>}
                      <ComposerEditor placeholder="问点什么，或者把应用拖进来" />
                      <ComposerBar end={<SendControl size="sm" />} />
                    </ComposerBox>
                  </Composer>
                ) : undefined}
                footer={view === "talk" ? <GatherBar sources={sources} limit={3} onGather={gather} onGrant={() => wait(400).then(() => { throw new Error("示例里没有真的剪贴板"); })} /> : undefined}>
                {view === "talk" && turns.length > 0 && <div className="du-companion-demo-talk" role="log" aria-label="对话">{turns.map((turn) => <p key={turn.id} data-who={turn.who}>{turn.text}</p>)}</div>}
                {view === "rewrite" && job && (
                  <RewritePanel original={job.text} source={source} tasks={tasks(tone, language)} task={task} versions={rewrite.versions} ways={ways} delivery={delivery}
                    onTaskChange={(what) => begin(job.paragraph, what)}
                    onOptionChange={(option, choice) => { if (option === "tone") setTone(choice); else setLanguage(choice); setDelivery({ state: "ready" }); rewrite.write(job.paragraph, choice, true); }}
                    onMore={() => rewrite.write(job.paragraph, keyOf(task), false)} onStop={rewrite.stop} onRetry={(version) => rewrite.retry(version.id, job.paragraph, keyOf(task))}
                    onAdopt={adopt} onUndo={async () => { await wait(300); if (undo) { setDoc(undo); setJob({ ...job, expect: undo.find((item) => item.id === job.paragraph)?.text ?? job.text }); } setDelivery({ state: "undone" }); }} onLocate={() => stage.current?.querySelector<HTMLElement>(`[data-paragraph="${job.paragraph}"]`)?.focus()} />
                )}
                {view === "windows" && <WindowPicker targets={targets} multiple followable onShare={share} onCancel={() => setView("talk")} />}
                {view === "link" && reading && (
                  <LinkGate reading={reading} state={target ? "ask" : "missing"} session={target} onCancel={() => setView("talk")} onNew={(draft) => enter(null, draft)}
                    onOpen={async ({ draft }) => { await wait(400); enter(target?.id ?? null, draft); }} />
                )}
              </CompanionWindow>
            </DropIntake>
          </div>
        )}

        {!open && !region && (
          <div className="du-companion-demo-dock" data-edge={spot.edge} style={{ [side ? "top" : "left"]: `${Math.min(0.92, Math.max(0.08, spot.offset)) * 100}%`, transform: `translate(${shift.dx}px, ${shift.dy}px)` }}>
            <CompanionHandle status={status} count={items[0]?.state === "waiting" ? 1 : 0} edge={spot.edge} onOpen={() => show("talk")} onMove={move}
              entries={[{ id: "new", label: "新会话", icon: "plus", onSelect: () => enter(null) }, { id: "shot", label: "截屏", icon: "crop", onSelect: () => setRegion(true) }]} />
          </div>
        )}

        <div className="du-companion-demo-taskbar">
          <AppShelf apps={Object.values(apps)} linked={linked.map((link) => link.app.id)} onPick={(app) => dropped({ apps: [app], files: [], folders: [] })} />
          <span ref={trayButton}><IconButton size="sm" label="托盘" aria-expanded={tray} icon={<TrayIcon status={status} size={18} decorative />} onClick={() => setTray(!tray)} /></span>
        </div>
        <Floating open={tray} anchor={() => trayButton.current} anchors={() => [trayButton.current]} side="top" align="end" gap={10} role="dialog" panel={{ "aria-label": "托盘" }} className="du-companion-demo-tray" onDismiss={() => setTray(false)}>
          <TrayPanel items={items} paused={paused} onPausedChange={async (on) => { await wait(300); setPaused(on); }} shortcuts={trayKeys} onOpen={(item) => { setTray(false); enter(item.id); }}
            onAct={async () => { await wait(400); setNotices((old) => old.filter((notice) => notice.id !== "n1")); }}
            commands={[{ id: "new", label: "新会话", icon: "plus" }, { id: "settings", label: "设置", icon: "settings" }]} onCommand={(id) => { setTray(false); if (id === "new") enter(null); }} />
        </Floating>

        {region && <RegionPicker desktop={desktop} src={shots.desktop} targets={targets} onPick={capture} onCancel={() => { setRegion(false); setOpen(true); }} className="du-companion-demo-region" />}
      </div>
      {materials.length > 0 && (
        <details className="du-companion-demo-more"><summary>这些材料也可以用取材自己的卡片显示（来源、时间、跟着更新）</summary>
          <MaterialList materials={materials} onRemove={(item) => setMaterials((old) => old.filter((one) => one.id !== item.id))} onFollowChange={(item, follow) => setMaterials((old) => old.map((one) => (one.id === item.id ? { ...one, follow } : one)))}
            onRefresh={async (item) => { await wait(500); setMaterials((old) => old.map((one) => (one.id === item.id ? { ...one, takenAt: Date.now(), state: "ready" } : one))); }} />
        </details>
      )}
    </div>
  );
}

/* 只有例子里备好了结果的段落才能改写。 */
const ready = (id: string) => paragraphs.some((item) => item.id === id);
