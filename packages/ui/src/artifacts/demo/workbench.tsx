import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useRef, useState } from "react";
import { Button } from "../core/foundation.ts";
import {
AnnotationLayer, AnnotationList, ArtifactCard, ArtifactStage, ArtifactWorkbench, CompareView, ExportDialog, LeaveDialog, PlainSource, PreviewFrame, RegionPicker, RevisionComposer, RevisionList, RuntimeProblems, SaveAsDialog,
SelectionAsk, ShareDialog, SourcePane, TweakPanel, useTextSelection,
type Area, type ArtifactStatus, type ContentTarget, type ControlValues, type ExportFormat, type ExportJob, type PreviewMessage, type PreviewHandle, type QuickAction, type Rect, type SavePlace, type ShareState,
type WorkbenchContext, type WorkbenchSide, type WorkbenchView
} from "../index.ts";
import { DiffView } from "../../developer/index.ts";
import { countChanges, compareText, sourceOf, tweakVars, withSource, type Block, type Content } from "./content.ts";
import { useLocalHost, type LocalHost } from "./host.ts";
import { newId, saveFile, Situation, useLog, wait } from "./shell.tsx";

const quick: readonly QuickAction[] = [
  { id: "short", label: "精简", icon: "minus", prompt: "精简这一处" },
  { id: "formal", label: "更正式", icon: "text", prompt: "改得更正式一些" },
  { id: "bigger", label: "更醒目", icon: "zoomIn", prompt: "放大一些，更醒目" },
  { id: "warm", label: "换成陶土色", icon: "palette", prompt: "换成陶土色" },
  { id: "remove", label: "去掉它", icon: "trash", prompt: "去掉这一处" },
];

const situations: readonly { value: ArtifactStatus; label: string }[] = [
  { value: "ready", label: "可以看" }, { value: "generating", label: "正在写" }, { value: "stopped", label: "写到一半停了" }, { value: "failed", label: "没有做成" }, { value: "blocked", label: "被策略拦下" },
];

const formats = (paged: boolean): readonly ExportFormat[] => [
  { id: "source", label: paged ? "网页文件" : "纯文本", extension: paged ? "html" : "txt", icon: paged ? "globe" : "fileText", description: paged ? "单个文件，双击就能打开" : "只有文字，不带样式" },
  {
    id: "pdf", label: "PDF", extension: "pdf", icon: "file", description: "适合打印和发给别人",
    options: [
      { id: "paper", type: "choice", label: "纸张", options: [{ value: "a4", label: "A4" }, { value: "a3", label: "A3" }, { value: "letter", label: "Letter" }] },
      { id: "wide", type: "switch", label: "横向" },
    ],
  },
  { id: "png", label: "图片", extension: "png", icon: "image", disabledReason: "示例里没有转图片的服务" },
];
const exportPlaces = [{ id: "download", label: "这台电脑", icon: "download", description: "下载文件夹" }, { id: "project", label: "项目文件夹", icon: "folderOpen", disabledReason: "示例没有连接项目" }] as const;
const savePlaces: readonly SavePlace[] = [
  { id: "mine", label: "我的产物", icon: "archive" }, { id: "trip", label: "出行", icon: "folderOpen", depth: 1 }, { id: "work", label: "工作", icon: "folderOpen", depth: 1 },
  { id: "team", label: "团队共用", icon: "people", disabledReason: "你在这里只能看" },
];

interface Asking { target: ContentTarget; rect: Rect; writing?: boolean }

