// What helps a reader through a long conversation: the question an answer belongs to stays in sight, every jump has a way back, and the way to an answer is one line.
import { memo, useCallback, useEffect, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, type Ref, type RefObject } from "react";
import { previewText } from "@daoris/documents";
import { IconButton, Button } from "../foundation/Button.tsx";
import { useLatestRef } from "../foundation/hooks.ts";
import { Icon } from "../foundation/Icon.tsx";
import { duration, elapsed, moment } from "./core/clock";
import { reaching, type Spot } from "./core/follow";
import { headingsIn } from "./core/sections";
import { nextStop, stopsOf, type FlowRow, type Stop, type Trail } from "./core/story";
import { StateMark } from "./parts/StateMark";
import { useWords } from "./ConversationProvider";
import { useReadingWords } from "./reading-words";
import { troubleIn, WorkLine, workSummary } from "./ToolCard";
import type { ConversationEntry, ConversationSize, MessageData } from "./types";
import "./base.css";
import "./flow.css";
import "./reading.css";

/** How far below the top of the flow a line has to stand to be clear of the question kept there. */
export const askedRoom = 60;

/** What was asked: the words of the person, or the name of a part they handed out themselves. */
export interface Matter { id: string; text: string; title: string; /** Which of the questions it is. */ n?: number }

/** 顶上那一条和“接着前面这一问”说的是同一件事，都从这里取字。 */
export function useMatters(rows: FlowRow[]): (id: string) => Matter {
  const words = useReadingWords();
  return useMemo(() => {
    const all = new Map<string, MessageData[]>(), known = new Map<string, Matter>();
    for (const { asking, ask, entry } of rows) if (asking && entry.kind === "message") all.set(ask!, [...all.get(ask!) ?? [], entry.message]);
    [...all].forEach(([id, messages], n) => known.set(id, { id, n, text: askText(messages, words.attached), title: messages.map(({ text }) => text).join("\n").slice(0, 1200) }));
    return id => {
      let one = known.get(id);
      if (!one) { const entry = rows.find(row => row.entry.id === id)?.entry, text = entry?.kind === "handoff" ? entry.handoff.title : ""; known.set(id, one = { id, text, title: text }); }
      return one;
    };
  }, [rows, words.attached]);
}

export interface AskedHandle {
  /** 到上一段或下一段问答。没有了就返回 false。 */
  step: (by: 1 | -1) => boolean;
  /** 有别的地方带人去了这一段的开头。人自己滚动以前，顶上不再说它上面那一段。 */
  rest: (stop: string) => void;
}

interface AskedProps {
  rows: FlowRow[];
  matterOf: (id: string) => Matter;
  room: RefObject<HTMLElement | null>;
  list: RefObject<HTMLElement | null>;
  /** 滚出去以后停在顶上。关掉时只剩键盘能用。 */
  shown: boolean;
  /** 去一段问答的开头。 */
  onNavigate: (stop: string) => void;
  onSection: (heading: Element) => void;
  ref?: Ref<AskedHandle>;
}

/** Where the reader is. `known`: the row at the top is part of that stretch, and not of something nobody can place. */
interface Reading { stop: string; known: boolean; who?: string; section?: string; hidden: boolean; led: boolean }
const alike = (a: Reading, b: Reading) => a.stop === b.stop && a.known === b.known && a.who === b.who && a.section === b.section && a.hidden === b.hidden && a.led === b.led;

