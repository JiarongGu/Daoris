// Finding words in a conversation and going on from there. The strip stands above the flow and takes its own room, so it never lies over what was found.
import { use, useCallback, useDeferredValue, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { createPortal } from "react-dom";
import { firstRect } from "../documents/core/dom.ts";
import { Button, IconButton } from "../foundation/Button.tsx";
import { useRoving } from "../foundation/hooks.ts";
import { Spinner } from "../foundation/Spinner.tsx";
import { finder, hitOf, keepPainted, locate, placeOf, readTo, soughtOf, type Match, type Painting } from "./core/find";
import { moment, useNow, when } from "./core/clock";
import { composing, useAction, useControlled, useLatest, useSize } from "./core/hooks";
import { FrameContext } from "./core/Seek";
import type { ConversationFlowHandle } from "./Flow";
import { HitLine } from "./list/Row";
import { Problem } from "./parts/Bar";
import { useConversationSettings, useWords } from "./ConversationProvider";
import type { ConversationEntry, ConversationHit, ConversationSize, Handled } from "./types";
import "./base.css";
import "./find.css";

export interface ConversationFindProps {
  flow: RefObject<ConversationFlowHandle | null>;
  /** 与 `ConversationFlow` 相同的那一份。 */
  entries: ConversationEntry[];
  onClose: () => void;
  /** 由外面控制要找的字时填写。 */
  query?: string;
  defaultQuery?: string;
  onQueryChange?: (query: string) => void;
  /** 每变一次，就把焦点移回输入框并选中里面的字。 */
  asked?: number;
  /** 还没载入的更早内容里命中的地方，新的在前。与已经载入的重复时只算一次。 */
  beyond?: ConversationHit[];
  /** 还在找更早的。 */
  searching?: boolean;
  /** 去 `beyond` 里的一处：把装着它的那段内容载入 `entries`。载入后这里自己停到那几个字上。 */
  onReach?: (hit: ConversationHit) => Handled;
  /** 与 `ConversationFlow` 相同。前面还有没载入的内容时，找到头了可以接着载入再找。 */
  earlier?: "none" | "more" | "loading" | "failed";
  onLoadEarlier?: () => void;
  /** 改到所有对话里找同样的字。 */
  onWiden?: (query: string) => void;
  /** 一打开就列出每一处。 */
  defaultListed?: boolean;
  size?: ConversationSize;
}

const nearby = 300;

/** 在一段对话里查找：说过的话、思考、工具的来去、附件、交付和各种卡片，收起的也找得到。 */
export function ConversationFind({ flow, entries, onClose, query: held, defaultQuery = "", onQueryChange, asked, beyond, searching, onReach, earlier = "none", onLoadEarlier, onWiden, defaultListed = false, size }: ConversationFindProps) {
  const words = useWords(), say = words.find, scale = useSize(size), frame = use(FrameContext), list = useId(), field = useRef<HTMLInputElement>(null), results = useRef<HTMLDivElement>(null);
  const [query, setQuery] = useControlled(held, defaultQuery, onQueryChange), wanted = useDeferredValue(query.trim()), [listed, setListed] = useState(defaultListed);

  const shown = useMemo(() => frame ? entries.filter(frame.shows) : entries, [entries, frame?.shows]), look = useMemo(() => finder(wanted), [wanted]), { matches, capped } = useMemo(() => look(shown), [look, shown]);
  const loaded = useMemo(() => new Set(entries.map(({ id }) => id)), [entries]), before = useMemo(() => wanted ? (beyond ?? []).filter(({ entry }) => !loaded.has(entry)) : [], [beyond, loaded, wanted]);

  // Kept by what it is and not by its number, so words written meanwhile and earlier ones coming in change nothing for the reader.
  const [at, setAt] = useState<string>(), last = useRef(0), told = matches.findIndex(({ key }) => key === at), n = told >= 0 ? told : Math.min(last.current, matches.length - 1), current: Match | undefined = matches[n];
  useLayoutEffect(() => { last.current = Math.max(0, n); }, [n]);
  /** The words are in something the flow does not show. */
  const [inside, setInside] = useState<string>(), [lost, setLost] = useState(false), sought = useMemo(() => current && soughtOf(current), [current?.key, current?.piece]);

  const latest = useLatest({ matches, shown, at, sought });
  const asking = useRef<{ key?: string; loading: boolean }>(undefined);
  const show = useCallback((match: Match) => {
    asking.current = undefined;
    setAt(match.key);
    setInside(undefined);
    setLost(false);
    flow.current?.toPlace(placeOf(match), { passing: true, onArrive: drawn => setInside(drawn ? undefined : match.key) });
  }, [flow]);

  /** Where a reader looks first: the last place down to the lower edge of what they see. */
  const nearestTo = useCallback(() => {
    const { matches, shown } = latest.current, now = frame?.seeking.now(), same = now && matches.find(({ key }) => key === now.key);
    if (same || !matches.length) return same;
    const to = shown.findIndex(({ id }) => id === readTo(flow.current?.room()));
    if (to < 0) return matches.at(-1);
    const above = new Set(shown.slice(0, to + 1).map(({ id }) => id)), view = flow.current!.room()!, edge = shown[to]!.id, row = view.querySelector(`[data-entry="${CSS.escape(edge)}"]`), foot = view.getBoundingClientRect().bottom;
    // The entry at the lower edge may go on far below it. Of its places, those under the edge are not where the reader is.
    const below = (match: Match) => { const range = match.entry === edge && row ? locate(row, soughtOf(match)) : undefined; return !!range && firstRect(range).top > foot; };
    return matches.findLast(match => above.has(match.entry) && !below(match)) ?? matches.find(({ entry }) => entry === edge) ?? matches[0];
  }, [latest, flow, frame?.seeking]);

  // Only typing goes somewhere by itself. Opening the strip, or having its word changed from outside, leaves the reader where they are.
  const typed = useRef(false);
  useEffect(() => {
    const { matches } = latest.current, led = typed.current;
    typed.current = false;
    asking.current = undefined;
    if (!wanted) { setAt(undefined); setInside(undefined); return; }
    const to = matches.find(({ key }) => key === latest.current.at) ?? nearestTo();
    if (to && led) show(to); else setAt(to?.key);
  }, [wanted, latest, nearestTo, show]);
  useEffect(() => frame?.seeking.subscribe(() => { const now = frame.seeking.now(); if (now?.text && latest.current.matches.some(({ key }) => key === now.key)) setAt(now.key); }), [frame?.seeking, latest]);

  const painting = useRef<Painting>(undefined), has = useMemo(() => new Set(matches.map(({ entry }) => entry)), [matches]), having = useLatest(has);
  useEffect(() => {
    const view = flow.current?.room();
    if (!view || !wanted) return;
    const painted = painting.current = keepPainted(view, wanted, entry => having.current.has(entry), () => latest.current.sought);
    return () => { painted.stop(); painting.current = undefined; };
  }, [flow, wanted, having, latest]);
  useEffect(() => { painting.current?.again(); }, [sought, has]);
  const rest = useLatest(frame?.rest);
  useEffect(() => () => rest.current?.(), [rest]);

  const head = frame ? frame.head : undefined, ready = head !== null;
  useEffect(() => { if (ready) { field.current?.focus({ preventScroll: true }); field.current?.select(); } }, [ready, asked]);

  // What is not loaded yet is asked for, and gone to as soon as it is there.
  const reach = useAction(onReach), [reaching, setReaching] = useState<ConversationHit>(), wants = useLatest(reaching);
  const fetch = (hit: ConversationHit) => {
    if (reach.busy) return;
    setReaching(hit);
    setLost(false);
    // Said to be loaded and still not there: better told than waited for.
    void reach.run(hit).then(went => { if (went) setTimeout(() => { if (wants.current === hit) { setReaching(undefined); setLost(true); } }, 1500); else setReaching(undefined); });
  };
  useEffect(() => {
    // Which entry holds it may be known only once it is here, so the hit is read again as it stands now.
    const hit = reaching && (beyond?.find(({ id }) => id === reaching.id) ?? reaching);
    if (!hit || !loaded.has(hit.entry)) return;
    setReaching(undefined);
    const place = hit.place ?? { entry: hit.entry, text: wanted };
    flow.current?.toPlace(place, { passing: true, onArrive: drawn => setInside(drawn ? undefined : frame?.seeking.now()?.key) });
  }, [reaching, beyond, loaded, wanted, flow, frame?.seeking]);
  // Loaded earlier parts are looked through from where the reader was: the next older place after the one shown.
  useEffect(() => {
    const ask = asking.current;
    if (!ask) return;
    if (earlier === "loading") { ask.loading = true; return; }
    const older = ask.key === undefined ? matches.at(-1) : matches[matches.findIndex(({ key }) => key === ask.key) - 1];
    if (older) show(older); else if (ask.loading || earlier !== "more") asking.current = undefined;
  }, [earlier, matches, show]);
  const loadMore = onLoadEarlier && (() => { asking.current = { key: current?.key, loading: false }; onLoadEarlier(); });

  const visible = () => {
    const view = flow.current?.room(), row = current && view?.querySelector(`[data-entry="${CSS.escape(current.entry)}"]`), box = row?.getBoundingClientRect(), frame = view?.getBoundingClientRect();
    return !!box && !!frame && box.bottom > frame.top && box.top < frame.bottom;
  };
  const step = (by: 1 | -1) => {
    if (!current) { if (by < 0 && before[0] && onReach) fetch(before[0]); return; }
    // The first press after opening goes to the place the number already tells, unless it is before the reader's eyes.
    if (frame?.seeking.now()?.key !== current.key && !visible()) return show(current);
    if (by < 0 && n === 0 && before[0] && onReach) return fetch(before[0]);
    show(matches[(n + by + matches.length) % matches.length]!);
  };

  const inList = () => results.current?.querySelector<HTMLElement>("[aria-current]") ?? results.current?.querySelector<HTMLElement>("button");
  const keyed = (event: KeyboardEvent) => {
    if (composing(event)) return;
    const typing = event.target === field.current;
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      if (typing || !results.current?.contains(event.target as Node)) onClose(); else field.current?.focus({ preventScroll: true });
    } else if (event.key === "Enter" && typing) { event.preventDefault(); step(event.shiftKey ? 1 : -1); }
    else if (event.key === "ArrowDown" && typing && matches.length + before.length) {
      event.preventDefault();
      if (listed) inList()?.focus({ preventScroll: true });
      else { setListed(true); requestAnimationFrame(() => inList()?.focus({ preventScroll: true })); }
    }
  };

  const opener = inside !== undefined && inside === current?.key ? frame?.openerOf(placeOf(current)) : undefined, none = !!wanted && !matches.length;
  const atEnd = !!wanted && n <= 0, more = atEnd && earlier !== "none" && !!onLoadEarlier && !before.length;
  let note: ReactNode;
  if (reaching && reach.busy) note = <><Spinner size="sm" /><span>{say.reaching}</span></>;
  else if (reach.error || lost) note = <Problem>{reach.error ?? say.reached}</Problem>;
  else if (inside !== undefined && inside === current?.key) note = <><span>{say.within(current?.piece.about?.split(/[\\/]/).at(-1) ?? "")}</span>{opener && <Button size="xs" variant="ghost" onClick={opener}>{say.open}</Button>}</>;
  else if (atEnd && searching) note = <><Spinner size="sm" /><span>{say.searching}</span></>;
  else if (more && earlier === "loading") note = <><Spinner size="sm" /><span>{say.loadingMore}</span></>;
  else if (none && before.length) note = <><span>{say.further(before.length)}</span>{onReach && <Button size="xs" variant="ghost" onClick={() => fetch(before[0]!)}>{say.go}</Button>}</>;
  else if (more || none && onWiden) note = <><span>{more ? none ? say.noneYet : say.more : say.none}</span>{more && <Button size="xs" variant="ghost" onClick={loadMore}>{earlier === "failed" ? words.retry : say.loadMore}</Button>}{none && onWiden && <Button size="xs" variant="ghost" onClick={() => onWiden(wanted)}>{say.widen}</Button>}</>;

  const all = matches.length + (capped ? 0 : before.length), number = !all ? "" : n < 0 ? say.total(all) : `${words.of(n + 1 + (capped ? 0 : before.length), all)}${capped ? "+" : ""}`;
  const strip = <search className="du-conversation du-conversation-find" data-size={scale} onKeyDown={keyed}>
    <div className="du-conversation-find-line">
      <input ref={field} type="text" value={query} placeholder={say.placeholder} aria-label={say.label} enterKeyHint="search" autoComplete="off" spellCheck={false} onChange={event => { typed.current = true; setQuery(event.target.value); }} />
      <span className="du-conversation-find-count" role="status" title={current ? say.count(n + 1 + (capped ? 0 : before.length), all) : undefined}>{wanted ? all ? number : searching ? "" : say.none : ""}</span>
      <span className="du-conversation-find-acts">
        <IconButton size="sm" icon="chevronUp" label={say.previous} shortcut="Enter" hintSide="bottom" disabled={!all} onClick={() => step(-1)} />
        <IconButton size="sm" icon="chevronDown" label={say.next} shortcut="Shift+Enter" hintSide="bottom" disabled={!matches.length} onClick={() => step(1)} />
        <IconButton size="sm" icon="list" label={say.list} hintSide="bottom" pressed={listed} aria-controls={list} disabled={!all && !listed} onClick={() => setListed(!listed)} />
      </span>
      <IconButton size="sm" icon="close" label={words.close} shortcut="Esc" hintSide="bottom" onClick={onClose} />
    </div>
    {note && <div className="du-conversation-find-note" role="status">{note}</div>}
    {listed && all > 0 && <Results id={list} ref={results} matches={matches} at={n} before={before} query={wanted} onShow={show} onReach={onReach && fetch} onUp={() => field.current?.focus({ preventScroll: true })} />}
  </search>;
  return head === null ? null : head ? createPortal(strip, head) : strip;
}

