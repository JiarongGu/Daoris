/*
  十几段对话来回切：等你的先看到，搜到哪一句就停在哪一句，没发的话和看到的地方各归各的，后台的事在右边看得见。
  界面全部来自组件库。这里只接事件：列表怎么整理交给 arrangeConversations，会话怎么往下走写在 story.ts。
*/
import { useDeferredValue, useEffect, useMemo, useRef, useState, type RefObject } from "react";
import {
  ConversationDetails, ConversationList, DetailCard, arrangeConversations, plainListView, seekEntries, useConversationDrafts,
  type ConversationCorner, type ConversationListHandle, type ConversationListProps, type ConversationPlace,
} from "../../../src/conversation/index.ts";
import { Banner, newId } from "../../../src/foundation/index.ts";
import { Workspace, useWorkspace } from "../../../src/navigation/index.ts";
import { draftText, isBlank, type PromptDraft } from "../../../src/prompt/index.ts";
import { Chat, type Landing } from "./Chat.tsx";
import { firstDrafts, firstWorld, type Talk } from "./data.ts";
import { BigPanel, panelOf, PaperPanel, type Paper } from "./Panels.tsx";
import { answered, beat, followed, permitted, reply, row, say, withJob, halted } from "./story.ts";
import "./sessions.css";

const none: PromptDraft = [];
const wait = (ms: number) => new Promise<void>(done => setTimeout(done, ms));

/** 侧栏盖在对话上时，选好一段就让开。 */
function Talks({ onOpen, onCreate, ...rest }: ConversationListProps) {
  const { leave } = useWorkspace()!;
  return <ConversationList {...rest} onOpen={(id, how) => { leave(); onOpen(id, how); }} onCreate={where => { leave(); onCreate?.(where); }} />;
}

interface BesideProps {
  talk: Talk;
  folded: string[];
  onFolded: (folded: string[]) => void;
  onEntry: (entry: string) => void;
  onOrigin: () => void;
  onPanels: (change: { panels?: string[]; big?: string }) => void;
  onReconnect: () => Promise<void>;
  onStopWork: (id: string) => Promise<void>;
  onRestartWork: (id: string) => Promise<void>;
  onDismissWork: (id: string) => void;
  paper?: Paper;
  onPaperClose: () => void;
}

/** 右边：环境、改动、后台，加一张这个应用自己的卡。放大的面板也占这个位置。 */
function Beside({ talk, folded, onFolded, onEntry, onOrigin, onPanels, paper, onPaperClose, ...work }: BesideProps) {
  const { leave, inspector } = useWorkspace()!, big = talk.jobs.find(({ id }) => id === talk.big), shut = (id: string) => talk.panels.filter(one => one !== id);
  const show = (entry: string) => { leave(); onEntry(entry); };
  // 放大的面板收走时，手里的焦点留在这一栏。
  const box = useRef<HTMLDivElement>(null), was = useRef(talk.big);
  useEffect(() => { if (was.current && !talk.big && document.activeElement === document.body) box.current?.focus({ preventScroll: true }); was.current = talk.big; }, [talk.big]);
  if (paper) return <PaperPanel paper={paper} onClose={onPaperClose} />;
  if (big) return <BigPanel job={big} onMinimize={() => onPanels({ big: undefined })} onClose={() => onPanels({ big: undefined, panels: shut(big.id) })} />;
  return <div ref={box} tabIndex={-1} className="sessions-beside"><ConversationDetails environment={talk.environment} changes={talk.changes} work={talk.jobs} folded={folded} onFoldedChange={onFolded} onClose={() => inspector.setOpen(false)}
    panels={talk.jobs.filter(({ id }) => talk.panels.includes(id)).map(panelOf)} onRestorePanel={id => onPanels({ big: id })} onClosePanel={id => onPanels({ panels: shut(id) })}
    onFact={() => { leave(); onOrigin(); }} onOpenChange={path => { const made = talk.changes?.files.find(file => file.path === path); if (made) show(made.entry); }}
    onOpenWork={id => onPanels({ big: id, panels: [...shut(id), id] })} {...work}>
    {!!talk.decided?.length && <DetailCard id="decided" title="定下来的事" icon="check" aside={`${talk.decided.length} 件`}>
      <ul className="sessions-decided">{talk.decided.map(({ text, entry }) => <li key={entry + text}><button type="button" onClick={() => show(entry)}>{text}</button></li>)}</ul>
    </DetailCard>}
  </ConversationDetails></div>;
}