/** 正在看的这一段答的是哪一问，长回答还写明看到了哪一节。提问还看得见时它不出现，说不准答的是哪一问时也不出现。 */
export function AskedBar({ rows, matterOf, room, list, shown, onNavigate, onSection, ref }: AskedProps) {
  const words = useReadingWords(), say = useWords(), bar = useRef<HTMLDivElement>(null), [at, setAt] = useState<Reading>(), heading = useRef<HTMLElement>(undefined), aimed = useRef<{ stop: string; keep: boolean }>(undefined);
  const stops = useMemo(() => stopsOf(rows), [rows]), asked = useMemo(() => stops.filter(({ at }) => rows[at]!.asking).length, [stops, rows]);
  const latest = useLatestRef({ rows, stops, onGo: onNavigate });

  const read = useCallback(() => {
    const view = room.current, children = list.current?.children, { rows, stops } = latest.current;
    if (!view || !children?.length || !stops.length) return setAt(undefined);
    const top = view.getBoundingClientRect().top, n = reaching(children, top + 8), row = rows[n], found = stops.findLast(stop => stop.at <= n), led = aimed.current;
    const stop = led?.stop ?? found?.id;
    if (!stop || !row) return setAt(undefined);
    const known = !!led || (row.late ? row.late.id : row.ask) === stop, begins = !!found && (row.asking || found.at === n && !passed(children[n]!, top + 8));
    // A jump to a part leaves its heading right below the bar, and from there on that is the part being read.
    heading.current = row.who && row.entry.kind === "message" ? headingsIn(children[n]!).findLast(node => node.getBoundingClientRect().top <= top + askedRoom + 8) : undefined;
    // Stepping from question to question it stays, although the question it names stands right below it.
    const next: Reading = { stop, known, who: known && !led && row.who && voicesIn(rows, found!, stops) > 1 ? row.who.name : undefined, section: heading.current?.textContent?.trim() || undefined, hidden: led ? !led.keep : !known || begins, led: !!led };
    setAt(old => old && alike(old, next) ? old : next);
  }, [room, list, latest]);

  useLayoutEffect(read, [rows, read]);
  useEffect(() => {
    const view = room.current, rowsIn = list.current;
    if (!view || !rowsIn) return;
    let frame = 0;
    const later = () => { frame ||= requestAnimationFrame(() => { frame = 0; read(); }); };
    // Once the reader moves by themselves the bar tells where they are again, not where they were taken.
    const moved = (event: Event) => { if (aimed.current && !(event instanceof KeyboardEvent && event.altKey) && !(event.target instanceof Node && bar.current?.contains(event.target))) { aimed.current = undefined; later(); } };
    const watch = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(later), own = ["wheel", "touchmove", "pointerdown", "keydown"] as const;
    view.addEventListener("scroll", later, { passive: true });
    for (const name of own) view.addEventListener(name, moved, { passive: true });
    watch?.observe(rowsIn);
    return () => {
      view.removeEventListener("scroll", later);
      for (const name of own) view.removeEventListener(name, moved);
      watch?.disconnect();
      cancelAnimationFrame(frame);
    };
  }, [room, list, read]);

  const go = useCallback((stop: string, keep: boolean) => {
    latest.current.onGo(stop);
    aimed.current = latest.current.stops.some(({ id }) => id === stop) ? { stop, keep } : undefined;
    read();
  }, [latest, read]);
  const step = useCallback((by: 1 | -1) => {
    const to = nextStop(latest.current.stops, at?.stop, by, !!at && !at.led && (!at.known || !at.hidden));
    if (to) go(to.id, true);
    return to !== undefined;
  }, [at, go, latest]);
  useImperativeHandle(ref, () => ({ step, rest: stop => { aimed.current = { stop, keep: false }; read(); } }), [step, read]);

  const here = stops.findIndex(({ id }) => id === at?.stop), stop = stops[here], matters = useMemo(() => stop?.of.map(matterOf) ?? [], [stop, matterOf]), text = matters.map(({ text }) => text).filter(Boolean).join(" / ");
  const visible = shown && !!stop && !!text && !at!.hidden, n = matters.length === 1 ? matters[0]!.n : undefined;
  // What it said last stays while it leaves, so it does not empty before it is gone.
  const kept = useRef(text);
  useLayoutEffect(() => { if (text) kept.current = text; }, [text]);
  // One question is gone back to. Where several are answered together, the line that tells of all of them is.
  return <div className="du-conversation-asked"><div ref={bar} role="group" aria-label={words.asked} data-shown={visible || undefined} inert={!visible}>
    <button type="button" className="du-conversation-asked-text" title={matters.map(({ title }) => title).join("\n") || undefined} aria-label={matters.length > 1 ? words.toStart : words.toAsk(text)} onClick={() => stop && go(stop.of.length === 1 ? stop.of[0]! : stop.id, false)}>
      <Icon name="reply" size="sm" /><span>{text || kept.current}</span></button>
    {at?.section && <button type="button" className="du-conversation-asked-section" aria-label={words.toSection(at.section)} title={words.toSection(at.section)} onClick={() => heading.current && onSection(heading.current)}><Icon name="chevronRight" size="xs" /><span>{at.section}</span></button>}
    {at?.who && <span className="du-conversation-asked-who">{at.who}</span>}
    {asked > 1 && n !== undefined && <span className="du-conversation-asked-place" title={words.place(n + 1, asked)}>{say.of(n + 1, asked)}</span>}
    {stops.length > 1 && <span className="du-conversation-asked-steps"><IconButton size="xs" icon="chevronUp" label={words.previousAsk} shortcut="Alt+ArrowUp" hintSide="bottom" disabled={here <= 0 && !!at?.led} onClick={() => step(-1)} />
      <IconButton size="xs" icon="chevronDown" label={words.nextAsk} shortcut="Alt+ArrowDown" hintSide="bottom" disabled={here < 0 || here >= stops.length - 1} onClick={() => step(1)} /></span>}
  </div></div>;
}

