// The window: its title bar and menus, the list on the left, the place in the middle and what stands beside it on the right.
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from "react";
import { canOpen, type Edit } from "../../bridge.ts";
import { useConversationSettings, type ConversationEntry, type ConversationFlowHandle, type ConversationListHandle } from "@daoris/ui/conversation";
import { Button, Center, Empty, ErrorState, Heading, IconButton, Loading, Row, Shortcut, Stack, StatusDot, Text, useTheme } from "@daoris/ui/foundation";
import { CommandPalette, Dialog, floating, HistoryButtons, Menu, Menubar, MenubarMenu, TitleBar, useCommands, useWorkspace, Workspace, type Command, type MenuEntryList, type PaletteSource, type WorkspaceView } from "@daoris/ui/navigation";
import { joinOutputs, OutputsProvider, withReplyOutputs, type OutputItem, type OutputsView } from "@daoris/ui/outputs";
import { whole } from "./core/calls.ts";
import { DeskContext, isUnread, titleOf, useDesk, type Desk, type Start, type Stop } from "./core/desk.ts";
import { keep, kept, useKept } from "./core/kept.ts";
import { makerName, usePeople } from "./core/people.ts";
import { madeIn, readResult } from "./core/results.ts";
import { stopTask, tasksIn } from "./core/tasks.tsx";
import { bridge, onNotice, now, showRoom, useStore, type Room } from "./core/store.ts";
import { entriesOf } from "./core/talk.ts";
import { useSay } from "./core/words.ts";
import { Beside } from "./parts/Beside.tsx";
import { Side } from "./parts/Side.tsx";
import { Home } from "./places/Home.tsx";
import { Inbox } from "./places/Inbox.tsx";
import { Members } from "./places/Members.tsx";
import { Settings } from "./places/Settings.tsx";
import { Talk } from "./places/Talk.tsx";

const same = (one: Stop, other: Stop) => JSON.stringify(one) === JSON.stringify(other);
/** The edits of the page's own menu are done where the person was writing before they opened it. */
function useEdits() {
  const wrote = useRef<HTMLElement>(null);
  useEffect(() => {
    const note = ({ target }: FocusEvent) => { if ((target as HTMLElement).matches("input, textarea, [contenteditable='true']")) wrote.current = target as HTMLElement; };
    document.addEventListener("focusin", note);
    return () => document.removeEventListener("focusin", note);
  }, []);
  return (what: Edit) => () => requestAnimationFrame(() => { wrote.current?.focus(); bridge.window.edit(what); });
}