export function WorkbenchScene() {
  const log = useLog();
  const host = useLocalHost(log);
  const { artifact, stored, version, content } = host;
  const id = artifact.id;
  const [open, setOpen] = useState(true);
  const [view, setView] = useState("look");
  const [side, setSide] = useState<string | null>(null);
  const [picking, setPicking] = useState(false);
  const [asking, setAsking] = useState<Asking>();
  const [chips, setChips] = useState<readonly ContentTarget[]>([]);
  const [draft, setDraft] = useState<ContentTarget>();
  const [activeNote, setActiveNote] = useState<string | null>(null);
  const [areas, setAreas] = useState<Readonly<Record<string, Area | undefined>>>();
  const [values, setValues] = useState<{ version: string | undefined; values: ControlValues }>();
  const [compare, setCompare] = useState<{ from: string; to: string }>();
  const change = useMemo(() => compare && compareText(sourceOf(stored.contents[compare.from]), sourceOf(stored.contents[compare.to])), [compare, stored.contents]);
  const [leaving, setLeaving] = useState<string>();
  const [sharing, setSharing] = useState(false);
  const [share, setShare] = useState<ShareState>({ audience: "private", follow: "latest", remix: true, people: [], embedDomains: [] });
  const [exporting, setExporting] = useState(false);
  const [job, setJob] = useState<ExportJob>();
  const [saving, setSaving] = useState(false);
  const saved = useRef(new Set(["mine/周末徒步计划.html"]));
  const cancelled = useRef(false);
  const frame = useRef<PreviewHandle>(null);

  const latest = version?.id === host.latest?.id;
  const paged = content?.html !== undefined;
  const drawing = artifact.kind === "diagram";
  const tweaks = values?.version === version?.id ? values?.values ?? host.tweaks : host.tweaks;
  const ready = host.status === "ready";

  const settle = () => { setAsking(undefined); frame.current?.deselect(); };
  const leaveEverything = () => { settle(); setPicking(false); setDraft(undefined); setActiveNote(null); setChips([]); setCompare(undefined); setAreas(undefined); };
  const switchTo = (next: string, at?: string) => { leaveEverything(); host.open(next, at); setView("look"); };
  const reveal = (target: ContentTarget) => {
    log("onRevealTarget", target.label);
    setView("look");
    if (paged && target.locator) frame.current?.reveal(target.locator);
    else if (target.locator) document.querySelector(`[data-block="${target.locator}"]`)?.scrollIntoView({ block: "center", behavior: "smooth" });
  };
  const keep = (target: ContentTarget) => { log("onQuote", target.label); setChips((old) => [...old, target]); };
  const startNote = (target: ContentTarget) => { log("onAnnotate", target.label); setSide(null); setActiveNote(null); setDraft(target); };

  const onPreview = (event: PreviewMessage) => {
    if (event.type === "error") host.problem({ message: event.message, ...(event.source ? { source: event.source } : {}), ...(event.stack ? { stack: event.stack } : {}) });
    else if (event.type === "areas") setAreas(event.areas);
    else if (event.type === "link") { log("onMessage · link", event.address); setLeaving(event.address); }
    else if (event.type === "select") { if (latest) setAsking(event.target && event.rect ? { target: event.target, rect: event.rect } : undefined); }
    else if (event.type === "pick") { log("onMessage · pick", event.target.locator); setPicking(false); setAsking({ target: event.target, rect: event.rect, writing: true }); }
    else if (event.type === "escape") { setPicking(false); settle(); }
  };

  /* 批注跟着元素走：把每条的选择器交给预览，它会随时报来位置。 */
  const marks = useMemo(() => {
    const all = [...host.notes.map((note) => [note.id, note.target] as const), ...(draft ? [["draft", draft] as const] : [])];
    return Object.fromEntries(all.flatMap(([key, target]) => (target.kind !== "area" && target.locator ? [[key, target.locator]] : [])));
  }, [host.notes, draft]);
  const paint = { onReply: host.reply, onResolve: host.resolve, onDelete: (note: Parameters<LocalHost["removeNote"]>[0]) => { setActiveNote(null); host.removeNote(note); }, onSend: host.sendNotes };

  const stage = (context: WorkbenchContext) => (
    <ArtifactStage status={host.status} kind={artifact.kind} progress={host.progress} live={host.status === "generating" ? <PlainSource text={host.live} label="正在写的源代码" /> : undefined}
      onStop={host.stop} onRetry={host.regenerate} onResume={host.resume}
      error={host.status === "failed" ? { message: "写到一半，助手那边断开了。已经写好的版本都还在。", description: "本地示例：stream closed before completion\n  at 第 74 行" }
        : host.status === "blocked" ? { message: "管理员关闭了应用预览，源代码仍然可以看。" } : undefined}
      blockedActions={<Button icon="code" onClick={() => setView("source")}>看源代码</Button>}
      onFallback={host.stored.artifact.versions.length > 1 ? () => { log("onFallback"); host.setSituation("ready"); host.show(host.stored.artifact.versions.at(-2)?.id ?? null); } : undefined}>
      {paged && (
        <div className="du-artifacts-demo-fill">
          <PreviewFrame ref={frame} html={content.html} title={`${artifact.title}的预览`} reloads={context.reloads} picking={picking && !drawing} marks={marks} vars={tweakVars(tweaks)} onMessage={onPreview} />
          <RegionPicker active={picking} onCancel={() => setPicking(false)}
            onSelect={(area) => { log("onPick", `${Math.round(area.width * 100)}% × ${Math.round(area.height * 100)}%`); setPicking(false); setChips((old) => [...old, { id: newId("area"), kind: "area", label: `${drawing ? "图上" : "页面"}的一块 ${old.length + 1}`, area }]); }} />
          <AnnotationLayer annotations={host.notes} areas={areas} current={activeNote} onCurrentChange={setActiveNote} draft={draft} draftArea={draft ? areas?.draft : undefined}
            onSubmitDraft={async (target, text) => { await host.annotate(target, text); setDraft(undefined); }} onCancelDraft={() => setDraft(undefined)} {...paint} />
        </div>
      )}
      {!paged && <Reader blocks={content?.blocks ?? []} enabled={latest && ready} onAsk={host.ask} onQuote={keep} />}
    </ArtifactStage>
  );

  const views: WorkbenchView[] = [
    { id: "look", label: paged ? "预览" : "阅读", icon: "eye", render: stage },
    {
      id: "source", label: "源代码", icon: "code",
      render: () => (
        <SourcePane files={[{ path: paged ? "index.html" : "guide.txt", text: sourceOf(content) }]}
          onSave={latest ? (_, text) => host.saveSource(withSource(content, text)) : undefined}
          selectionActions={latest ? (file, range) => (
            <Button size="xs" variant="soft" icon="sparkle" onClick={() => keep({ id: newId("lines"), kind: "lines", label: `${range.start}–${range.end} 行`, text: file.text.split("\n").slice(range.start - 1, range.end).join("\n"), locator: `${file.path}:${range.start}` })}>请求修改这几行</Button>
          ) : undefined} />
      ),
    },
  ];

  const sides: WorkbenchSide[] = [
    ...(paged ? [{
      id: "notes", label: "批注", icon: "chat" as const, count: host.notes.filter((note) => note.status !== "resolved").length,
      render: () => <AnnotationList annotations={host.notes} current={activeNote} onCurrentChange={(note) => { setView("look"); setActiveNote(note); const target = host.notes.find((item) => item.id === note)?.target; if (target?.locator) frame.current?.reveal(target.locator); }} {...paint} />,
    }] : []),
    ...(stored.controls ? [{
      id: "tweaks", label: "微调", icon: "sliders" as const,
      render: () => <TweakPanel controls={stored.controls ?? []} values={tweaks} initial={host.tweaks} onChange={(next) => setValues({ version: version?.id, values: next })} onSave={host.saveTweaks} description="拖动时直接改预览里的样式，不会重新生成。" />,
    }] : []),
    { id: "asks", label: "修改记录", icon: "list", count: host.revisions.filter((item) => item.status === "queued" || item.status === "working").length, render: () => <RevisionList revisions={[...host.revisions].reverse()} onCancel={host.cancel} onRetry={host.retry} onUndo={host.undo} onOpenVersion={(at) => host.show(at)} onRevealTarget={reveal} /> },
  ];

  const startExport = () => { setJob(undefined); setExporting(true); };
  const copyMenu: MenuEntryList = [
    { id: "save-as", label: "另存为…", icon: "archive", onSelect: () => setSaving(true) },
    { id: "export", label: "导出…", icon: "download", onSelect: startExport },
  ];

  const runExport = async (format: string, name: string) => {
    log("onExport", `${name}，${format}`);
    cancelled.current = false;
    for (let part = 0; part <= 10; part += 1) {
      if (cancelled.current) return;
      setJob({ status: "running", label: part < 4 ? "正在整理内容" : "正在写文件", value: part / 10 });
      await wait(110);
    }
    setJob(format === "source"
      ? { status: "done", file: name, bytes: new Blob([sourceOf(content)]).size }
      : { status: "failed", error: "示例没有接转换服务，所以做不出 PDF。应用接上之后，这里会显示真正的原因。" });
  };

  return (
    <div className="du-artifacts-demo-pair" data-open={open || undefined}>
      <div className="du-artifacts-demo-chat">
        <header>
          <div><strong>周末去哪走走</strong><small>对话里的产物卡片</small></div>
          <Situation label="情形" value={host.status} options={situations} onChange={(next) => { setOpen(true); setView("look"); settle(); host.setSituation(next); }} />
        </header>
        <ol>
          {host.messages.map((message) => {
            const target = message.card && host.store[message.card.artifact];
            const all = target?.artifact.versions ?? [];
            const at = message.card?.version ? all.findIndex((item) => item.id === message.card?.version) : all.length - 1;
            const here = open && target?.artifact.id === id && all[at]?.id === version?.id;
            const last = at === all.length - 1;
            return (
              <li key={message.id} data-from={message.from}>
                <p>{message.text}</p>
                {target && (
                  <ArtifactCard title={target.artifact.title} kind={target.artifact.kind} format={target.artifact.format} current={here} {...(all.length > 1 ? { version: all[at]?.number ?? at + 1 } : {})} outdated={!last}
                    status={here && last ? host.status : "ready"} progress={here ? host.progress : undefined} onStop={host.stop} onRetry={host.regenerate} onResume={host.resume}
                    onOpen={() => { log("onOpen", target.artifact.title); switchTo(target.artifact.id, all[at]?.id); setOpen(true); }}
                    menu={[{ id: "export", label: "导出…", icon: "download", onSelect: () => { switchTo(target.artifact.id, all[at]?.id); startExport(); } }]} />
                )}
              </li>
            );
          })}
        </ol>
      </div>

      {open && (
        <ArtifactWorkbench artifact={artifact} artifacts={Object.values(host.store).map((item) => item.artifact)} onSelectArtifact={(next) => { log("onSelectArtifact", next); switchTo(next); }}
          views={views} view={view} onViewChange={(next) => { log("onViewChange", next); settle(); setPicking(false); setView(next); }}
          versionId={host.versionId} onVersionChange={(next) => { leaveEverything(); host.show(next); }} onRestore={host.restore} onNameVersion={host.nameVersion}
          onCompare={(from, to) => { log("onCompare", `${from.number} 与 ${to.number}`); settle(); setCompare({ from: from.id, to: to.id }); }}
          sides={sides} side={side} onSideChange={setSide} onRename={host.rename} copyText={() => sourceOf(content)} copyMenu={copyMenu} onRefresh={() => { log("onRefresh"); host.clearProblems(); }}
          onShare={() => { log("onShare"); setSharing(true); }} shared={share.audience !== "private"}
          menu={[
            { id: "again", label: "重新生成", icon: "refresh", onSelect: host.regenerate },
            { type: "separator" },
            { id: "delete", label: "删除", icon: "trash", danger: true, description: "示例里不会真的删", onSelect: () => log("onSelect", "删除") },
          ]}
          onClose={() => { log("onClose"); leaveEverything(); setOpen(false); }}
          cover={compare && change && (
            <CompareView versions={artifact.versions} from={compare.from} to={compare.to} onChange={(from, to) => setCompare({ from, to })} onClose={() => setCompare(undefined)}
              stats={countChanges(change)}
              renderVersion={(item) => <VersionLook content={stored.contents[item.id]} title={`版本 ${item.number}`} />}
              renderChanges={() => change.additions + change.deletions ? <DiffView file={change} wrap /> : <p className="du-artifacts-demo-empty">两版的内容一样。</p>} />
          )}
          overlay={(
            <>
              {host.problems.length > 0 && view === "look" && <RuntimeProblems problems={host.problems} onRepair={host.fix} onClear={host.clearProblems} onOpenSource={() => setView("source")} />}
              {asking && latest && ready && (
                <SelectionAsk key={asking.target.id} target={asking.target} rect={asking.rect} actions={quick} defaultAsking={asking.writing} onAsk={host.ask} onAnnotate={startNote} onQuote={keep} onClose={settle} />
              )}
            </>
          )}
          footer={(
            <RevisionComposer targets={chips} onRemoveTarget={(gone) => setChips((old) => old.filter((item) => item.id !== gone))} onRevealTarget={reveal}
              onSubmit={(request) => { host.ask(request); setChips([]); }} busy={Boolean(host.working)} onStop={() => { if (host.working) host.cancel(host.working); }}
              {...(paged ? { picking, onPickingChange: (next: boolean) => { log("onPickingChange", String(next)); settle(); setView("look"); setPicking(next); } } : {})}
              suggestions={paged ? ["主色换成陶土色", "演示一次失败"] : ["精简一些", "语气更正式"]}
              disabledReason={!latest ? "正在看旧版本。恢复这一版，或回到最新的再改。" : !ready ? "内容准备好之后才能请求修改。" : undefined} />
          )} />
      )}
      {!open && <div className="du-artifacts-demo-closed"><p>工作台关上了。点左边任意一张卡片再打开。</p></div>}

      <LeaveDialog address={leaving} onClose={() => setLeaving(undefined)} onOpen={(address) => { log("onOpen", `${address}（示例不会真的打开）`); setLeaving(undefined); }} onTrust={(name) => log("onTrust", name)} />
      <SharePanel open={sharing} onClose={() => setSharing(false)} title={artifact.title} value={share} onValue={setShare} latest={host.latest?.number ?? 1} />
      <ExportDialog open={exporting} onClose={() => setExporting(false)} name={artifact.title} formats={formats(paged)} places={exportPlaces} job={job}
        onExport={(request) => { void runExport(request.format, request.name); }} onCancel={() => { log("onCancel"); cancelled.current = true; setJob(undefined); }} onReset={() => setJob(undefined)}
        doneActions={job?.status === "done" && <Button variant="solid" icon="download" onClick={() => saveFile(job.file, sourceOf(content), paged ? "text/html" : "text/plain")}>存到这台电脑</Button>} />
      <SaveAsDialog open={saving} onClose={() => setSaving(false)} name={artifact.title} extension={paged ? "html" : "txt"} places={savePlaces} defaultPlace="mine"
        onCheck={async (name, place) => { await wait(180); return saved.current.has(`${place}/${name}`) ? "昨天 21:40 存的，6 KB" : undefined; }}
        onSave={async (request) => { log("onSave", `${request.place}/${request.name}${request.conflict ? `，${request.conflict}` : ""}`); await wait(500); saved.current.add(`${request.place}/${request.name}`); }} />
    </div>
  );
}

