import { use, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from "react";
import {
  ActivityBar, Conversation, ConversationFind, ConversationFlow, ConversationHeader, ConversationOutline, PresenceLine, useConversationFind, useReadingPlace,
  type ConversationEntry, type ConversationHit, type ConversationFlowHandle, type ConversationMenuEntry, type PlanItem, type ReadingPlace,
} from "@daoris/ui/conversation";
import { imageType } from "@daoris/documents";
import { parsePatch } from "@daoris/ui/developer";
import { Button, IconButton, TextButton } from "@daoris/ui/foundation";
import { Menu, type MenuEntry } from "@daoris/ui/navigation";
import {
  OutputButton, OutputLayout, outputOfCall, outputsChinese, outputsEnglish, outputsFromConversation, OutputsProvider, OutputTasks, useOutputs, withReplyOutputs,
  type OutputContent, type OutputItem, type OutputLoadRequest, type OutputPiece, type OutputsView,
} from "@daoris/ui/outputs";
import type { PromptEditorHandle } from "@daoris/ui/prompt";
import { conversationWordsEn, conversationWordsZh } from "@daoris/ui/conversation";
import type { Row } from "../gen/views.ts";
import { saveFile } from "../atoms/saving.ts";
import { Delivered } from "../organisms/delivered.tsx";
import { peekAt, peekWords } from "../organisms/peek.ts";
import { alongEntries, Keeping } from "../organisms/along.tsx";
import { Choosing } from "../organisms/choosing.tsx";
import { Relaying } from "../organisms/relaying.tsx";
import { metIn } from "../core/along.ts";
import { answerWords, asked } from "../core/asked.ts";
import { begin, beside as siblings, canLeave, directions, draftOf as branchOf, folderOf, lastLine, leaving, nameOf as titleOf, open as openDirection, pickFolder } from "../core/branches.ts";
import { Column } from "../core/desk.ts";
import { baseName, draftName, fileName, inspect, lookOf, relative, wasGiven, whole } from "../core/files.ts";
import { heldBy, leadTo, turnsIn } from "../core/exchange.ts";
import { useFindKeys } from "../core/find.ts";
import { answersTo, groundOf, placeName, toldAt } from "../core/handing.ts";
import { again, attach } from "../core/materials.ts";
import { linesOf, projectName, titled, untilOf, type Visit } from "../core/navigation.ts";
import { calledIn, leadOf, pendingFor, present } from "../core/circle.ts";
import { useOutputs as useIndex, useHanded, usePlan } from "../core/outputs.ts";
import { cite, citeOf, lasting, noteOf, reachesOf } from "../core/context.ts";
import { controls, worded } from "../core/press.ts";
import { useQuery } from "../core/query.ts";
import { useSeen } from "../core/seen.ts";
import { companionLabel } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { taskLabel } from "../core/tasks.ts";
import { bearerOf, team, turnOf, waiting as waitingIn } from "../core/team.ts";
import { cast, instant, label, lang, listed, pressLabel, say, toldOf, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { ActDetail } from "./act.tsx";
import { Box } from "./box.tsx";
import { Foot } from "./foot.tsx";
import { addQuote } from "../molecules/draft.ts";
import { stands } from "../core/running.ts";
import { activityOf, entriesOf, type Doing } from "./entries.ts";
import { steady } from "../core/kept.ts";
import { lineAt, madeAt, settled, told, undelivered, type Lines } from "./lines.ts";
import { runOf } from "./list.ts";
import { awayOf } from "./relay.ts";
import { partner, seated } from "../molecules/people.ts";
import { edit, offersOf, press, talkOf } from "../core/pressing.ts";
import { chapterOf, chapters, storyOf, type Chapter } from "./story.ts";
import { RoomPath } from "./where.tsx";
import { besideOf, inlineFilesOf, load, resultsOf, textOf, worksOf, type Works } from "./works.ts";

/// How each place was left: what stood beside it, for as long as the window is open, and which line the person was at, which the next window has too.
export type Kept = { views: Map<string, OutputsView>; places: Map<string, ReadingPlace> };
type Reach = (name: string, text?: string, source?: string) => void;
type Opener = RefObject<Reach>;
/// What the person opened that this place did not make, with its words where they are at hand.
type Beside = { item: OutputItem; text?: string };

const patches = (patch: string, path?: string): OutputContent => ({ type: "changes", files: parsePatch(patch, path) });
// What a step returned is read when it is opened, so what the line draws in the conversation is not what the reader beside it shows.
const bare = ({ content: _, extent: __, ...item }: OutputItem): OutputItem => ({ ...item, revision: item.state });

function useSteady<T>(next: T[]): T[] {
  const held = useRef<T[]>(undefined);
  return held.current = steady(held.current, next);
}

const progress: Record<string, PlanItem["state"]> = { pending: "queued", inProgress: "running", completed: "done" };
/// The steps the agent said it would take. Read again when the place says there is more, never by a timer.
function useSteps(store: Store, session: Row): PlanItem[] | undefined {
  const reply = usePlan(store, session, session.section !== "earlier");
  return reply?.index?.steps.map(({ status, text }, i) => ({ id: String(i), title: text, state: progress[status ?? ""] ?? "queued" }));
}

type RoomProps = {
  store: Store; row: Row; kept: Kept; visit: Visit; lines: Lines; entries: ConversationEntry[]; works: Works; opener: Opener;
  activity?: Doing; handed?: (id: string) => string | undefined; more?: () => void; /** What it made is still being asked for. */ waiting?: boolean;
};

/// The conversations opened from one another, with the line this one left and the ones beside it. Alt+Up goes back to that line and Alt+Down on to the next
/// one, wherever the keyboard is on this page.
function Directions({ row, store, visit }: { row: Row; store: Store; visit: Visit }) {
  const { rows } = store.read(), { from } = row, near = siblings(rows, row), all = directions(rows, row.id);
  const back = from && (() => visit(from.place, undefined, { row: from.line })), on = near && (() => visit(near.next));
  const keys = useRef({ back, on });
  useLayoutEffect(() => { keys.current = { back, on }; });
  useEffect(() => {
    const press = (event: KeyboardEvent) => {
      if (!event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.isComposing || event.repeat || event.defaultPrevented) return;
      const go = event.key === "ArrowUp" ? keys.current.back : event.key === "ArrowDown" ? keys.current.on : undefined;
      if (!go) return;
      event.preventDefault();
      go();
    };
    window.addEventListener("keydown", press);
    return () => window.removeEventListener("keydown", press);
  }, []);
  if (all.length < 2 && !from) return null;
  const entries: MenuEntry[] = [
    ...back ? [{ id: "origin", label: ui("branch.from", { title: titleOf(rows, from.place) }), icon: "undo" as const, shortcut: "Alt+Up", onSelect: back }, { type: "separator" as const }] : [],
    ...all.map(({ row: { id, detail }, depth }): MenuEntry => ({ id, label: "\u2003".repeat(Math.min(depth, 4)) + titleOf(rows, id), description: label(detail), checked: id === row.id,
      shortcut: near?.next === id ? "Alt+Down" : undefined, onSelect: () => { if (id !== row.id) visit(id); } })),
  ];
  const number = String(all.length);
  return <Menu label={ui("branch.all", { number })} align="end" entries={entries}
    trigger={<Button size="sm" variant="ghost" icon="branch" data-command="directions" hint={ui("branch.all", { number })} aria-label={ui("branch.all", { number })}>{number}</Button>} />;
}

/// Where the words stand in the part of a conversation the page has not read back to, the latest first. Asked of the host once the typing rests.
function useBefore(store: Store, session: Row, { at, earlier }: Lines, typed: string) {
  const looked = typed.trim(), { rows } = store.read(), asks = !!looked && !session.task, held = useRef<{ looked: string; hits: ConversationHit[] }>({ looked: "", hits: [] });
  const reply = useQuery(() => asks ? inspect(store.actions, session, { mode: "find", path: looked }).then(({ found }) => ({ looked, found })) : undefined,
    [store, session.id, asks], { revalidate: looked, wait: 200 });
  const answered = asks && reply?.looked === looked;
  // A line that is here is found where it is drawn. One that is here and drawn nowhere is no place to go to.
  const places = answered ? reply.found?.places.filter(({ row }) => at.has(row) || !rows.has(row)) ?? [] : [];
  const hits = places.map(({ row, before, match, after, words, at: moment }): ConversationHit =>
    ({ id: row, conversation: session.id, entry: at.get(row) ?? row, text: before + match + after, who: say(words), at: moment })).reverse();
  // The same list until it says something else, or the bar would look again with every word that arrives.
  const same = held.current.looked === looked && held.current.hits.length === hits.length && hits.every(({ entry }, i) => held.current.hits[i]!.entry === entry);
  if (!same) held.current = { looked, hits };
  return { hits: held.current.hits, searching: earlier && asks && !answered };
}

/// Goes to a line of this place. One that is not here yet is read first, and the flow goes there once it is.
function lineTo(store: Store, place: string, row: string) { return store.open({ place }, undefined, { line: { row } }); }

/// One place with everything it made beside it. Outside the talk itself, so a step, a file or a result opened from either side is the same one.
function Room(props: RoomProps) {
  const [reference, beside] = useState<Beside>();
  const { store, row, kept: { views }, lines, works } = props, { actions } = store, flow = useRef<ConversationFlowHandle>(null);
  const key = talkOf(store, row)?.key, { rows } = store.read();
  // What came back with a part is read where it was made.
  const holder = ({ id }: OutputItem) => rows.get(works.owners?.get(id) ?? "") ?? row;
  const read = async (item: OutputItem, request: OutputLoadRequest): Promise<OutputPiece | undefined> => {
    if (item.content) return { content: item.content };
    // Whatever was handed over is read by the reader the column beside the page has for it. Only steps and changes are drawn from what they returned.
    const path = item.call ? undefined : item.place, text = reference?.item.id === item.id ? reference.text : undefined, wrote = works.artifacts.get(item.id);
    if (path || text !== undefined) return { content: { type: "custom", render: ({ look }) => look === "excerpt" ? item.title
      : <Delivered key={item.id} store={store} id={holder(item).id} name={path ? nameFor(item) : item.title} path={path} text={text} line={path && lookOf(path) === "code" ? wrote?.line : undefined} written={wrote?.seq ?? (typeof item.revision === "number" ? item.revision : undefined)}
        visit={props.visit} open={path => props.opener.current(path)} /> } };
    return load(store, row, works, item, request, patches);
  };
  // The words handed back are what there is to look at only where no file came of the work.
  const peek = (item: OutputItem) => {
    const { seq, path } = works.artifacts.get(item.id) ?? {};
    if (item.place && !item.call) return peekAt(store, holder(item), item.place, item.revision ?? item.id);
    return seq !== undefined && !path && item.kind === "report" && ![...works.artifacts.values()].some(({ path }) => path) ? peekWords(store, row, seq) : undefined;
  };
  const all = (item: OutputItem) => read(item, { part: "whole", signal: new AbortController().signal });
  // A file is taken as it stands, byte for byte. Anything else is taken as its words.
  const taken = async (item: OutputItem) => {
    const file = item.place ? await whole(actions, holder(item), { mode: "save", path: item.place }) : undefined;
    if (file?.refusal) throw new Error(toldOf(file.refusal));
    const piece = file ? undefined : await all(item), text = file?.text ?? (piece && textOf(piece));
    if (!file?.bytes && text === undefined) throw new Error(ui("inspect.missing"));
    return file?.bytes ?? new Blob([text!]);
  };
  const nameFor = (item: OutputItem) => {
    const name = item.place ? baseName(item.place) : fileName(item.title, item.content?.type === "markdown" || item.kind === "report" ? ".md" : ".txt");
    const number = item.version ?? (rows.get(item.id) ?? holder(item)).task?.result?.number;
    return item.outdated ? draftName(name, number) : name;
  };
  return <OutputsProvider session={row.id} items={works.items} reference={reference?.item} waiting={props.waiting ?? false} turns={works.turns} words={lang === "zh-Hans" ? outputsChinese : outputsEnglish}
    startView={id => views.get(id)} onViewChange={(id, view) => { views.set(id, view); }} onLoad={read} onPeek={peek}
    onReveal={async item => {
      const source = works.sources.get(item.id), acts = typeof item.call === "string" ? [item.call] : item.call ?? (source ? [source] : []);
      if (item.entry && flow.current?.toPlace(madeAt(props.entries, item.entry, acts), { mark: true })) return true;
      return !!source && lineTo(store, row.id, source);
    }}
    onSave={async item => saveFile(nameFor(item), await taken(item))}
    onQuote={key === undefined ? undefined : async item => {
      const name = nameFor(item);
      await attach(actions, key, [new File([await taken(item)], name, { type: imageType(name) ?? "" })]);
    }}
    menu={item => item.from ? [{ id: "from", label: ui("attention.task"), icon: "arrowRight", description: item.from, onSelect: () => props.visit(works.owners?.get(item.id) ?? item.id) }] : []}
    onOpenFile={path => props.opener.current(path)}>
    <OutputLayout empty={ui("desk.nothing")}><Talking room={props} beside={beside} flow={flow} /></OutputLayout>
  </OutputsProvider>;
}

function Talking({ room: { store, row, kept: { places }, visit, lines, entries, works, opener, activity, handed, more }, beside, flow }: { room: RoomProps; beside: (one: Beside) => void; flow: RefObject<ConversationFlowHandle | null> }) {
  const { actions } = store, { rows, line, refusal, status, settings } = store.read(), { id, seats } = row, outputs = useOutputs(), pane = store.pane();
  const files = useSteady(outputs.items.flatMap(({ id, place, call, state }) => place && !call && state === "done" && !works.owners?.has(id) ? [place] : []));
  const inlineFiles = useMemo(() => files.length ? inlineFilesOf(files, path => opener.current(path)) : undefined, [files, opener]);
  const editor = useRef<PromptEditorHandle>(null), area = useRef<HTMLElement | null>(null);
  const [following, follow] = useState(true), [reading, read] = useState<"loading" | "failed">();
  const key = talkOf(store, row)?.key ?? id, offers = offersOf(store, row), session = !row.task;
  // The task a conversation works on, or whatever a part answers to. A part is told by its own project and role, which can be another's altogether.
  const parent = session ? row.within ? rows.get(row.within) : undefined : answersTo(rows, row), subject = session ? parent ?? row : row;
  const members = team(rows, subject.id), showingTeam = store.pane()?.tab === "team";
  const back = !session && turnOf(row) === "back", away = awayOf(row, rows, settings);
  // What a part asks is answered beside the conversation, which stays where it is. A decision that has no card there is settled on the part's own page.
  const settle = away?.asks && waitingIn(store.read(), heldBy(rows, id), id).waits.length > 0 ? () => {
    store.choosePane({ tab: "work" });
    // A column that comes out over the page takes the keyboard to its tabs first.
    requestAnimationFrame(() => document.querySelector<HTMLElement>("[data-pane=end] [data-region=attention] [data-request]")?.focus());
  } : undefined;
  const go = (target: string) => { if (!flow.current?.toEntry(lines.at.get(target) ?? target, { mark: true, focus: true })) void lineTo(store, id, target); };

  useLayoutEffect(() => { opener.current = (name, text, source) => {
    const made = outputs.items.find(({ id, place }) => text === undefined && place === name && !works.owners?.has(id));
    if (made) return outputs.open(made.id);
    const item = besideOf(id, source ?? id, name, text !== undefined);
    beside({ item: source ? { ...item, entry: source } : item, text });
    outputs.open(item.id);
  }; });
  // What was made and the column beside the page take the same room, so opening either puts the other away.
  useEffect(() => store.yieldPane(outputs.shown), [outputs.shown]);
  const yielded = store.yielded();
  useEffect(() => { if (!store.yielded() && outputs.shown) outputs.place("closed"); }, [yielded, pane]);
  // The host sends the latest lines. However many come while the reader is away, or the window is closed, the one they were at is among them when they are back.
  const folds = useReadingPlace(flow, id, { ready: entries.length > 0, skip: !!line, places, onRest: ({ entry, offset, end, shut, folds }) => {
    const row = end ? undefined : lineAt(lines, entry);
    store.leave(id, row && entry ? { row, entry, offset, shut, folds: folds && Object.keys(folds).length ? { ...folds } : undefined } : undefined);
  } });
  useLayoutEffect(() => { area.current = flow.current?.room() ?? null; });
  useSeen(store, row, area, shown => shown.scrollHeight - shown.scrollTop - shown.clientHeight < 80, !following);
  // A visit that leads to one line goes there once the line is here. The same line can be gone to twice.
  useEffect(() => {
    // What the person said to several at once is shown once, and the line that led here can be another's copy of it.
    const shown = line && (lines.at.has(line.row) || line.round === undefined ? line.row : linesOf(rows, row).find(({ evidence }) => evidence.entry?.round === line.round)?.id);
    // What was handed out stands in a card. The line it is known by only says how far back that is.
    const card = line?.part && [...lines.leads].find(([, place]) => place === line.part)?.[0], target = card || shown && lines.at.get(shown);
    if (!target) return;
    if (!line.asks) return void flow.current?.toEntry(target, { mark: true, focus: true });
    // Whoever comes to answer has the keyboard on the answer: its first choice, or the words for it.
    flow.current?.toPlace({ entry: target }, { onArrive: () =>
      area.current?.querySelector<HTMLElement>("[data-question] :is(input:not(:disabled), textarea)")?.focus({ preventScroll: true }) });
  }, [line]);

  // A new direction leaves from what one of them heard, and the chat's own box opens it for the one it began with.
  const leavable = (said?: Row) => !!said && canLeave(said) && (!seats || said.id.startsWith(id + "/"));
  // What came of a line can be kept for whoever works here, where the page offers that at all.
  const learns = session && reachesOf(row, parent, status?.asks).some(lasting), noting = actions.draft(noteOf(row)).cites?.map(({ line }) => line), noted = noting?.join();
  const rowOf = (message: string) => lines.rows.get(message), leaves = useMemo(() => leaving(row), [row]);
  const menu = (message: string): ConversationMenuEntry[] => {
    const said = rowOf(message), { source, text, evidence, returned } = said ?? {}, turns = turnsIn(rows), asked = turns.entry.get(said?.id ?? "")?.exchange, answer = turns.reply.get(said?.id ?? ""), speaker = seats?.find(({ row }) => row === said?.seat);
    const quoted = learns ? citeOf(said, row, settings) : undefined;
    return [
      ...speaker && said?.voice === "agent" ? [{ id: "only", label: ui("chat.only", { who: calledIn(speaker, settings) }), icon: "reply" as const,
        onSelect: () => { actions.edit(key, { to: [speaker.row] }); editor.current?.focus("end"); } }] : [],
      ...asked?.line && rows.has(asked.by) ? [{ id: "asked", label: ui("asked.source"), icon: "arrowRight" as const, onSelect: () => visit(asked.by, undefined, { row: asked.line! }) }] : [],
      ...answer ? [{ id: "answer", label: ui("asked.there"), icon: "arrowRight" as const, onSelect: () => leadTo(rows, visit, answer.id) }] : [],
      ...returned && rows.has(returned.task) ? [{ id: "task", label: ui("attention.task"), icon: "arrowRight" as const, onSelect: () => visit(returned.task) }] : [],
      ...said && undelivered(said) ? [{ id: "again", label: ui("entry.again"), icon: "undo" as const,
        onSelect: () => actions.restore(key, { text: text ?? "", materials: again(evidence?.entry?.files) }) }] : [],
      ...quoted ? [{ id: "cite", icon: "bookmark" as const, label: ui(noting?.includes(quoted.line) ? "lesson.uncite" : noting ? "lesson.cite" : "lesson.begin"),
        onSelect: () => { cite(store, row, quoted, parent); store.choosePane({ tab: "context" }); } }] : [],
      ...source ? [{ id: "source", label: ui("branch.original"), icon: "link" as const,
        onSelect: () => visit(source.slice(0, source.indexOf("/entry/")), undefined, { row: source }) }] : [],
      ...(said && leaves.get(said.id) || []).map(({ place, instead }, i) => ({ id: place, apart: !i, icon: "branch" as const,
        label: ui(instead ? "branch.leavesInstead" : "branch.leaves", { title: titleOf(rows, place) }), onSelect: () => visit(place) })),
    ];
  };
  // The same one from one drawing to the next, or every line would be drawn again with each word that arrives.
  const menuNow = useRef(menu), menuOf = useCallback(({ id: message }: { id: string }) => menuNow.current(message), [leaves, key, seats, learns, noted]);
  menuNow.current = menu;
  /// Says a message another way: a new conversation from the line before it, so nothing that came after is lost.
  const reword = async (message: string, changed: string) => {
    const said = rowOf(message), own = entries.find(entry => entry.kind === "message" && entry.message.id === message), quotes = own?.kind === "message" ? own.message.quote : undefined;
    // The passages above the words were not in the editor, and go along as they were.
    const words = worded({ text: changed, quotes: quotes && [quotes].flat().map(({ text }) => ({ text })) });
    if (!said || !leavable(said)) return void actions.restore(key, { text: words });
    begin(store, id, { entry: said.evidence.entry!.n, instead: true }, words);
    if (!folderOf(row, actions.draft(branchOf(id)))) await pickFolder(store, id);
    if (!folderOf(row, actions.draft(branchOf(id)))) throw new Error(ui("branch.noFolder"));
    await openDirection(store, row);
    const refused = actions.operation(id, "branch")?.reply?.refusal;
    if (refused) throw new Error(toldOf(refused));
  };
  // Words that wait for some of a chat are taken back from all of them, or from none of those who have them already.
  const unsay = async (message: string) => {
    const said = rowOf(message);
    if (!said?.to?.length) throw new Error(ui("views.queueTaken"));
    const waits = said.to.flatMap(seat => {
      const row = rows.get(seat), item = row && pendingFor(row, said);
      return row && item ? [{ row, item }] : [];
    });
    const back = waits.length === said.to.length && await Promise.all(waits.map(({ row, item }) => store.queue.unsay(row, item)));
    if (!back || !back.every(Boolean)) throw new Error(ui("views.queueTaken"));
    actions.restore(key, { text: said.text ?? "", materials: again(said.evidence.entry?.files) });
  };
  const question = entries.findLast(entry => entry.kind === "question")?.id;
  const { repository: project, role } = subject.groups ?? {}, { resolved, missingProvider } = row.evidence, at = project ? projectName(project) : placeName(groundOf(subject));
  // The dock already names the model and effort. Keep the role and any choice of account or missing provider here.
  const who = session ? missingProvider ? cast(resolved, missingProvider)
    : resolved?.model || resolved?.provider ? resolved.account : row.who : undefined;
  const companion = session ? row.evidence.request?.companion : subject.task?.companion, named = seats ? undefined : companionLabel(settings, companion);
  // In a chat of several they are all named, and no maker or role speaks for the whole.
  const everyone = seats && listed([...new Set(seats.map(seat => calledIn(seat, settings)))]);
  const faces = seats ? present(row).map(seat => seated(seat, settings)) : !companion ? undefined : session ? [partner(row, settings)] : [seated({ row: id, companion, role: role ?? "" }, settings)];
  // The last line anything can go on from. Only where it stands is noted, so words that still arrive do not draw the page again.
  const end = store.glean("lastLine/" + id, screen => session ? lastLine(linesOf(screen.rows, row).filter(leavable)) : undefined);
  const column = use(Column);
  // Whoever is here, to go on with alone, and the one the person is about to keep.
  const met = metIn(store, row), [keeping, keep] = useState<string>(), kept = met.find(({ session }) => session === keeping);

  // Following a link into the record shows the destination even if the previous view left that line out.
  type View = "all" | "words" | Chapter;
  const finding = useConversationFind(flow), [choice, choose] = useState<{ view: View; line: typeof line }>();
  const view = choice && choice.line === line ? choice.view : "all", show = (view: View) => choose({ view, line });
  const chapter = view === "words" || view === "all" ? undefined : view;
  useFindKeys(finding.open, open => {
    if (!open) return finding.hide();
    const picked = document.getSelection()?.toString().trim();
    finding.show(picked && picked.length <= 80 && !picked.includes("\n") ? picked : undefined);
  });
  const before = useBefore(store, row, lines, finding.open ? finding.bar.query ?? "" : "");
  const working = !!activity, full = useMemo(() => settled(withReplyOutputs(entries, { items: outputs.items }), working), [entries, outputs.items, working]);
  const shown = chapter ? entries.filter(entry => chapterOf(lines.rows.get(entry.id)) === chapter) : full;
  // At the foot of the whole conversation the step in hand is its last line.
  const now = activity && { ...activity, now: told(activity.now, !(following && view === "all" && activity.now) && activity.step) };
  const earlier = lines.earlier ? reading ?? "more" : "none";
  const loadEarlier = () => { read("loading"); void store.more().then(done => { read(done ? undefined : "failed"); more?.(); }); };

  return <Conversation
    header={<ConversationHeader title={titled(row, rows)} people={faces} state={runOf(row)} onRename={row.navigation && (title => edit(store, row, "rename", title))}
      detail={<>{parent && <><TextButton data-command={session ? "task" : "whole"} hint={ui(session ? "ask.task" : "request.partOf", { task: titled(parent, rows) })} onClick={() => visit(parent.id, undefined, session ? undefined : toldAt(row))}>{session ? ui("rail.task") : ui(back ? "handout.returned" : "handout.from", { task: titled(parent, rows) })}</TextButton> · </>}
        {subject.groups?.room && <><RoomPath store={store} row={subject} visit={visit} /> · </>}
        {[...new Set([subject.groups?.room ? undefined : at, everyone, named, !seats && role, !seats && who, stands(rows, row), untilOf(row, instant)])].filter(Boolean).join(" · ")}</>}
      menu={[
        ...offers.filter(({ next }) => !next).map(({ verb, danger, busy, run }) => ({ id: verb, label: row.task ? taskLabel(verb) : pressLabel(verb), danger, disabled: busy ? ui("views.pending") : undefined, onSelect: run })),
        ...alongEntries(store, visit, met, keep),
        ...end !== undefined ? [{ id: "branch", label: ui("branch.continue"), icon: "branch" as const, apart: !met.length, onSelect: () => begin(store, id, { entry: end }) }] : [],
        { id: "words", label: ui("talk.spoken"), icon: "text" as const, apart: end === undefined, checked: view === "words", onSelect: () => show(view === "words" ? "all" : "words") },
        ...session ? [] : chapters.map((name, i) => ({ id: "story." + name, label: ui(`story.${name}`), checked: chapter === name, apart: i === 0,
          onSelect: () => show(chapter === name ? "all" : name) })),
      ]}>
      {offers.filter(({ next }) => next).map(({ verb, busy, run }, i) => <Button key={verb} size="sm" data-command={verb} variant={i ? "outline" : "solid"} busy={busy} onClick={run}>{taskLabel(verb)}</Button>)}
      {chapter && <TextButton hint={ui("story.all")} onClick={() => show("all")}>{ui(`story.${chapter}`)} ×</TextButton>}
      {members.length > 1 && <PresenceLine expanded={showingTeam} onOpen={() => store.choosePane({ tab: showingTeam ? "work" : "team" })}
        people={members.map(({ row: member }) => ({ state: runOf(member) }))} />}
      {session && <Directions row={row} store={store} visit={visit} />}
      <IconButton icon="search" size="sm" data-command="find" label={ui("find.words")} shortcut="Ctrl+F" pressed={finding.open}
        onClick={() => finding.open ? finding.hide() : finding.show()} />
      <OutputButton />
      <IconButton icon="panelRight" size="sm" data-command="inspect" label={ui("beside.title")} shortcut="Ctrl+Alt+B" aria-expanded={!!column?.shown} onClick={() => column?.turn()} />
    </ConversationHeader>}
    dock={<>
      {now && <ActivityBar activity={now} onAnswer={question ? () => flow.current?.toEntry(question, { mark: true, focus: true }) : undefined} onOpenStep={step => {
        // One of the chat is on this very page, where they spoke last.
        if (!seats?.some(({ row }) => row === step.id)) return void (rows.has(step.id) && visit(step.id));
        const last = linesOf(rows, row).findLast(({ seat }) => seat === step.id);
        if (last) go(last.id);
      }} />}
      {away && <ActivityBar activity={away} onAnswer={settle ?? (away.asks ? () => leadTo(rows, visit, away.asks!) : undefined)} onOpenStep={step => leadTo(rows, visit, step.id)} />}
      <OutputTasks />
      <Box store={store} place={id} editor={editor} visit={visit} go={go} />
      {session && <Foot key={id} store={store} place={id} editor={editor} />}
      {kept && <Keeping store={store} visit={visit} one={kept} close={() => keep(undefined)} />}
      {session && <Choosing store={store} place={id} editor={editor} visit={visit} />}
      {session && <Relaying store={store} place={id} go={go} visit={visit} end={end} />}
    </>}>
    <ConversationFlow key={id} ref={flow} folds={folds} entries={shown} view={view === "words" ? "words" : "full"} together={!!seats} unreadFrom={lines.unread} status={refusal && !entries.length ? "failed" : status || entries.length ? "ready" : "loading"}
      problem={refusal && toldOf(refusal)} onReload={() => store.retry()} earlier={earlier} onEarlier={loadEarlier} onFollowingChange={follow}
      inlineFiles={inlineFiles} menu={menuOf} onQuote={quote => { addQuote(actions, key, quote.text, quote.from); editor.current?.focus("end"); }}
      onCancel={seats && unsay} onEdit={session ? reword : undefined} onBranch={session ? message => {
        const said = rowOf(message);
        if (said && leavable(said)) begin(store, id, { entry: said.evidence.entry!.n });
      } : undefined}
      onAnswer={session && controls(row, status?.asks).composer.includes("send") ? (_, answer) => press(actions, { row: id, version: row.version, verb: "send",
        payload: { text: answerWords(asked(row.question ?? "").choices, answer), to: seats && [leadOf(row)?.row ?? id] } }) : undefined}
      onOpenAttachment={(file, message) => {
        const text = wasGiven(file.id) ? undefined : handed?.(file.id);
        if (wasGiven(file.id)) opener.current(file.id, undefined, message); else if (text !== undefined) opener.current(file.name, text, message);
      }}
      onOpenTarget={(target, on) => {
        if (wasGiven(target)) return opener.current(target, undefined, on);
        const place = lines.leads.get(on), file = place && works.owners?.get(target) === place;
        // What was asked on the way to an answer is listed in its card, and each leads to its own.
        if (file) outputs.open(target); else if (place) leadTo(rows, visit, rows.get(target)?.exchange ? target : place); else opener.current(target);
      }}
      onHandoff={(on, act) => { const place = lines.leads.get(on); if (place && act === "open") leadTo(rows, visit, place); }}
      onOpenChange={(path, call) => {
        const change = call === undefined ? undefined : outputOfCall(outputs.items, call);
        if (change) outputs.open(change.id, path); else opener.current(path);
      }}
      onOpenParticipant={who => {
        if (seats) return store.choosePane({ tab: "team" });
        const known = new Set([...members.map(({ row }) => row), ...[...turnsIn(rows).line.values()].flatMap(turn => bearerOf(rows, turn) ?? [])]), matches = [...known].filter(other => partner(other).id === who.id);
        if (matches.length > 1) store.choosePane({ tab: "team" });
        else if (matches[0] && matches[0].id !== id) visit(matches[0].id);
      }}
      onLink={session ? href => { const path = relative("", href); if (path) opener.current(path); else window.open(href, "_blank", "noopener"); } : undefined}>
      {finding.open && <ConversationFind flow={flow} query={finding.bar.query} onQueryChange={finding.bar.onQueryChange} asked={finding.bar.asked}
        onClose={finding.hide} entries={shown} earlier={earlier} onEarlier={loadEarlier} beyond={before.hits} searching={before.searching}
        onReach={hit => store.reach(hit.id)} onWiden={words => store.seek({ words })} />}
      <ConversationOutline flow={flow} entries={shown} />
    </ConversationFlow>
  </Conversation>;
}

const useProcess = (id: string, entries: ConversationEntry[]) =>
  useMemo(() => outputsFromConversation(id, entries, { adjust: bare, words: lang === "zh-Hans" ? conversationWordsZh : conversationWordsEn }), [id, entries, lang]);

type PlaceProps = { store: Store; id: string; kept: Kept; visit: Visit };

/// A conversation with one agent, or with the ones that took it over from each other.
const Session = part(function Session({ store, id, kept, visit }: PlaceProps) {
  const { rows } = store.read(), row = rows.get(id)!;
  const opener = useRef<Reach>(() => {}), show = useCallback((path: string) => opener.current(path), []);
  const detail = useCallback((act: Row): ReactNode => <ActDetail store={store} session={id} row={act} open={show} />, [store, id, show]);
  const handed = useHanded(store, row)?.materials, plan = useSteps(store, row), { index, earlier } = useIndex(store, row);
  const { settings } = store.read(), lines = entriesOf(row, { rows, receipts: store.receipts(), detail, pictures: store.pictures, handed, settings }), entries = useSteady(lines.entries);
  const process = useProcess(id, entries);
  const works = worksOf(row, lines, process, index?.artifacts, rows), items = useSteady(works.items), turns = useSteady(works.turns), activity = activityOf(row, rows, settings);
  return <Room store={store} row={row} kept={kept} visit={visit} lines={lines} entries={entries} works={{ ...works, items, turns }} opener={opener}
    activity={activity && { ...activity, plan }} more={index?.more ? earlier : undefined} waiting={!index}
    handed={file => handed?.find(({ name, revision }) => name + "/" + revision === file)?.text} />;
});

/// A request and everyone who works on it, told from its first words to its result.
const Task = part(function Task({ store, id, kept, visit }: PlaceProps) {
  const { rows, settings } = store.read(), row = rows.get(id)!, opener = useRef<Reach>(() => {});
  const lines = storyOf(row, rows, settings, store.pictures), entries = useSteady(lines.entries), process = useProcess(id, entries);
  const works = resultsOf(row, lines, rows, process), items = useSteady(works.items), turns = useSteady(works.turns);
  const given = [...row.task!.materials, ...rows.get("place/" + id)?.children.flatMap(line => rows.get(line)?.step?.materials ?? []) ?? []];
  return <Room store={store} row={row} kept={kept} visit={visit} lines={lines} entries={entries} works={{ ...works, items, turns }} opener={opener}
    handed={file => given.find(({ name, revision }) => name + "/" + revision === file)?.text} />;
});

/// A conversation or a task as the place on screen, whichever it is.
export function Place({ store, id, kept, visit }: PlaceProps) {
  return store.read().rows.get(id)?.task ? <Task key={id} store={store} id={id} kept={kept} visit={visit} /> : <Session key={id} store={store} id={id} kept={kept} visit={visit} />;
}