function Bar({ trail, step, help }: { trail: { stops: Stop[]; at: number }; step: (to: number) => void; help: (what: "keys" | "intro") => void }) {
  const say = useSay(), desk = useDesk(), { sidebar, inspector } = useWorkspace()!, rooms = useStore(state => state.rooms), waiting = useStore(state => state.waiting), person = useStore(state => state.cast?.person), edits = useEdits();
  const fresh = rooms.filter(room => !room.archived && isUnread(room, person) && !(desk.at.to === "room" && desk.at.room === room.id)), { go } = desk;
  const names = (stop: Stop) => stop.to === "room" ? titleOf(rooms.find(({ id }) => id === stop.room)) : say.nav[stop.to];
  const menus: { letter: string; label: string; entries: MenuEntryList }[] = [
    { letter: "f", label: say.menu.file, entries: [{ id: "new", label: say.nav.start, shortcut: "Mod+N", onSelect: () => go({ to: "start" }) }, { id: "folder", label: say.menu.folder, shortcut: "Mod+O", onSelect: desk.openFolder }, { type: "separator" }, { id: "settings", label: say.nav.settings, shortcut: "Mod+,", onSelect: () => go({ to: "settings" }) }] },
    { letter: "e", label: say.menu.edit, entries: [...(["undo", "redo", "cut", "copy", "paste", "selectAll"] as const).map((id, at) => ({ id, label: say.menu[id], shortcut: ["Mod+Z", "Mod+Shift+Z", "Mod+X", "Mod+C", "Mod+V", "Mod+A"][at], onSelect: edits(id) })), { type: "separator" }, { id: "search", label: say.nav.search, shortcut: "Mod+K", onSelect: desk.search }] },
    { letter: "v", label: say.menu.view, entries: [{ id: "back", label: say.menu.back, shortcut: "Alt+Left", disabled: !desk.back, onSelect: desk.back }, { id: "forward", label: say.menu.forward, shortcut: "Alt+Right", disabled: !desk.forward, onSelect: desk.forward }, { type: "separator" },
      { id: "list", label: say.menu.list, shortcut: "Mod+B", checked: sidebar.open, onSelect: sidebar.toggle }, { id: "beside", label: say.menu.beside, shortcut: "Mod+Shift+B", checked: inspector.open, disabled: desk.at.to !== "room", onSelect: inspector.toggle }, { type: "separator" },
      { id: "inbox", label: say.nav.inbox, onSelect: () => go({ to: "inbox" }) }, { id: "members", label: say.nav.members, onSelect: () => go({ to: "members" }) }] },
    { letter: "h", label: say.menu.help, entries: [{ id: "intro", label: say.menu.intro, onSelect: () => help("intro") }, { id: "keys", label: say.menu.keys, shortcut: "F1", onSelect: () => help("keys") }] },
  ];
  return <TitleBar className="caption" platform={bridge.platform === "darwin" ? "mac" : "web"} start={<>
    <IconButton size="sm" icon="panelLeft" label={sidebar.open ? say.nav.hideList : say.nav.showList} shortcut="Mod+B" hintSide="bottom" disabled={desk.at.to === "settings"} onClick={sidebar.toggle} />
    <HistoryButtons places={trail.stops.map((stop, at) => ({ id: `${at}`, label: names(stop), icon: stop.to === "room" ? "chat" : undefined }))} index={trail.at} onNavigate={step} />
    <span className="caption-menus"><Menubar label={say.menu.all}>{menus.map(menu => <MenubarMenu key={menu.letter} {...menu} showLetter={false} />)}</Menubar></span>
    <span className="caption-menu"><Menu label={say.menu.all} trigger={<IconButton size="sm" icon="menu" label={say.menu.all} />} entries={menus.map(({ letter, label, entries }) => ({ id: letter, label, entries }))} /></span>
    {!sidebar.open && <IconButton size="sm" icon="edit" label={say.nav.start} hintSide="bottom" onClick={() => go({ to: "start" })} />}
  </>} end={<>
    {waiting.length > 0 && desk.at.to !== "inbox" && <Button size="sm" variant="ghost" className="caption-told" icon={<StatusDot tone="warning" />} onClick={() => go({ to: "inbox" })}><Text tone="warning">{say.nav.needs(waiting.length)}</Text></Button>}
    {fresh[0] && <Button size="sm" variant="ghost" className="caption-told" icon={<StatusDot tone="accent" />} title={titleOf(fresh[0])} onClick={() => go({ to: "room", room: fresh[0]!.id })}><Text tone="accent">{say.nav.unread(fresh.length)}</Text></Button>}
    {!sidebar.open && <IconButton size="sm" icon="search" label={say.nav.search} hintSide="bottom" onClick={desk.search} />}
  </>} />;
}

function Finder({ open, onOpenChange }: { open: boolean; onOpenChange: (open: boolean) => void }) {
  const say = useSay(), { go, setStart } = useDesk(), rooms = useStore(state => state.rooms), cast = useStore(state => state.cast), makers = useStore(state => state.makers);
  const sources = useMemo((): PaletteSource[] => {
    const holds = (query: string, ...texts: (string | undefined)[]) => { const all = texts.join("\n").toLowerCase(); return query.toLowerCase().split(/\s+/).every(word => all.includes(word)); };
    return [
      { id: "talks", label: say.find.talks, always: true, search: query => rooms.filter(room => room.last && holds(query, titleOf(room), room.first?.text, room.last.text)).sort((a, b) => Number(!!a.archived) - Number(!!b.archived) || b.last!.at - a.last!.at).slice(0, 20)
        .map((room): Command => ({ id: `room/${room.id}`, title: titleOf(room), icon: "chat", description: cast?.projects.find(({ id }) => id === room.project)?.name, run: () => go({ to: "room", room: room.id }) })) },
      { id: "projects", label: say.find.projects, search: query => (cast?.projects ?? []).filter(({ name, folder }) => holds(query, name, folder)).map((one): Command => ({ id: `project/${one.id}`, title: one.name, icon: "folder", description: one.folder, run: () => { setStart({ people: [], project: one.id }); go({ to: "start" }); } })) },
      { id: "members", label: say.find.members, search: query => [...cast?.companions.filter(({ name, nature }) => holds(query, name, nature)).map((one): Command => ({ id: `companion/${one.id}`, title: one.name, icon: "heart", description: one.nature, run: () => go({ to: "settings", section: "companions", id: one.id }) })) ?? [],
        ...cast?.roles.filter(({ name, work }) => holds(query, name, work)).map((one): Command => ({ id: `role/${one.id}`, title: one.name, icon: "person", description: makerName(makers, one.maker), run: () => go({ to: "settings", section: "roles", id: one.id }) })) ?? []] },
    ];
  }, [say, rooms, cast, makers, go, setStart]);
  return <CommandPalette open={open} onOpenChange={onOpenChange} shortcut="" placeholder={say.find.placeholder} sources={sources} />;
}

