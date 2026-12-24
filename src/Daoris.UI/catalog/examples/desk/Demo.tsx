/*
  直接进到正在做的一件事：四家的助手分在四段对话里，一起写一份给馆长的建议。
  建议书正写到第 2 版，后台在补录客流，费用停在一个要人回答的问题上。报告里的每个编号都能点到另一段对话的原话或原表，回来时还停在刚才那一行。
  界面全部来自组件库。这里只接三样：把每段对话里的交付交给产出面板，记住走过的路，按拍放出 story.ts 里写好的经过。
*/
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { arrangeConversations, ConversationList, seekEntries, type ConversationFlowHandle, type ConversationListItem, type ConversationListProps } from "../../../src/conversation/index.ts";
import { downloadCsv } from "../../../src/data/index.ts";
import { createToaster, IconButton, ToastProvider, useLatest } from "../../../src/foundation/index.ts";
import { HistoryButtons, isMac, StatusBar, StatusItem, TitleBar, useWorkspace, Workspace } from "../../../src/navigation/index.ts";
import { OutputLayout, outputsFromConversation, OutputsProvider, type OutputItem, type OutputsView } from "../../../src/outputs/index.ts";
import { draftText, type PromptQuote } from "../../../src/prompt/index.ts";
import { Chat, type Landing, type Origin } from "./Chat.tsx";
import { TracingContext, type SavedFile, type Tracing } from "./Pages.tsx";
import { baseOf, citedIn, pathOf, placeOf } from "./proposal.ts";
import { behindLane, behindOf, change, create, deliveries, fileOf, firstDesk, isMoving, open, pause, questionOf, resume, stateOf, talkOf, tick, type Desk, type Talk } from "./story.ts";
import "./desk.css";

interface Stop { talk: string; origin?: Origin }

/** 打开时每段对话先看哪一份。窄的时候先看对话，产出从顶上的按钮进去。 */
const firstReading: Record<string, string> = { proposal: "proposal-2", flow: "flow-1", voices: "voices" };
const startView = (session: string): Partial<OutputsView> => ({ placement: firstReading[session] && window.innerWidth >= 1040 ? "side" : "closed", reading: firstReading[session] });