/** Whether the line that says what a stretch goes back to has left the view. */
const passed = (row: Element, line: number) => { const own = row.querySelector("[data-late]"); return !own || own.getBoundingClientRect().bottom <= line; };
/** How many speak in a stretch. */
const voicesIn = (rows: FlowRow[], { at }: Stop, stops: Stop[]) => new Set(rows.slice(at, stops.find(stop => stop.at > at)?.at).flatMap(({ who }) => who?.id ?? [])).size;

interface LateLineProps { of: readonly string[]; matterOf: (id: string) => Matter; marked: boolean; onNavigate: (id: string) => void }

/** 回信来的时候，中间已经问过别的了。这一行写明下面接着的是前面哪一问，点它过去。 */
export function LateLine({ of, matterOf, marked, onNavigate }: LateLineProps) {
  const words = useReadingWords(), matters = of.map(matterOf).filter(({ text }) => text), [first] = matters;
  if (!first) return null;
  return <div className="du-conversation-late" data-late="" data-marked={marked || undefined}><span>{matters.length > 1 ? words.lateOf(matters.length) : first.n === undefined ? words.lateSent : words.late}</span>
    {matters.map(({ id, text, title }) => <button key={id} type="button" title={title} aria-label={words.toAsk(text)} onClick={() => onNavigate(id)}><Icon name="reply" size="sm" /><span>{text}</span></button>)}</div>;
}

/** 这一问在下面又有了回答。画在它先停下来的那一轮的末行里，不多占一行。 */
export function LaterPress({ gist, onClick }: { gist: string; onClick: () => void }) {
  const words = useReadingWords();
  return <button type="button" className="du-conversation-later" title={gist || words.later} aria-label={gist ? words.toLater(gist) : words.later} onClick={onClick}><span>{words.later}</span><Icon name="arrowDown" size="sm" /></button>;
}

/** 提问写成一行，连着发的几句接在一起。只带了附件时说附件的名字。 */
export function askText(messages: MessageData[], attached: (names: string) => string): string {
  const files = messages.flatMap(({ attachments = [] }) => attachments.map(({ name }) => name));
  return messages.map(({ text }) => previewText(text, 200)).filter(Boolean).join(" ").slice(0, 200) || (files.length ? attached(files.join("、")) : "");
}

/** Where a thing stands while it is out of sight. */
function useOutOfSight(room: RefObject<HTMLElement | null>, find: () => Element | null | undefined, key: string | undefined): "above" | "below" | undefined {
  const [side, setSide] = useState<"above" | "below">(), latest = useLatestRef(find);
  useEffect(() => {
    setSide(undefined);
    const node = key === undefined ? undefined : latest.current();
    if (!node || typeof IntersectionObserver === "undefined") return;
    const watch = new IntersectionObserver(all => {
      const seen = all.at(-1)!;
      setSide(seen.isIntersecting ? undefined : seen.boundingClientRect.top < (seen.rootBounds?.top ?? 0) ? "above" : "below");
    }, { root: room.current, threshold: 0 });
    watch.observe(node);
    return () => watch.disconnect();
  }, [room, key, latest]);
  return side;
}

interface WaysProps {
  room: RefObject<HTMLElement | null>;
  following: boolean;
  away: boolean;
  unseen: number;
  /** 等人决定的那一条。 */
  waiting?: ConversationEntry;
  find: (entry: string) => Element | null | undefined;
  /** 跳走之前读到的地方。 */
  back?: Spot;
  onLatest: () => void;
  onWaiting: (entry: string) => void;
  onBack: () => void;
  /** 人自己走回去了，不用再给回去的路。 */
  onReturned: () => void;
}