/** 不用鼠标也能换：上一段、下一段、下一个等你的、去搜索。 */
function useKeys(list: RefObject<ConversationListHandle | null>) {
  const sidebar = useWorkspace()!.sidebar;
  useEffect(() => {
    const press = (event: KeyboardEvent) => {
      if (!event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.defaultPrevented) return;
      if (event.code === "PageUp") list.current?.step(-1);
      else if (event.code === "PageDown") list.current?.step(1);
      else if (event.code === "KeyJ") list.current?.nextWaiting();
      else if (event.code === "KeyK") { sidebar.setOpen(true); requestAnimationFrame(() => list.current?.search()); }
      else return;
      event.preventDefault();
    };
    window.addEventListener("keydown", press);
    return () => window.removeEventListener("keydown", press);
  }, [list, sidebar]);
}
function Keys({ list, asked }: { list: RefObject<ConversationListHandle | null>; asked: number }) {
  const { sidebar } = useWorkspace()!;
  useKeys(list);
  // 对话里没找到，改到列表里找。
  useEffect(() => { if (!asked) return; sidebar.setOpen(true); const frame = requestAnimationFrame(() => list.current?.search()); return () => cancelAnimationFrame(frame); }, [asked]);
  return null;
}

export default function Demo() {
  const [world, setWorld] = useState(firstWorld), [current, setCurrent] = useState("tide"), [landing, setLanding] = useState<Landing>(), [view, setView] = useState(plainListView), [query, setQuery] = useState("");
  const [open, setOpen] = useState(true), [folded, setFolded] = useState<string[]>([]), [corner, setCorner] = useState<ConversationCorner>("bottom-right"), [paper, setPaper] = useState<Paper>(), [widened, setWidened] = useState(0);
  const [first] = useState(() => Object.fromEntries(Object.entries(firstDrafts).map(([id, text]) => [id, [text] as PromptDraft]))), drafts = useConversationDrafts<PromptDraft>({ initial: first, blank: isBlank });
  const list = useRef<ConversationListHandle>(null), here = useRef(current), due = useRef(new Map<string, ReturnType<typeof setTimeout>>());
  here.current = current;
  const { talks, sections } = world, talk = talks.find(({ id }) => id === current) ?? talks[0]!;

  const change = (id: string, how: (talk: Talk) => Talk) => setWorld(old => ({ ...old, talks: old.talks.map(one => one.id === id ? how(one) : one) }));
  const many = (ids: string[], how: (talk: Talk) => Talk) => setWorld(old => ({ ...old, talks: old.talks.map(one => ids.includes(one.id) ? how(one) : one) }));
  /** 过一会儿再接下文。那时人在不在这段对话里，决定算不算没看过。 */
  const later = (id: string, how: (talk: Talk, here: boolean) => Talk, ms = 2400) => {
    clearTimeout(due.current.get(id));
    due.current.set(id, setTimeout(() => { due.current.delete(id); const seen = here.current === id; change(id, talk => how(talk, seen)); }, ms));
  };
  useEffect(() => { const timers = due.current; return () => { timers.forEach(clearTimeout); timers.clear(); }; }, []);
  useEffect(() => { const timer = setInterval(() => setWorld(old => beat(old, here.current)), 2200); return () => clearInterval(timer); }, []);

  // 打开就算看过。没看过的那条线留到离开时再收，读的时候还找得到。
  const go = (id: string, entry?: string, place?: ConversationPlace) => {
    setWorld(old => ({ ...old, talks: old.talks.map(one => one.id === id ? { ...one, unread: 0 } : one.id === current && one.unreadFrom && !one.unread ? { ...one, unreadFrom: undefined } : one) }));
    setCurrent(id);
    setLanding({ talk: id, entry, place });
    setPaper(undefined);
  };
  /** 取一段对话更早的内容。同时要几次，也只取一次。 */
  const fetching = useRef(new Map<string, Promise<void>>());
  const past = (id: string) => {
    const going = fetching.current.get(id) ?? (async () => {
      change(id, one => ({ ...one, loading: true }));
      await wait(700);
      change(id, one => ({ ...one, entries: [...one.past ?? [], ...one.entries], past: undefined, loading: false }));
      fetching.current.delete(id);
    })();
    fetching.current.set(id, going);
    return going;
  };
  const openPaper = (place: ConversationPlace) => {
    const entry = talk.entries.find(({ id }) => id === place.entry), file = entry?.kind === "message" ? entry.message.attachments?.find(({ id }) => place.part?.startsWith(`attachment/${id}`)) : undefined;
    if (file) { setPaper({ file, place }); setOpen(true); }
  };
  const create = ({ section, project }: { section?: string; project?: string } = {}, from = talks) => {
    const blank = from.find(one => !one.entries.length && !drafts.ids.has(one.id)), id = blank?.id ?? newId("talk"), at = Date.now();
    setWorld(old => ({ ...old, talks: blank ? old.talks.map(one => one === blank ? { ...one, at, section, project } : one) : [{ id, title: "", at, state: "idle", helper: talk.helper, entries: [], jobs: [], panels: [], section, project }, ...old.talks] }));
    go(id);
  };
  const fork = (id: string) => {
    const from = talks.find(one => one.id === id)!, next = newId("talk"), at = Date.now();
    const environment = { ...from.environment ?? { name: "这台电脑" }, facts: [...from.environment?.facts?.filter(fact => fact.id !== "from") ?? [], { id: "from", label: "分自", value: from.title, icon: "branch" as const, openable: true }] };
    setWorld(old => ({ ...old, talks: [{ id: next, title: `${from.title}，另一种`, at, state: "idle", helper: from.helper, project: from.project, section: from.section, environment, origin: id, jobs: [], panels: [], entries: [{ id: `${next}-0`, kind: "step", at, title: `从“${from.title}”分出，前面说过的都记得` }] }, ...old.talks] }));
    go(next);
  };
  const archive = (ids: string[], archived: boolean) => many(ids, one => ({ ...one, archived, pinned: archived ? false : one.pinned }));
  const remove = (ids: string[]) => {
    const left = talks.filter(({ id }) => !ids.includes(id));
    for (const id of ids) { clearTimeout(due.current.get(id)); due.current.delete(id); drafts.set(id, undefined); }
    setWorld(old => ({ ...old, talks: old.talks.filter(({ id }) => !ids.includes(id)) }));
    if (!left.length) create({}, left); else if (ids.includes(current)) go((left.find(one => !one.archived) ?? left[0]!).id);
  };

  const items = useMemo(() => talks.map(one => { const draft = one.id !== current ? drafts.of(one.id) : undefined; return row(one, draft && draftText(draft)); }), [talks, current, drafts]);
  const wanted = useDeferredValue(query), hits = useMemo(() => wanted.trim() ? seekEntries(talks.map(({ id, past = [], entries }) => ({ id, entries: [...past, ...entries] })), wanted) : [], [talks, wanted]);

  return (
    <div className="sessions">
      <Workspace banner={<Banner icon="info">本地演示 · Alt+PageUp / PageDown 换会话，Alt+J 去下一个等你的，Alt+K 搜索。对话和后台任务都是模拟的。</Banner>}
        sidebarRoom={{ default: 272, min: 220 }} sidebar={<Talks ref={list} items={items} current={current} sections={sections} view={view} onViewChange={setView} preview="active" query={query} onQueryChange={setQuery} hits={hits} searching={wanted !== query}
          onOpen={(id, { entry, hit }) => go(id, entry, hit?.place)} onCreate={where => create(where)} onRename={(id, title) => change(id, one => ({ ...one, title }))} onPin={(id, pinned) => change(id, one => ({ ...one, pinned, rank: undefined }))}
          onUnread={(ids, unread) => many(ids, one => ({ ...one, unread: unread ? Math.max(1, one.unread ?? 0) : 0, unreadFrom: unread ? one.unreadFrom : undefined }))} onArchive={archive} onDelete={remove}
          onArrange={how => setWorld(old => { const next = arrangeConversations(old.talks, old.sections, how); return { talks: next.items, sections: next.sections }; })}
          menu={({ id }) => [{ id: "fork", label: "分出一段新的", icon: "branch", onSelect: () => fork(id) }]} />}
        inspectorOpen={open} onInspectorOpenChange={setOpen} inspectorRoom={{ default: 312, min: 260, max: 620 }}
        inspector={<Beside key={current} paper={paper} onPaperClose={() => setPaper(undefined)} talk={talk} folded={folded} onFolded={setFolded} onEntry={entry => setLanding({ talk: current, entry })} onOrigin={() => { if (talks.some(({ id }) => id === talk.origin)) go(talk.origin!); }} onPanels={next => change(current, one => ({ ...one, ...next }))}
          onReconnect={async () => {
            const place = (state: "connecting" | "ready") => change(current, one => ({ ...one, environment: one.environment && { ...one.environment, state, problem: state === "connecting" ? "正在叫醒它。" : undefined } }));
            place("connecting"); await wait(1400); place("ready");
          }}
          onStopWork={async id => { change(current, one => withJob(one, id, { phase: "stopping" })); await wait(700); change(current, one => withJob(one, id, { phase: "stopped", endedAt: Date.now(), now: "你停下的" })); }}
          onRestartWork={async id => {
            await wait(500);
            if (talk.environment?.state && talk.environment.state !== "ready") throw new Error(`${talk.environment.name}还没连上，先重新连接。`);
            change(current, one => withJob(one, id, { phase: "running", startedAt: Date.now(), endedAt: undefined, problem: undefined, now: undefined, progress: one.jobs.find(job => job.id === id && job.phase === "done")?.progress ? { done: 0, total: one.jobs.find(job => job.id === id)!.progress!.total } : one.jobs.find(job => job.id === id)?.progress }));
          }}
          onDismissWork={id => change(current, one => ({ ...one, jobs: one.jobs.filter(job => job.id !== id), panels: one.panels.filter(panel => panel !== id) }))} />}>
        <Keys list={list} asked={widened} />
        <Chat talk={talk} landing={landing} draft={drafts.of(current) ?? none} corner={corner} onCorner={setCorner} onDraft={draft => drafts.set(current, draft)} onRename={title => change(current, one => ({ ...one, title }))} onUnarchive={() => archive([current], false)}
          onSend={text => { change(current, one => say(one, text)); later(current, reply); }}
          onStop={() => { clearTimeout(due.current.get(current)); due.current.delete(current); change(current, halted); }}
          onAnswer={(id, answer) => { change(current, one => answered(one, id, answer)); later(current, (one, seen) => followed(one, one.outcomes?.[answer.delegated ? "two" : answer.options[0] ?? ""] ?? { text: "照你说的办。" }, seen)); }}
          onPermission={(id, answer) => { change(current, one => permitted(one, id, answer)); later(current, (one, seen) => followed(one, one.outcomes?.[answer.effect] ?? { text: "知道了。" }, seen), 1200); }}
          onPast={() => past(current)} onPaper={openPaper} onWiden={text => { setQuery(text); setWidened(n => n + 1); }}
          onRestore={big => change(current, one => ({ ...one, big }))} onMinimize={() => change(current, one => ({ ...one, big: undefined }))} onClosePanel={panel => change(current, one => ({ ...one, panels: one.panels.filter(id => id !== panel) }))}
          menu={[
            { id: "find", label: "在列表里找到它", icon: "search", onSelect: () => list.current?.reveal(current) },
            { id: "pin", label: talk.pinned ? "取消置顶" : "置顶", icon: "pin", onSelect: () => change(current, one => ({ ...one, pinned: !one.pinned, rank: undefined })) },
            { id: "unread", label: "标为未读", icon: "circleDot", onSelect: () => change(current, one => ({ ...one, unread: 1 })) },
            { id: "fork", label: "分出一段新的", icon: "branch", apart: true, onSelect: () => fork(current) },
            { id: "archive", label: talk.archived ? "取消归档" : "归档", icon: "archive", onSelect: () => archive([current], !talk.archived) },
          ]} />
      </Workspace>
    </div>
  );
}
