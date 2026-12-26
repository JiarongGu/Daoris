import { useEffect, useMemo, useRef, useState } from "react";
import { Button, IconButton } from "../core/foundation.ts";
import {
  AddressBar, AgentPointer, AnnotationLayer, AnnotationList, appendConsole, BrowserActivity, BrowserTabs, BrowserWorkbench, ConsolePanel, ControlBanner, DeviceBar, ElementInspector, LeaveDialog, NetworkPanel, PreviewFrame, RevisionComposer,
  RevisionList, ServerList, ShotStrip, SiteActionRequest, SitePlanRequest, SiteRuleList, ViewportFrame,
  type Annotation, type Area, type BrowserAction, type BrowserPanel, type BrowserTab, type ConsoleEntry, type ContentTarget, type ElementFacts, type NetworkEntry, type PreviewMessage, type PreviewHandle, type PreviewServer, type Revision,
  type Shot, type SiteAction, type SiteRule, type ViewportSize,
} from "../index.ts";
import { helper, me } from "./content.ts";
import { newId, useLog, wait } from "./Shell.tsx";
import { emptyBasket, home, known, orders, pageAt, supplies, type Basket } from "./sites.ts";

interface Tab extends BrowserTab { trail: readonly string[]; at: number }
const tabAt = (id: string, address: string, title: string): Tab => ({ id, address, title, trail: [address], at: 0 });

type Phase = "idle" | "plan" | "working" | "submit" | "pay" | "handed" | "done";

/* 助手照着这几步走。真正的应用里，这些由助手的事件推进。 */
const steps: readonly { kind: BrowserAction["kind"]; text: string; on?: string; typing?: string; change?: Partial<Basket> }[] = [
  { kind: "open", text: "打开进货的页面" },
  { kind: "read", text: "看了规格和价格：五百克 86 元", on: "main > h1" },
  { kind: "click", text: "点了“加入一份”", on: "#add", change: { added: true } },
  { kind: "type", text: "填上收货人和地址", on: "#name", typing: "林夏", change: { name: "林夏" } },
];

const asks: Readonly<Record<"submit" | "pay", SiteAction>> = {
  submit: {
    id: "ask-submit", kind: "submit", address: supplies, title: "提交这份订单", reason: "提交之后店家就能看到，付款是下一步。", by: helper, risk: "medium",
    fields: [{ label: "东西", value: "龙井茶 五百克 × 1" }, { label: "收货人", value: "林夏" }, { label: "地址", value: "山下路 12 号" }, { label: "会员口令", value: "tea-house-12", secret: true }],
  },
  pay: { id: "ask-pay", kind: "purchase", address: supplies, title: "为订单付款", reason: "用账号里存着的余额付。", by: helper, amount: "¥86.00", risk: "high" },
};

const requests = (address: string): NetworkEntry[] => [
  { id: newId("net"), method: "GET", address, status: 200, kind: "文档", bytes: 4210, milliseconds: 38 },
  { id: newId("net"), method: "GET", address: new URL("/style.css", address).href, status: 200, kind: "样式", bytes: 1840, milliseconds: 21 },
  { id: newId("net"), method: "GET", address: new URL("/api/stock", address).href, status: 503, kind: "数据", bytes: 96, milliseconds: 420 },
  { id: newId("net"), method: "GET", address: "https://fonts.example/tea.woff2", kind: "字体", error: "被预览的策略拦下" },
];