/** 会话流下沿的几条路：回到刚才读的地方、去看等你决定的、回到最新。用得上才出现。 */
export function Ways({ room, following, away, unseen, waiting, find, back, onLatest, onWaiting, onBack, onReturned }: WaysProps) {
  const words = useReadingWords(), say = useWords(), asks = useOutOfSight(room, () => waiting && find(waiting.id), waiting?.id), latest = !following && (away || unseen > 0), left = useRef(false);
  const key = back && `${back.entry}/${back.offset}`, gone = useOutOfSight(room, () => back?.node, key), returned = useLatestRef(onReturned);
  useEffect(() => { left.current = false; }, [key]);
  useEffect(() => { if (gone) left.current = true; else if (left.current && key) { left.current = false; returned.current(); } }, [gone, key, returned]);
  return <div className="du-conversation-flow-ways">
    <Button size="sm" variant="raised" icon="undo" className="du-conversation-flow-way" data-shown={gone ? true : undefined} inert={!gone} onClick={onBack}>{words.back}</Button>
    <Button size="sm" variant="raised" icon={<StateMark state="needs-you" size="xs" />} end={asks === "above" ? "arrowUp" : "arrowDown"} className="du-conversation-flow-way" data-waits data-shown={asks ? true : undefined} inert={!asks} onClick={() => waiting && onWaiting(waiting.id)}>{say.states["needs-you"]}</Button>
    <Button size="sm" variant="raised" icon="arrowDown" className="du-conversation-flow-way du-conversation-flow-latest" data-shown={latest || undefined} inert={!latest} onClick={onLatest}>{unseen > 0 ? say.flow.unseen(unseen) : <span className="du-foundation-hidden">{say.flow.latest}</span>}</Button>
  </div>;
}

interface TrailLineProps { trail: Trail; open: boolean; size: ConversationSize; onToggle: (trail: string) => void }

const same = (a: readonly unknown[], b: readonly unknown[]) => a.length === b.length && a.every((one, n) => one === b[n]);

/** 一轮结束后，走到回答之前的那些事收成的一行。到最后也没做成的地方单独标出来。 */
export const TrailLine = memo(function TrailLine({ trail: { id, entries }, open, size, onToggle }: TrailLineProps) {
  const words = useReadingWords(), say = useWords(), calls = entries.flatMap(entry => entry.kind === "work" ? entry.work.calls : []);
  const thought = entries.reduce((sum, entry) => sum + (entry.kind === "reasoning" && entry.reasoning.endedAt !== undefined ? elapsed(entry.reasoning.startedAt, entry.reasoning.endedAt, 0) ?? 0 : 0), 0);
  // Where it took several turns the last one tells only of itself, so how long all of them took is told here, up to the last reply they waited for.
  const turns = entries.flatMap(entry => entry.kind === "turn" ? [entry.turn] : []), replies = entries.filter(entry => entry.kind === "message" && entry.message.given), until = [turns.at(-1)?.endedAt, replies.at(-1)?.at].map(at => moment(at) ?? 0);
  const took = turns.length ? elapsed(turns[0]!.startedAt, Math.max(...until), 0) ?? 0 : 0, given = entries.flatMap(entry => entry.kind === "handoff" ? [entry.handoff] : []), asked = given.filter(({ asks }) => asks).length, sent = given.length - asked;
  // What was handed out and what came of it are told apart: the reply can stand further down, in the way to a later answer.
  const said = [workSummary(calls, say), sent && words.sent(sent), asked && words.questions(asked), replies.length && words.brought(replies.length), thought >= 1000 && words.thought(duration(thought, say)), took >= 1000 && words.over(duration(took, say))].filter(Boolean) as string[];
  return <article className="du-conversation du-conversation-process" data-size={size} tabIndex={-1} data-anchor={`trail/${id}`} aria-label={words.trail}>
    <WorkLine said={say.list(said.length ? said : [words.steps(entries.length)])} failed={troubleIn(calls).standing.length} open={open} onTurn={() => onToggle(id)} /></article>;
}, (a, b) => a.open === b.open && a.size === b.size && a.onToggle === b.onToggle && a.trail.id === b.trail.id && same(a.trail.entries, b.trail.entries));