/** The conversation of the room on screen, and what was made in it. */
function useTalk(room: Room | undefined) {
  const say = useSay(), { words } = useConversationSettings(), people = usePeople(), folder = room?.folder ?? "", talk = useStore(state => room && state.talks[room.id]), person = useStore(state => state.cast?.person), sessions = useStore(state => state.sessions), besides = useStore(state => state.besides), writing = useStore(state => state.writing), before = useRef<ConversationEntry[]>([]);
  const entries = useMemo(() => {
    const made = talk && person !== undefined ? entriesOf({ talk, folder, sessions, writing, person, people, say }) : [];
    // Something was said in another room.
    if (made.length !== before.current.length || made.some((entry, at) => entry !== before.current[at])) before.current = made;
    return before.current;
  }, [talk, folder, sessions, writing, person, people, say]);
  const made = useMemo(() => madeIn(String(room?.id ?? ""), entries), [room?.id, entries]);
  const outputs = useMemo(() => {
    const tasks = talk ? tasksIn(String(room!.id), talk.seats, { besides, sessions }, { turns: made.turns, folder, say, words }) : [], begun = new Set(tasks.map(({ call }) => call));
    // What goes on beside the answer is not a step of it as well.
    return tasks.length ? { ...made, items: joinOutputs(made.items.filter(({ id }) => !begun.has(id)), tasks) } : made;
  }, [made, talk, besides, sessions, room?.id, folder, say, words]);
  return { entries: useMemo(() => withReplyOutputs(entries, { items: outputs.items }), [entries, outputs]), outputs };
}

function Place({ at, room, entries, flow }: { at: Stop; room: Room | undefined; entries: ConversationEntry[]; flow: RefObject<ConversationFlowHandle | null> }) {
  const say = useSay();
  const page = (title: string, children: ReactNode) => <div className="page"><Stack className="column" gap={6}><Heading level={1} size="2xl">{title}</Heading>{children}</Stack></div>;
  if (at.to === "room") return room ? <Talk key={room.id} room={room} entries={entries} flow={flow} entry={at.entry} /> : <Center><Empty title={say.people.none} /></Center>;
  return at.to === "inbox" ? page(say.nav.inbox, <Inbox />) : at.to === "members" ? page(say.nav.members, <Members />) : at.to === "settings" ? <Settings section={at.section} id={at.id} /> : <Home key={at.to} fresh={at.to === "start"} />;
}

/** The keys that work everywhere. They are the window's commands, so the search and the help name them too. */
function Keys({ help, layout }: { help: (what: "keys") => void; /** Gives the layout to the window around it. */ layout: RefObject<WorkspaceView | null> }) {
  const say = useSay(), { go, back, forward, search, openFolder } = useDesk(), view = useWorkspace()!, { sidebar, inspector } = view;
  useEffect(() => { layout.current = view; }, [layout, view]);
  useCommands(useMemo((): Command[] => [
    { id: "start", title: say.nav.start, group: say.find.places, icon: "edit", shortcut: "Mod+N", run: () => go({ to: "start" }) }, { id: "home", title: say.nav.home, group: say.find.places, icon: "home", run: () => go({ to: "home" }) },
    { id: "inbox", title: say.nav.inbox, group: say.find.places, icon: "bell", run: () => go({ to: "inbox" }) }, { id: "members", title: say.nav.members, group: say.find.places, icon: "person", run: () => go({ to: "members" }) },
    { id: "settings", title: say.nav.settings, group: say.find.places, icon: "sliders", shortcut: "Mod+,", run: () => go({ to: "settings" }) }, { id: "accounts", title: say.nav.accounts, group: say.find.places, icon: "key", run: () => go({ to: "settings", section: "accounts" }) },
    { id: "folder", title: say.menu.folder, icon: "folderOpen", shortcut: "Mod+O", run: openFolder }, { id: "search", title: say.nav.search, hidden: true, shortcut: "Mod+K", run: search },
    { id: "back", title: say.menu.back, hidden: true, shortcut: "Alt+Left", run: () => back?.() }, { id: "forward", title: say.menu.forward, hidden: true, shortcut: "Alt+Right", run: () => forward?.() },
    { id: "list", title: say.menu.list, icon: "panelLeft", shortcut: "Mod+B", run: sidebar.toggle }, { id: "beside", title: say.menu.beside, icon: "panelRight", shortcut: "Mod+Shift+B", run: inspector.toggle }, { id: "keys", title: say.menu.keys, icon: "info", shortcut: "F1", run: () => help("keys") },
  ], [say, go, back, forward, search, openFolder, sidebar, inspector, help]));
  return null;
}