interface ResultsProps { id: string; ref: RefObject<HTMLDivElement | null>; matches: Match[]; at: number; before: ConversationHit[]; query: string; onShow: (match: Match) => void; onReach?: (hit: ConversationHit) => void; onUp: () => void }

/** Every place in a line. Only those around the one that is shown are drawn. */
function Results({ id, ref, matches, at, before, query, onShow, onReach, onUp }: ResultsProps) {
  const words = useWords(), say = words.find, { locale } = useConversationSettings(), now = useNow(true, "minute"), roving = useRoving({ selector: "button", orientation: "vertical", loop: false });
  const from = Math.max(0, Math.min(at - nearby / 2, matches.length - nearby)), part = matches.slice(from, from + nearby), older = from === 0 ? before.slice(0, nearby) : [], current = matches[at]?.key;
  useLayoutEffect(() => {
    const view = ref.current, node = view?.querySelector("[aria-current]");
    if (!view || !node) return;
    const box = node.getBoundingClientRect(), frame = view.getBoundingClientRect(), off = box.top < frame.top + 24 ? box.top - frame.top - 24 : box.bottom > frame.bottom - 8 ? box.bottom - frame.bottom + 8 : 0;
    if (off) view.scrollTop += off;
  }, [ref, current]);
  const line = (hit: ConversationHit, key: string, press: () => void) => { const at = moment(hit.at); return <li key={key}><button type="button" tabIndex={key === current || current === undefined ? 0 : -1} aria-current={key === current || undefined} onClick={press}>
    <HitLine hit={hit} query={query} />{at !== undefined && <time dateTime={new Date(at).toISOString()}>{when(at, now, words, locale)}</time>}</button></li>; };
  return <div ref={ref} id={id} className="du-conversation-find-list" role="group" aria-label={say.results} onKeyDown={event => {
    if (event.key === "ArrowUp" && event.target === event.currentTarget.querySelector("button")) { event.preventDefault(); onUp(); } else roving(event);
  }}>
    {older.length > 0 && <><h4>{say.beyond}</h4><ul>{[...older].reverse().map(hit => line(hit, hit.id, () => onReach?.(hit)))}</ul></>}
    {part.length > 0 && <ul>{part.map(match => line(hitOf(match, ""), match.key, () => onShow(match)))}</ul>}
    {part.length < matches.length && <p>{say.nearby(nearby)}</p>}
  </div>;
}