export function BrowserScene() {
  const log = useLog();
  const [tabs, setTabs] = useState<readonly Tab[]>([{ ...tabAt("t1", home, "山下小店"), pinned: false }, tabAt("t2", orders, "订单 · 山下小店")]);
  const [current, setCurrent] = useState("t1");
  const [reloads, setReloads] = useState(0);
  const [progress, setProgress] = useState(1);
  const [size, setSize] = useState<ViewportSize>();
  const [zoom, setZoom] = useState<number | "fit">("fit");
  const [showDevice, setShowDevice] = useState(false);
  const [panel, setPanel] = useState<string | null>("console");
  const [side, setSide] = useState<"agent" | "element" | "notes" | "rules" | null>("agent");
  const [console_, setConsole] = useState<readonly ConsoleEntry[]>([]);
  const [network, setNetwork] = useState<readonly NetworkEntry[]>(() => requests(home));
  const [servers, setServers] = useState<readonly PreviewServer[]>([
    { id: "shop", name: "小店", command: "npm run dev", address: home, status: "running" },
    { id: "mail", name: "寄信服务", command: "npm run mail", status: "failed", error: "端口 5174 已经被占用。" },
  ]);
  const [picking, setPicking] = useState(false);
  const [picked, setPicked] = useState<{ target: ContentTarget; facts: ElementFacts }>();
  const [chips, setChips] = useState<readonly ContentTarget[]>([]);
  const [asked, setAsked] = useState<readonly Revision[]>([]);
  const [notes, setNotes] = useState<readonly (Annotation & { page: string })[]>([]);
  const [activeNote, setActiveNote] = useState<string | null>(null);
  const [draft, setDraft] = useState<ContentTarget>();
  const [areas, setAreas] = useState<Readonly<Record<string, Area | undefined>>>({});
  const [shots, setShots] = useState<readonly Shot[]>([]);
  const [leaving, setLeaving] = useState<string>();
  const [rules, setRules] = useState<readonly SiteRule[]>([
    { id: "r1", host: "localhost", rule: "allow", lastUsed: Date.now() - 60_000 }, { id: "r2", host: "supplies.example", rule: "ask" }, { id: "r3", host: "bank.example", rule: "block", locked: true },
  ]);

  const [phase, setPhase] = useState<Phase>("plan");
  const [step, setStep] = useState(0);
  const [clicks, setClicks] = useState(0);
  const [basket, setBasket] = useState(emptyBasket);
  const [actions, setActions] = useState<readonly BrowserAction[]>([]);
  const [settled, setSettled] = useState<readonly SiteAction[]>([]);
  const frame = useRef<PreviewHandle>(null);

  const tab = tabs.find((item) => item.id === current) ?? tabs[0];
  const address = tab?.address ?? "about:blank";
  const serving = servers.some((server) => server.id === "shop" && server.status === "running");
  const { html, found } = useMemo(() => pageAt(address, serving, basket), [address, serving, basket]);
  const busy = phase === "working" || phase === "submit" || phase === "pay";
  const driven = tab?.id === "agent" && busy;
  const now = steps[step];

  const patch = (id: string, next: Partial<Tab>) => setTabs((old) => old.map((item) => (item.id === id ? { ...item, ...next } : item)));

  /* 进度条只是样子：页面就在本地，不需要真的去取。 */
  useEffect(() => {
    if (progress >= 1) return;
    const timer = setTimeout(() => setProgress((old) => Math.min(1, old + 0.24)), 90);
    return () => clearTimeout(timer);
  }, [progress]);

  const arrive = (id: string, to: string, trail: readonly string[], at: number) => {
    patch(id, { address: to, trail, at, title: known.find((page) => page.address === to)?.title ?? to });
    setProgress(0.1);
    setPicked(undefined); setDraft(undefined); setActiveNote(null); setPicking(false);
    if (/^https?:/u.test(to)) setNetwork(requests(to));
  };
  const go = (raw: string) => {
    if (!tab) return;
    let to = raw;
    try { to = new URL(raw, address === "about:blank" ? home : address).href; } catch { /* 不像地址，就照原样显示“没有这个页面” */ }
    log("onNavigate", to);
    arrive(tab.id, to, [...tab.trail.slice(0, tab.at + 1), to], tab.at + 1);
  };
  const walk = (by: number) => { const to = tab?.trail[tab.at + by]; if (tab && to) { log(by < 0 ? "onBack" : "onForward", to); arrive(tab.id, to, tab.trail, tab.at + by); } };
  const close = (id: string) => {
    log("onClose", tabs.find((item) => item.id === id)?.title);
    const index = tabs.findIndex((item) => item.id === id);
    const rest = tabs.filter((item) => item.id !== id);
    if (id === "agent" && busy) setPhase("idle");
    const left = rest.length > 0 ? rest : [tabAt(newId("t"), "about:blank", "新标签页")];
    setTabs(left);
    if (id === current) setCurrent((left[index] ?? left.at(-1))?.id ?? "");
  };
  const add = () => { log("onAdd"); const fresh = tabAt(newId("t"), "about:blank", "新标签页"); setTabs((old) => [...old, fresh]); setCurrent(fresh.id); };

  const onMessage = (event: PreviewMessage) => {
    if (event.type === "console") setConsole((old) => appendConsole(old, { id: newId("log"), level: event.level, text: event.text, at: Date.now() }));
    else if (event.type === "error") setConsole((old) => appendConsole(old, { id: newId("log"), level: "error", text: event.message, at: Date.now(), ...(event.source ? { source: event.source } : {}) }));
    else if (event.type === "areas") setAreas(event.areas);
    else if (event.type === "link") { const inside = known.some((page) => page.address === new URL(event.address, address).href); if (inside) go(event.address); else setLeaving(event.address); }
    else if (event.type === "pick") { log("onMessage · pick", event.target.locator); setPicking(false); setPicked({ target: event.target, facts: event.facts }); setSide("element"); }
    else if (event.type === "escape") setPicking(false);
  };

  /* ---- 助手自己走 ---- */
  useEffect(() => {
    if (phase !== "working" || !now) return;
    const timer = setTimeout(() => {
      if (now.kind === "click" || now.kind === "type") setClicks((old) => old + 1);
      if (now.change) setBasket((old) => ({ ...old, ...now.change }));
      setActions((old) => old.map((item) => (item.status === "running" ? { ...item, status: "done", at: Date.now() } : item)));
      if (step + 1 < steps.length) setStep(step + 1); else setPhase("submit");
    }, now.kind === "open" ? 900 : 1500);
    return () => clearTimeout(timer);
  }, [phase, step, now]);
  useEffect(() => {
    if (phase !== "working" || !now) return;
    setActions((old) => (old.some((item) => item.id === `step-${step}`) ? old : [...old, { id: `step-${step}`, kind: now.kind, text: now.text, status: "running", address: supplies }]));
  }, [phase, step, now]);

  const begin = () => {
    setBasket(emptyBasket); setActions([]); setSettled([]); setStep(0); setPhase("working"); setSide("agent");
    setTabs((old) => [...old.filter((item) => item.id !== "agent"), tabAt("agent", supplies, "茶叶进货（本地假页面）")]);
    setCurrent("agent"); setProgress(0.1);
  };
  const allow = async (action: SiteAction, allowance: string) => {
    log("onAllow", `${action.title}，${allowance}`);
    await wait(450);
    const paying = phase === "pay";
    setBasket((old) => ({ ...old, sent: true, paid: paying }));
    setSettled((old) => [...old, { ...action, status: "allowed", note: allowance === "once" ? "只这一次" : "这段对话里都可以" }]);
    setActions((old) => [...old, { id: action.id, kind: paying ? "click" : "submit", text: paying ? "付了 86 元" : "提交了订单", address: supplies, at: Date.now() }]);
    setPhase(paying ? "done" : "pay");
  };
  const deny = (action: SiteAction, reason: string) => {
    log("onDeny", reason || action.title);
    setSettled((old) => [...old, { ...action, status: "denied", ...(reason ? { note: reason } : {}) }]);
    setActions((old) => [...old, { id: action.id, kind: "submit", text: action.title, status: "denied", address: supplies, at: Date.now() }]);
    setPhase("done");
  };
  const stop = () => { log("onStop"); setActions((old) => old.map((item) => (item.status === "running" ? { ...item, status: "failed", error: "你让它停下了" } : item))); setPhase("idle"); };
  const pending = phase === "submit" || phase === "pay" ? asks[phase] : undefined;

  const pageNotes = notes.filter((note) => note.page === address);
  const marks = {
    ...Object.fromEntries(pageNotes.flatMap((note) => (note.target.locator ? [[note.id, note.target.locator]] : []))), ...(draft?.locator ? { draft: draft.locator } : {}),
    ...(tab?.id === "agent" && now?.on ? { pointer: phase === "submit" || phase === "pay" ? "#submit" : now.on } : {}),
  };
  const spot = areas.pointer;
  const setNote = (id: string, next: Partial<Annotation>) => setNotes((old) => old.map((note) => (note.id === id ? { ...note, ...next } : note)));
  const submit = (text: string, targets: readonly ContentTarget[]) => {
    const id = newId("ask");
    log("onSubmit", text);
    setAsked((old) => [{ id, text, targets: [...targets], status: "working", at: Date.now() }, ...old]);
    void wait(1300).then(() => setAsked((old) => old.map((item) => (item.id === id && item.status === "working" ? { ...item, status: "done", reply: "示例只记下了这条请求。接上助手后，它会去改源代码并重新载入。" } : item))));
  };
  const noteActs = {
    onResolve: (note: Annotation, resolved: boolean) => { log("onResolve", String(resolved)); setNote(note.id, { status: resolved ? "resolved" : "open" }); },
    onDelete: (note: Annotation) => { log("onDelete", note.text); setActiveNote(null); setNotes((old) => old.filter((item) => item.id !== note.id)); },
    onSend: (chosen: readonly Annotation[]) => { log("onSend", `${chosen.length} 条`); chosen.forEach((note) => setNote(note.id, { status: "sent" })); submit(chosen.map((note) => note.text).join("；"), chosen.map((note) => note.target)); setSide("element"); },
  };

  const errors = console_.reduce((sum, entry) => sum + (entry.level === "error" ? entry.count ?? 1 : 0), 0);
  const panels: BrowserPanel[] = [
    { id: "console", label: "控制台", icon: "terminal", count: errors || console_.length, ...(errors ? { tone: "danger" as const } : {}), render: () => <ConsolePanel entries={console_} onClear={() => { log("onClear"); setConsole([]); }} onSend={(chosen) => { log("onSend", `${chosen.length} 条控制台消息`); submit(chosen.map((entry) => entry.text).join("\n"), []); setSide("element"); }} /> },
    { id: "network", label: "网络", icon: "swap", count: network.length, render: () => <NetworkPanel entries={network} onClear={() => setNetwork([])} renderDetail={(entry) => <p className="du-artifacts-demo-detail">{entry.method} {entry.address}<br />这些记录是示例数据，没有真的发出请求。</p>} /> },
    {
      id: "servers", label: "服务", icon: "cpu",
      render: () => (
        <ServerList servers={servers} value={serving && address.startsWith("http://localhost:5173") ? "shop" : undefined} onOpen={(server) => { if (server.address) go(server.address); }} onLogs={(server) => { log("onLogs", server.name); setPanel("console"); }} onConfigure={() => log("onConfigure")}
          onStart={async (server) => {
            log("onStart", server.name);
            setServers((old) => old.map((item) => (item.id === server.id ? { ...item, status: "starting" } : item)));
            await wait(1100);
            setServers((old) => old.map((item) => (item.id === server.id ? { ...item, status: server.id === "mail" ? "failed" : "running" } : item)));
          }}
          onStop={async (server) => { log("onStop", server.name); await wait(300); setServers((old) => old.map((item) => (item.id === server.id ? { ...item, status: "stopped" } : item))); }}
          onRestart={async (server) => { log("onRestart", server.name); await wait(900); setReloads((old) => old + 1); }} />
      ),
    },
    { id: "shots", label: "画面", icon: "image", count: shots.length, render: () => <ShotStrip shots={shots} onOpen={(shot) => log("onOpen", shot.label)} onAttach={(shot) => { log("onAttach", shot.label); submit(`看看这张画面：${shot.label}`, []); setSide("element"); }} onDelete={(shot) => setShots((old) => old.filter((item) => item.id !== shot.id))} /> },
  ];

  const openSide = (next: typeof side) => setSide(side === next ? null : next);
  return (
    <div className="du-artifacts-demo-browser">
      <BrowserWorkbench panels={panels} panel={panel} onPanelChange={setPanel}
        tabs={(
          <BrowserTabs tabs={tabs.map((item) => ({ ...item, loading: item.id === current && progress < 1, controlled: item.id === "agent" && busy, waiting: item.id === "agent" && Boolean(pending) }))} value={current}
            onChange={(id) => { log("onChange", id); setCurrent(id); setPicked(undefined); setPicking(false); setDraft(undefined); setProgress(0.4); }} onClose={close} onAdd={add}
            menuFor={(item) => [
              { id: "pin", label: item.pinned ? "取消固定" : "固定", icon: "pin", onSelect: () => patch(item.id, { pinned: !item.pinned }) },
              { id: "copy", label: "再开一个", icon: "copy", onSelect: () => { const fresh = tabAt(newId("t"), item.address, item.title); setTabs((old) => [...old, fresh]); setCurrent(fresh.id); } },
              { type: "separator" }, { id: "others", label: "关掉其他的", icon: "close", disabledReason: tabs.length < 2 ? "只有这一个" : undefined, onSelect: () => { setTabs((old) => old.filter((other) => other.id === item.id)); setCurrent(item.id); if (item.id !== "agent") setPhase("idle"); } },
            ]} />
        )}
        address={(
          <AddressBar address={address} onNavigate={go} loading={progress < 1} progress={progress} canGoBack={(tab?.at ?? 0) > 0} canGoForward={(tab?.at ?? 0) < (tab?.trail.length ?? 1) - 1} onBack={() => walk(-1)} onForward={() => walk(1)}
            onReload={() => { log("onReload"); setReloads((old) => old + 1); setProgress(0.1); }} onStop={() => setProgress(1)} onHome={() => go(home)} suggestions={known} onOpenExternal={(to) => log("onOpenExternal", `${to}（示例不会打开）`)}
            security={!found && address !== "about:blank" ? "blocked" : address.startsWith("http://localhost") || address === "about:blank" ? "local" : "secure"} readOnlyReason={driven ? "助手正在用这个标签，接手之后才能改地址" : undefined}
            tools={(
              <>
                <IconButton icon="target" label={picking ? "结束点选" : "点选元素"} size="sm" pressed={picking} disabled={driven} onClick={() => { log("onMessage · pick", example.target.locator); setPicked(example); setSide("element"); }} />
                <IconButton icon="monitor" label="设备尺寸" size="sm" pressed={showDevice} onClick={() => { setShowDevice(!showDevice); if (showDevice) setSize(undefined); else setSize({ width: 390, height: 844, device: "phone" }); }} />
                <IconButton icon="image" label="留一张画面" size="sm" onClick={() => { setShots((old) => [{ id: newId("shot"), label: tab?.title ?? "画面", at: Date.now(), image: <Miniature html={html} /> }, ...old]); setPanel("shots"); }} />
                <IconButton icon="sparkle" label="助手" size="sm" pressed={side === "agent"} badge={Boolean(pending)} onClick={() => openSide("agent")} />
                <IconButton icon="chat" label="批注" size="sm" pressed={side === "notes"} badge={pageNotes.filter((note) => note.status !== "resolved").length || false} onClick={() => openSide("notes")} />
                <IconButton icon="shieldCheck" label="网站权限" size="sm" pressed={side === "rules"} onClick={() => openSide("rules")} />
              </>
            )} />
        )}
        banner={(
          <>
            {tab?.id === "agent" && phase !== "idle" && phase !== "plan" && (
              <ControlBanner actor={helper} state={phase === "handed" ? "handed" : phase === "done" ? "done" : pending ? "waiting" : "working"} doing={pending ? pending.title : phase === "working" ? now?.text : undefined}
                onTakeOver={() => { log("onTakeOver"); setPhase("handed"); }} onHandBack={() => { log("onHandBack"); setPhase(step + 1 < steps.length || !basket.name ? "working" : basket.sent ? "pay" : "submit"); }} onStop={stop} />
            )}
            {showDevice && <DeviceBar value={size} onChange={(next) => { log("onChange", next ? `${next.width} × ${next.height}` : "铺满"); setSize(next); }} zoom={zoom} onZoomChange={setZoom} />}
          </>
        )}
        side={side && (
          <div className="du-artifacts-demo-side">
            <header><strong>{{ agent: "助手", element: "元素与请求", notes: "批注", rules: "网站权限" }[side]}</strong><IconButton icon="close" label="收起" size="xs" onClick={() => setSide(null)} /></header>
            {side === "agent" && (
              <>
                {phase === "plan" && (
                  <SitePlanRequest plan={{ title: "去进货的网站订一份茶", steps: ["打开进货页面，核对价格", "加入一份，填好收货信息", "提交订单和付款之前各问你一次"], sites: [{ address: supplies, why: "下单的地方" }, { address: orders, why: "看看上次订了多少" }], avoids: ["不会改动会员资料", "不会替你存下支付方式"] }}
                    onApprove={async (sites) => { log("onApprove", sites.join("，")); await wait(300); begin(); }} onDeny={() => { log("onDeny"); setPhase("idle"); }} onEdit={() => log("onEdit")} />
                )}
                {settled.map((action) => <SiteActionRequest key={action.id} action={action} onAllow={allow} onDeny={deny} />)}
                {pending && <SiteActionRequest key={pending.id} action={pending} onAllow={allow} onDeny={deny} onTakeOver={() => { log("onTakeOver"); setPhase("handed"); }} />}
                {phase !== "plan" && <BrowserActivity actions={actions} />}
                {(phase === "idle" || phase === "done") && <div className="du-artifacts-demo-again"><Button size="sm" icon="refresh" onClick={() => { setPhase("plan"); setActions([]); setSettled([]); }}>从计划再来一遍</Button></div>}
              </>
            )}
            {side === "element" && (
              <>
                {picked
                  ? <ElementInspector target={picked.target} facts={picked.facts} onSelectPath={(locator) => { log("onSelectPath", locator); frame.current?.reveal(locator); }} onReveal={(target) => { if (target.locator) frame.current?.reveal(target.locator); }} onClose={() => setPicked(undefined)}
                      onAsk={(target) => { log("onAsk", target.label); setChips((old) => (old.some((item) => item.locator === target.locator) ? old : [...old, target])); }} onAnnotate={(target) => { log("onAnnotate", target.label); setDraft(target); }} onOpenSource={(target) => log("onOpenSource", target.locator)} />
                  : <p className="du-artifacts-demo-empty">打开地址栏右边的“点选元素”，再点页面上的一处。</p>}
                <div className="du-artifacts-demo-compose"><RevisionComposer targets={chips} onRemoveTarget={(id) => setChips((old) => old.filter((item) => item.id !== id))} onSubmit={(request) => { submit(request.text, request.targets); setChips([]); }} /></div>
                <RevisionList revisions={asked} onCancel={(revision) => setAsked((old) => old.map((item) => (item.id === revision.id ? { ...item, status: "cancelled" } : item)))} />
              </>
            )}
            {side === "notes" && <AnnotationList annotations={pageNotes} current={activeNote} onCurrentChange={(id) => { setActiveNote(id); const locator = pageNotes.find((note) => note.id === id)?.target.locator; if (locator) frame.current?.reveal(locator); }} {...noteActs} />}
            {side === "rules" && (
              <SiteRuleList rules={rules} onChange={(rule, next) => { log("onChange", `${rule.host}：${next}`); setRules((old) => old.map((item) => (item.id === rule.id ? { ...item, rule: next } : item))); }} onRemove={(rule) => { log("onRemove", rule.host); setRules((old) => old.filter((item) => item.id !== rule.id)); }}
                onAdd={(name) => { log("onAdd", name); if (rules.some((rule) => rule.host === name)) throw new Error(`${name}已经在里面了`); setRules((old) => [...old, { id: newId("rule"), host: name, rule: "ask" }]); }} />
            )}
          </div>
        )}>
        <ViewportFrame size={size} onSizeChange={setSize} zoom={zoom} controlled={driven && phase === "working"}
          overlay={(
            <>
              <AnnotationLayer annotations={pageNotes} areas={areas} current={activeNote} onCurrentChange={setActiveNote} draft={draft} draftArea={areas.draft} onCancelDraft={() => setDraft(undefined)}
                onSubmitDraft={(target, text) => { log("onSubmitDraft", text); setNotes((old) => [...old, { id: newId("bn"), page: address, target, text, by: me, at: Date.now(), status: "open" }]); setDraft(undefined); }}
                onReply={(note, text) => { log("onReply", text); setNote(note.id, { replies: [...(note.replies ?? []), { id: newId("r"), by: me, at: Date.now(), text }] }); }} {...noteActs} />
              {driven && <AgentPointer name={helper.name} clicks={clicks} typing={phase === "working" ? now?.typing : undefined} at={spot ? { x: spot.x + spot.width / 2, y: spot.y + spot.height / 2 } : { x: 0.5, y: 0.4 }} />}
            </>
          )}>
          <PreviewFrame ref={frame} html={html} title={`${tab?.title ?? "页面"}的画面`} reloads={reloads} picking={picking} marks={marks} onMessage={onMessage} />
        </ViewportFrame>
      </BrowserWorkbench>
      <LeaveDialog address={leaving} onClose={() => setLeaving(undefined)} onOpen={(to) => { log("onOpen", `${to}（示例不会打开）`); setLeaving(undefined); }} />
    </div>
  );
}

/** 点选要靠宿主放进页面的脚本，这里写死一处。 */
const example: { target: ContentTarget; facts: ElementFacts } = {
  target: { id: "example", kind: "element", label: "标题", text: "本周的茶", locator: "main > h1", area: { x: 0.08, y: 0.16, width: 0.4, height: 0.08 } },
  facts: { tag: "h1", id: "", classes: ["title"], width: 412, height: 46, role: "heading", styles: { color: "rgb(43, 42, 38)", "font-size": "32px", "font-weight": "650", "line-height": "46px" }, path: [{ label: "页面", locator: "body" }, { label: "主要内容", locator: "main" }, { label: "标题", locator: "main > h1" }] },
};

/** 同一页的缩小副本。应用里应当给真正的截图。 */
function Miniature({ html }: { html: string }) {
  return <span className="du-artifacts-demo-mini" inert><PreviewFrame html={html} title="缩小的画面" sandbox="" /></span>;
}