function Help({ what, close }: { what?: "keys" | "intro"; close: () => void }) {
  const say = useSay(), { go } = useDesk();
  const keys = [[say.nav.start, "Mod+N"], [say.nav.search, "Mod+K"], [say.talk.search, "Mod+F"], [say.menu.folder, "Mod+O"], [say.nav.settings, "Mod+,"], [say.menu.back, "Alt+Left"], [say.menu.forward, "Alt+Right"], [say.menu.list, "Mod+B"], [say.menu.beside, "Mod+Shift+B"], [say.menu.view, "F6"]] as const;
  return <>
    <Dialog open={what === "keys"} width="sm" title={say.menu.keys} onOpenChange={close}><Stack gap={2}>{keys.map(([label, keys]) => <Row key={keys} justify="between"><Text>{label}</Text><Shortcut keys={keys} /></Row>)}</Stack></Dialog>
    <Dialog open={what === "intro"} title={say.menu.intro} onOpenChange={close} footer={<Button variant="solid" onClick={() => { close(); go({ to: "settings", section: "accounts" }); }}>{say.start.manage}</Button>}><Stack gap={4}>{say.intro.map(text => <Text key={text} as="p">{text}</Text>)}</Stack></Dialog>
  </>;
}

export function App() {
  const say = useSay(), { theme } = useTheme(), host = useStore(state => state.host), cast = useStore(state => state.cast), rooms = useStore(state => state.rooms);
  const [trail, walk] = useState<{ stops: Stop[]; at: number }>({ stops: [{ to: "home" }], at: 0 }), at = trail.stops[trail.at]!, [start, setStart] = useState<Start>({ people: [] }), [seeking, seek] = useState(false), [helping, help] = useState<"keys" | "intro">();
  const [sidebar, setSidebar] = useKept("sidebar"), [beside, setBeside] = useKept("beside"), sheet = useRef<HTMLDivElement>(null), flow = useRef<ConversationFlowHandle>(null), list = useRef<ConversationListHandle>(null);
  const go = useCallback((stop: Stop) => walk(({ stops, at }) => {
    if (same(stops[at]!, stop)) return { stops, at };
    // Going on inside the settings is one errand: it is left at once.
    const kept = stops.slice(0, stops[at]!.to === "settings" && stop.to === "settings" ? at : at + 1), next = [...kept, stop].slice(-50);
    return { stops: next, at: next.length - 1 };
  }), []);
  const step = useCallback((to: number) => walk(({ stops, at }) => ({ stops, at: stops[to] ? to : at })), []);
  const openFolder = useCallback(() => void bridge.chooseFolder().then(folder => { if (folder) { setStart(({ people }) => ({ people, folder })); go({ to: "start" }); } }), [go]);
  /** The conversations with something open to be read. The side opens with it, and closes with it unless the person keeps it open. */
  const [reads, read] = useState<Readonly<Record<string, boolean>>>({}), layout = useRef<WorkspaceView>(null);
  const setReads = useCallback((session: string, open: boolean) => read(was => !!was[session] === open ? was : { ...was, [session]: open }), []);
  const onView = useCallback((session: string, { placement }: OutputsView) => {
    const open = placement === "side", side = layout.current?.inspector;
    setReads(session, open);
    if (open && side?.over) side.setOpen(true);
  }, [setReads]);
  const desk = useMemo((): Desk => ({ at, go, start, setStart, openFolder, search: () => seek(true), back: trail.at ? () => step(trail.at - 1) : undefined, forward: trail.at < trail.stops.length - 1 ? () => step(trail.at + 1) : undefined }), [at, go, start, openFolder, step, trail]);
  const room = at.to === "room" ? rooms.find(({ id }) => id === at.room) : undefined, { entries, outputs } = useTalk(room), folder = room?.folder ?? "";
  const waiting = useStore(state => state.waiting), isTold = useStore(state => state.makers.length > 0);
  // What was begun as an answer goes with what it was to answer, once it is known what waits.
  useEffect(() => { const all = Object.entries(kept("replies")), left = all.filter(([seq]) => waiting.some(one => String(one.seq) === seq)); if (isTold && left.length < all.length) keep("replies", Object.fromEntries(left)); }, [waiting, isTold]);

  useEffect(() => { showRoom(at.to === "room" ? at.room : undefined); }, [at]);
  // What the keys were on can be gone with the place that was left. They go on from the new one.
  useEffect(() => { const late = setTimeout(() => { if (document.activeElement === document.body) sheet.current?.focus({ preventScroll: true }); }, 100); return () => clearTimeout(late); }, [at, seeking]);
  // The caption buttons are the system's. They stand on the page's own ground.
  useEffect(() => { const { backgroundColor: ground, color: ink } = getComputedStyle(document.querySelector(".window")!); bridge.window.paint({ ground, ink }); }, [theme]);
  useEffect(() => { document.title = room ? `${titleOf(room)} · ${say.name}` : say.name; }, [room, say]);
  useEffect(() => onNotice((name, params) => {
    if (document.hasFocus() || !kept("reminds")) return;
    const { waiting, message, room } = params as { waiting?: { text: string; from: number }[]; message?: { text: string; from: number; ended?: readonly string[] }; room?: number }, news = name === "person.waiting" ? waiting?.at(-1) : name === "room.said" && !message?.ended ? message : undefined;
    if (!news || news.from === now().cast?.person) return;
    const id = room ?? now().rooms.find(({ seats }) => seats.some(seat => seat.id === news.from))?.id;
    const told = new Notification(name === "person.waiting" ? say.waiting.title : titleOf(now().rooms.find(one => one.id === id)) || say.name, { body: news.text.slice(0, 200), tag: String(id) });
    told.onclick = () => { bridge.window.show(); if (id !== undefined) go({ to: "room", room: id }); };
  }), [go, say]);
  useEffect(() => {
    const leave = (event: KeyboardEvent) => { if (event.key === "Escape" && !event.defaultPrevented && !floating() && at.to === "settings" && !(event.target as Element).closest?.("input, textarea")) (desk.back ?? (() => go({ to: "home" })))(); };
    window.addEventListener("keydown", leave);
    return () => window.removeEventListener("keydown", leave);
  }, [at, desk, go]);

  return <DeskContext value={desk}>
    <OutputsProvider session={String(room?.id ?? "")} items={outputs.items} turns={outputs.turns} announces={false} onViewChange={onView} onStop={stopTask} onLoad={(item, { part }) => readResult(item, folder, part)} onReveal={item => flow.current?.toEntry(item.entry ?? item.turn, { mark: true, focus: true }) ?? false}
      onOpenPlace={({ place = "" }: OutputItem) => bridge.reveal(whole(place, folder))} onOpenFile={path => void bridge.open(whole(path, folder))} onOpenLink={url => window.open(url)} menu={({ place }: OutputItem) => place && canOpen(place) ? [{ id: "open", label: say.talk.open, icon: "external", onSelect: () => void bridge.open(whole(place, folder)) }] : []}>
      <Workspace className="window" sidebarRoom={{ default: 260 }} inspectorRoom={{ default: 340, max: 900 }} inspectorFrom={1040} sidebarOpen={sidebar} onSidebarOpenChange={setSidebar} inspectorOpen={beside || !!reads[String(room?.id)]} onInspectorOpenChange={open => { setBeside(open); if (!open) setReads(String(room?.id), false); }}
        defaultLayout={kept("layout") ?? undefined} onLayoutChange={layout => keep("layout", layout)} titleBar={<Bar trail={trail} step={step} help={help} />} sidebar={at.to === "settings" ? undefined : <Side list={list} />} inspector={room && <Beside room={room} />}>
        <div ref={sheet} tabIndex={-1} className="sheet">
          {host.phase === "gone" ? <Center><ErrorState title={say.host.gone} detail={host.why} onRetry={() => void bridge.host.restart()} retryLabel={say.host.again} /></Center>
            : !cast ? <Center><Loading label={say.host.starting} /></Center> : <Place at={at} room={room} entries={entries} flow={flow} />}
        </div>
        <Keys help={help} layout={layout} />
        <Finder open={seeking} onOpenChange={seek} />
        <Help what={helping} close={() => help(undefined)} />
      </Workspace>
    </OutputsProvider>
  </DeskContext>;
}