function save({ name, text }: SavedFile) {
  if (name.endsWith(".csv")) { downloadCsv(name, text); return; }
  const link = document.createElement("a"), url = URL.createObjectURL(new Blob([text], { type: "text/plain;charset=utf-8" }));
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function rowOf(desk: Desk, talk: Talk): ConversationListItem {
  const state = stateOf(desk, talk), last = talk.entries.findLast(entry => entry.kind === "message"), draft = talk.id === desk.here ? "" : draftText(talk.words).trim() || talk.quotes[0]?.text;
  return { ...talk, state, background: behindOf(desk, talk), now: state === "needs-you" ? questionOf(talk)?.title : talk.now, preview: last?.kind === "message" ? last.message.text : undefined, draft: !!draft, draftText: draft || undefined };
}

/** 侧栏盖在对话上时，选好一段就让开。 */
function Talks({ onOpen, onCreate, ...props }: ConversationListProps) {
  const { leave } = useWorkspace()!;
  return <ConversationList {...props} onOpen={(id, how) => { leave(); onOpen(id, how); }} onCreate={where => { leave(); onCreate?.(where); }} />;
}
function SidebarButton() {
  const { sidebar } = useWorkspace()!;
  return <IconButton size="sm" icon="panelLeft" label={sidebar.open ? "收起对话列表" : "打开对话列表"} hintSide="bottom" onClick={sidebar.toggle} />;
}

function Work({ onRestart }: { onRestart: () => void }) {
  const [desk, setDesk] = useState(firstDesk), [trail, setTrail] = useState<{ stops: Stop[]; at: number }>({ stops: [{ talk: "proposal" }], at: 0 }), [landing, setLanding] = useState<Landing>(), [query, setQuery] = useState("");
  const [toaster] = useState(createToaster), flow = useRef<ConversationFlowHandle>(null), told = useRef(0);
  const { here, talks, sections, news, written } = desk, talk = talkOf(desk, here), moving = isMoving(desk);

  useEffect(() => {
    if (!moving) return;
    const timer = setInterval(() => setDesk(tick), 70);
    return () => clearInterval(timer);
  }, [moving]);

  /* 走到哪里都记一站。顺着引用去的那一站还记着从哪里来。 */
  const show = (id: string, where: Omit<Landing, "talk">) => { setDesk(now => open(now, id)); setLanding({ talk: id, ...where }); };
  const push = (stop: Stop) => setTrail(({ stops, at }) => { const next = [...stops.slice(0, at + 1), stop].slice(-40); return { stops: next, at: next.length - 1 }; });
  const go = (id: string, entry?: string) => { if (id !== here) push({ talk: id }); show(id, entry ? { entry } : { settle: true }); };
  const step = (at: number) => { const stop = trail.stops[at]; if (stop) { setTrail({ ...trail, at }); show(stop.talk, { settle: true }); } };
  const visit = useLatest((path: string) => {
    let place = placeOf(path);
    try { place ??= placeOf(decodeURI(path)); } catch { /* 不是编码过的路径，当作不认识。 */ }
    if (!place) { toaster.show(`示例里没有“${path}”`); return; }
    const { talk: id, name, entry, output, version } = place;
    if (id !== here) push({ talk: id, origin: { talk: here, name } });
    show(id, { entry, output, version });
  });
  const carry = (quote: PromptQuote) => {
    setDesk(now => change(now, "proposal", one => ({ ...one, quotes: [...one.quotes.filter(({ id }) => id !== quote.id), quote] })));
    if (here !== "proposal") push({ talk: "proposal", origin: { talk: here, name: "刚带来的材料" } });
    show("proposal", { settle: true });
  };

  const keys = useLatest((event: KeyboardEvent) => {
    const way = isMac() ? event.metaKey && !event.altKey && (event.key === "[" ? -1 : event.key === "]" ? 1 : 0) : event.altKey && !event.ctrlKey && !event.metaKey && (event.key === "ArrowLeft" ? -1 : event.key === "ArrowRight" ? 1 : 0);
    if (!way || event.defaultPrevented) return;
    event.preventDefault();
    step(trail.at + way);
  });
  useEffect(() => { window.addEventListener("keydown", keys); return () => window.removeEventListener("keydown", keys); }, [keys]);

  // 别处做完或停下来等人时说一声，按一下就过去。
  useEffect(() => {
    for (const { id, title, description, path } of news.slice(told.current)) toaster.show({ id: `desk-${id}`, title, description, tone: questionPaths.has(path) ? "warning" : "success", action: { label: "去看", onPress: () => visit(path) } });
    told.current = news.length;
  }, [news, toaster, visit]);

  const { items, turns } = useMemo(() => {
    const each = talks.map(({ id, entries }) => outputsFromConversation(id, entries, deliveries));
    return { items: each.flatMap(one => one.items), turns: each.flatMap(one => one.turns) };
  }, [talks]);
  const citedBy = useCallback((path: string) => { const base = baseOf(path), at = written.findLastIndex(facts => citedIn(facts).has(base)); return at < 0 ? undefined : at + 1; }, [written]);
  const tracing = useMemo<Tracing>(() => ({ visit, citedBy }), [visit, citedBy]);
  const hits = useMemo(() => query.trim() ? seekEntries(talks, query) : undefined, [talks, query]);
  const quoteOf = (item: OutputItem): PromptQuote => ({ id: pathOf(item) ?? `${item.session}/${item.id}`, text: item.note ? `${item.title}，${item.note}` : item.title, from: item.version ? `第 ${item.version} 版` : talkOf(desk, item.session).title });

  const waiting = talks.filter(one => stateOf(desk, one) === "needs-you"), behind = items.filter(item => item.background && item.state === "running");
  const nextWaiting = waiting.find(({ id }) => id !== here) ?? waiting[0];
  return (
    <ToastProvider controller={toaster}>
      <div className="desk">
        <TracingContext value={tracing}>
          <Workspace sidebarRoom={{ default: 256 }}
            titleBar={<TitleBar platform="web" title="南塘图书馆，延时开放试点" leading={<><SidebarButton /><HistoryButtons places={trail.stops.map(stop => ({ id: stop.talk, label: talkOf(desk, stop.talk).title || "新对话", icon: "chat" }))} index={trail.at} onGo={step} /></>}
              trailing={<IconButton size="sm" icon="refresh" label="从头再看一遍" hintSide="bottom" onClick={onRestart} />} />}
            sidebar={<Talks items={talks.map(one => rowOf(desk, one))} current={here} preview="active" sections={sections} query={query} onQueryChange={setQuery} hits={hits} onOpen={(id, { entry }) => go(id, entry)}
              onCreate={() => { const { desk: next, id } = create(desk); setDesk(next); go(id); }}
              onRename={(id, title) => setDesk(now => change(now, id, one => ({ ...one, title })))} onPin={(id, pinned) => setDesk(now => change(now, id, one => ({ ...one, pinned })))}
              onUnread={(ids, unread) => setDesk(now => ({ ...now, talks: now.talks.map(one => ids.includes(one.id) ? { ...one, unread: unread ? 1 : 0 } : one) }))}
              onArchive={(ids, archived) => setDesk(now => ({ ...now, talks: now.talks.map(one => ids.includes(one.id) ? { ...one, archived } : one) }))}
              onArrange={how => setDesk(now => { const next = arrangeConversations(now.talks, now.sections, how); return { ...now, talks: next.items, sections: next.sections }; })} />}
            statusBar={<StatusBar
              start={<>
                {nextWaiting && <StatusItem icon="help" tone="accent" onClick={() => visit(nextWaiting.id === "cost" ? "费用/值守" : "建议书/闭馆")}>{waiting.length} 件事等你答复</StatusItem>}
                {behind.map(item => <StatusItem key={item.id} icon="layers" onClick={() => visit("客流/补录")}>后台：{item.title}</StatusItem>)}
              </>} end={<StatusItem>离线示例，内容都是编的</StatusItem>} />}>
            <OutputsProvider session={here} items={items} turns={turns} startView={startView}
              onReveal={item => flow.current?.toEntry(item.entry ?? item.turn, { mark: true, focus: true }) ?? false}
              onStop={item => setDesk(now => pause(now, item.background ? behindLane : item.session))} onRetry={item => setDesk(now => resume(now, item.background ? behindLane : item.session))}
              onSave={item => { const file = fileOf(desk, item); if (!file) throw new Error("这一项没有可以存下来的内容"); save(file); }}
              onQuote={item => setDesk(now => change(now, item.session, one => ({ ...one, quotes: [...one.quotes.filter(({ id }) => id !== quoteOf(item).id), quoteOf(item)] })))}
              menu={item => {
                const path = pathOf(item), version = path && item.session !== "proposal" ? citedBy(path) : undefined;
                return [!!path && item.session !== "proposal" && { id: "carry", label: "带去写建议书", icon: "arrowRight", onSelect: () => carry(quoteOf(item)) }, version !== undefined && { id: "cited", label: `建议书第 ${version} 版引用了它`, icon: "link", onSelect: () => visit(`建议书@${version}`) }];
              }}>
              <OutputLayout defaultWidth={560} narrowAt={720}>
                <Chat desk={desk} talk={talk} flow={flow} landing={landing} origin={trail.stops[trail.at]?.origin} onReturn={() => step(trail.at - 1)} onOpen={go} onCarry={carry} onChange={setDesk} onSay={words => toaster.show(words)} />
              </OutputLayout>
            </OutputsProvider>
          </Workspace>
        </TracingContext>
      </div>
    </ToastProvider>
  );
}
const questionPaths = new Set(["费用/值守", "建议书/闭馆"]);

export default function Demo() {
  const [round, setRound] = useState(0);
  return <Work key={round} onRestart={() => setRound(round + 1)} />;
}