/** 文档由应用自己画。选中文字后的工具条、批注、修改请求照样能用。 */
function Reader({ blocks, enabled, onAsk, onQuote }: { blocks: readonly Block[]; enabled: boolean; onAsk: LocalHost["ask"]; onQuote: (target: ContentTarget) => void }) {
  const box = useRef<HTMLElement>(null);
  const [selection, clear] = useTextSelection(box, enabled);
  const target = useMemo((): ContentTarget | undefined => {
    if (!selection) return undefined;
    const block = selection.element?.closest<HTMLElement>("[data-block]");
    return { id: newId("text"), kind: "text", label: block ? `第 ${Number(block.dataset.block) + 1} 段` : "几段文字", text: selection.text, ...(block?.dataset.block ? { locator: block.dataset.block } : {}) };
  }, [selection]);
  return (
    <div className="du-artifacts-demo-reader">
      <article ref={box}>
        {blocks.map((block, at) => block.role === "title" ? <h1 key={at} data-block={at}>{block.text}</h1> : block.role === "heading" ? <h2 key={at} data-block={at}>{block.text}</h2> : <p key={at} data-block={at}>{block.text}</p>)}
      </article>
      {selection && target && <SelectionAsk key={target.id} target={target} rect={selection.rect} actions={quick.slice(0, 2)} onAsk={onAsk} onQuote={onQuote} onClose={clear} />}
    </div>
  );
}