export interface ConversationFinding {
  open: boolean;
  /** 打开查找，已经打开时把焦点移回输入框。给了文字就找它。 */
  show: (text?: string) => void;
  /** 收起查找。停在看到的地方，焦点回到正在读的那一条。 */
  hide: () => void;
  /** 放在整个对话的外层：Ctrl+F（Mac 上是 Command+F）打开查找，选中的字直接拿来找。 */
  onKeyDown: (event: KeyboardEvent) => void;
  /** 交给 `ConversationFind`。 */
  bar: Pick<ConversationFindProps, "flow" | "query" | "onQueryChange" | "asked" | "onClose">;
}

/** 一段对话的查找开没开、在找什么。收起再打开，上次找的字还在。 */
export function useConversationFind(flow: RefObject<ConversationFlowHandle | null>): ConversationFinding {
  const [open, setOpen] = useState(false), [query, setQuery] = useState(""), [asked, setAsked] = useState(0);
  const show = useCallback((text?: string) => { if (text !== undefined) setQuery(text); setOpen(true); setAsked(n => n + 1); }, []);
  const hide = useCallback(() => { setOpen(false); flow.current?.focus(); }, [flow]);
  const onKeyDown = useCallback((event: KeyboardEvent) => {
    if (event.defaultPrevented || event.altKey || event.shiftKey || !(event.ctrlKey || event.metaKey) || event.key.toLowerCase() !== "f") return;
    event.preventDefault();
    const selection = document.getSelection(), text = selection && !selection.isCollapsed && flow.current?.room()?.contains(selection.anchorNode) ? selection.toString().trim() : "";
    show(text && text.length <= 80 && !text.includes("\n") ? text : undefined);
  }, [flow, show]);
  return { open, show, hide, onKeyDown, bar: { flow, query, onQueryChange: setQuery, asked, onClose: hide } };
}