function VersionLook({ content, title }: { content: Content | undefined; title: string }) {
  if (content?.html !== undefined) return <PreviewFrame html={content.html} title={title} />;
  return <Reader blocks={content?.blocks ?? []} enabled={false} onAsk={() => undefined} onQuote={() => undefined} />;
}

/** 逐行对照，只为示例写的最简单的一种。应用里请换成开发目录的差异组件。 */
function SharePanel({ open, onClose, title, value, onValue, latest }: { open: boolean; onClose: () => void; title: string; value: ShareState; onValue: (next: ShareState) => void; latest: number }) {
  const log = useLog();
  const people = value.people ?? [];
  return (
    <ShareDialog open={open} onClose={onClose} title={title} value={value} latest={latest}
      audiences={["private", "people", { value: "team", disabledReason: "示例没有团队" }, "link", "public"]}
      warning="页面里有一个指向外部网站的链接，对方也能点开。"
      onChange={async (change) => {
        log("onChange", JSON.stringify(change));
        await wait(350);
        const next = { ...value, ...change };
        onValue(next.audience === "private" ? { ...next, url: undefined } : { ...next, url: value.url ?? "https://share.example/a/hike-7f3k", publishedAt: value.publishedAt ?? Date.now(), version: next.follow === "fixed" ? value.version ?? latest : latest });
      }}
      onUpdate={async () => { log("onUpdate"); await wait(400); onValue({ ...value, version: latest, publishedAt: Date.now() }); }}
      onInvite={async (who, role) => {
        log("onInvite", who);
        await wait(400);
        if (people.some((person) => person.name === who)) throw new Error(`已经邀请过${who}了`);
        onValue({ ...value, people: [...people, { id: newId("person"), name: who, kind: "person", role, pending: true }] });
      }}
      onRole={(person, role) => { log("onRole", `${person.name}：${role}`); onValue({ ...value, people: people.map((item) => (item.id === person.id ? { ...item, role } : item)) }); }}
      onRemovePerson={(person) => { log("onRemovePerson", person.name); onValue({ ...value, people: people.filter((item) => item.id !== person.id) }); }}
      embedCode={(url) => `<iframe src="${url}/embed" title="${title}" width="720" height="560" loading="lazy"></iframe>`}
      onOpenLink={(url) => log("onOpenLink", `${url}（示例地址，不会打开）`)} />
  );
}
