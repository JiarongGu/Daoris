/*
  一个会话的产出由这里统一管：正在看哪一项、放在哪里、跟不跟最新的、看过哪些。
  每个会话各记各的，切走再切回来还是原来的样子。
*/
import { createContext, use, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from "react";
import { announce } from "../foundation/announce.ts";
import { useLatest, useLatestRef, useStable } from "../foundation/hooks.ts";
import { ContentStore } from "./core/content.ts";
import { peekOf } from "./core/facts.ts";
import { bundle, countAfter, isDelivery, isLive, isNews, isSettled, isTrouble, latestOutput, outputsOf, stampOf, standing, type OutputBundle } from "./core/gather.ts";
import type { ShelfPeekSource } from "./shelf/peek.tsx";
import type { OutputHandlers, OutputItem, OutputPlacement, OutputSection, OutputsView, OutputTurn } from "./types.ts";
import { useWords, WordChanges, type OutputsWords } from "./words.ts";

export interface OutputsState {
  session: string;
  /** 只有当前会话的，按发生的先后。 */
  items: readonly OutputItem[];
  turns: readonly OutputTurn[];
  /** 交出了哪几样，每样一行，新的在后。 */
  made: readonly OutputBundle[];
  view: OutputsView;
  /** 正在看的那一项。 */
  current: OutputItem | undefined;
  latest: OutputItem | undefined;
  /** 停在这一项之后，又有几项。 */
  ahead: number;
  /** 做好了或没成、还没看过的。 */
  unseen: ReadonlySet<string>;
  /** 面板现在看得见。 */
  shown: boolean;
  /** 打开一项。面板没开就打开；file 是改动里的哪个文件。 */
  open: (id: string, file?: string) => void;
  /** 回到清单。可以只看一次回复的，也可以保证某一组是展开的。 */
  list: (only?: { turn?: string; section?: OutputSection }) => void;
  place: (placement: OutputPlacement) => void;
  /** 打开和关上之间切换，记得上次放在哪里。 */
  toggle: () => void;
  follow: () => void;
  /** 人动手了，停在当前这一项。 */
  hold: () => void;
  change: (next: Partial<OutputsView>) => void;
  /** 去对话里生成它的地方。那条消息不在时返回 false。 */
  reveal: (item: OutputItem) => Promise<boolean>;
}

interface Inner {
  store: ContentStore; handlers: OutputHandlers; all: readonly OutputItem[]; allTurns: readonly OutputTurn[];
  /** 做好的交付里，打开之前就有得看的。 */
  peeks: ReadonlyMap<OutputItem, ShelfPeekSource>;
  waiting: boolean;
  /** 面板正盖在对话上面，去对话之前要先让开。 */ over: RefObject<boolean>;
}

const State = createContext<OutputsState | null>(null);
const Parts = createContext<Inner | null>(null);

const lost = "产出组件要放在 OutputsProvider 里面。";
export function useOutputs(): OutputsState {
  const state = use(State);
  if (!state) throw new Error(lost);
  return state;
}
export function useOutputParts(): Inner {
  const parts = use(Parts);
  if (!parts) throw new Error(lost);
  return parts;
}

export interface OutputsProviderProps extends OutputHandlers {
  /** 正在看的会话。 */
  session: string;
  /** 按发生的先后排。可以把几个会话的一起给，组件只显示当前会话的；没变的项请保持同一个对象。 */
  items: readonly OutputItem[];
  turns?: readonly OutputTurn[];
  /** 打开原件时借用阅读器。原件不计入回复、交付、未读或跟随。 */
  reference?: OutputItem | undefined;
  /** 当前会话的产出还没取全。取到之前不说没有，也不提醒；取到那一刻已经在的都算看过。 */
  waiting?: boolean;
  /** 第一次看到一个会话时从哪里开始。可以按会话取出上次存下的。 */
  startView?: Partial<OutputsView> | ((session: string) => Partial<OutputsView> | undefined);
  onViewChange?: (session: string, view: OutputsView) => void;
  words?: Partial<OutputsWords>;
  /** 做好了、没成时让读屏说一句，默认开。 */
  announces?: boolean;
  children: ReactNode;
}

const blank: OutputsView = { placement: "closed", following: false, folded: [], query: "", seen: {} };
const noTurns: readonly OutputTurn[] = [];

export function OutputsProvider({ words, ...rest }: OutputsProviderProps) {
  const outer = use(WordChanges);
  const merged = useMemo(() => words || outer ? { ...outer, ...words } : null, [outer, words]);
  return <WordChanges value={merged}><Outputs {...rest} /></WordChanges>;
}

function Outputs({ session, items: all, reference, turns: allTurns = noTurns, waiting = false, startView, onViewChange, announces = true, children, ...given }: Omit<OutputsProviderProps, "words">) {
  const words = useWords();
  const handlers = useStable<OutputHandlers>(given);
  const items = useMemo(() => outputsOf(all, session), [all, session]);
  const turns = useMemo(() => outputsOf(allTurns, session), [allTurns, session]);
  // 只在产出变了时再问一遍。问的是这一次画面里的宿主，它给的条件和清单对得上。
  const peeks = useMemo(() => new Map(items.flatMap((item) => {
    const peek = isDelivery(item) && item.state === "done" ? given.onPeek?.(item) ?? peekOf(item) : undefined;
    return peek ? [[item, peek] as const] : [];
  })), [items]);
  const [store] = useState(() => new ContentStore());
  useEffect(() => () => store.dispose(), [store]);

  // 第一次见到的会话：已经做完的都算看过，之后新做好的才提醒。不在眼前的会话也从这时算起。
  const [views, setViews] = useState<Readonly<Record<string, OutputsView>>>({});
  const fresh = [...new Set([session, ...all.map((item) => item.session)])].filter((id) => !views[id]);
  let known = views;
  if (fresh.length) {
    known = { ...views, ...Object.fromEntries(fresh.map((id) => {
      const start = typeof startView === "function" ? startView(id) : startView;
      const seen = Object.fromEntries(all.filter((item) => item.session === id && isSettled(item)).map((item) => [item.id, stampOf(item)]));
      return [id, { ...blank, seen, ...start }];
    })) };
    setViews(known);
  }
  const view = known[session]!;
  const latest = useMemo(() => latestOutput(items), [items]);
  const current = view.following ? latest : items.find((item) => item.id === view.reading)
    ?? (reference?.session === session && reference.id === view.reading ? reference : undefined);
  const shown = view.placement === "side" || view.placement === "float";
  const over = useRef(false);
  /** 上次放在哪里，再打开时还放那里。 */
  const spot = useRef<Record<string, "side" | "float">>({});

  const changed = useLatest(onViewChange);
  const now = useLatestRef({ session, view, items, latest, current });
  const change = useCallback((next: Partial<OutputsView>) => {
    const { session: at, view: was } = now.current;
    if (Object.entries(next).every(([name, value]) => Object.is(was[name as keyof OutputsView], value))) return;
    const view = { ...was, ...next };
    if (view.placement === "side" || view.placement === "float") spot.current[at] = view.placement;
    now.current.view = view;
    setViews((before) => ({ ...before, [at]: view }));
    changed(at, view);
  }, [now, changed]);

  // 清单晚到时，从取全的那一刻算起，旧的不会全成了没看过的。也告诉宿主一声，离开期间新做好的回来时才认得出。
  const based = useRef(new Set<string>());
  useLayoutEffect(() => {
    if (waiting || based.current.has(session)) return;
    based.current.add(session);
    if ((typeof startView === "function" ? startView(session) : startView)?.seen) return;
    change({ seen: { ...Object.fromEntries(items.filter(isSettled).map((item) => [item.id, stampOf(item)])), ...now.current.view.seen } });
  // 只在取全的那一刻。
  }, [waiting, session]);

  const acts = useMemo(() => {
    const visible = () => {
      const { session: at, view: { placement } } = now.current;
      return placement === "side" || placement === "float" ? placement : spot.current[at] ?? "side";
    };
    const mark = () => now.current.latest?.id;
    return {
      open: (id: string, file?: string) => change({ placement: visible(), reading: id, following: false, mark: mark(), file }),
      list: (only?: { turn?: string; section?: OutputSection }) => {
        const { folded } = now.current.view, section = only?.section;
        change({ placement: visible(), reading: undefined, following: false, mark: undefined, ...(only ? { query: "", turn: only.turn } : {}), ...(section && folded.includes(section) ? { folded: folded.filter((one) => one !== section) } : {}) });
      },
      place: (placement: OutputPlacement) => change({ placement }),
      toggle: () => { const { placement } = now.current.view; change({ placement: placement === "side" || placement === "float" ? "closed" : visible() }); },
      follow: () => change({ placement: visible(), following: true, reading: now.current.latest?.id, mark: undefined, file: undefined }),
      hold: () => { const { view, latest } = now.current; if (view.following && latest) change({ following: false, reading: latest.id, mark: mark() }); },
      reveal: async (item: OutputItem) => {
        const found = await handlers.onReveal?.(item) !== false;
        if (found && over.current) change({ placement: "tucked" });
        return found;
      },
    };
  }, [now, change, handlers]);

  // 看得见的那一项就算看过；看着它做完，也不再提醒。
  const stamp = current && current !== reference && isSettled(current) ? stampOf(current) : undefined;
  useEffect(() => {
    if (shown && current && stamp !== undefined && view.seen[current.id] !== stamp) change({ seen: { ...view.seen, [current.id]: stamp } });
  }, [shown, current, stamp, view.seen, change]);
  const made = useMemo(() => bundle(items.filter(isDelivery)), [items]);
  const unseen = useMemo(() => { const rows = standing(made); return new Set(waiting ? [] : items.filter((item) => isNews(item, view.seen) && (!isDelivery(item) || rows.has(item.id))).map((item) => item.id)); }, [items, made, view.seen, waiting]);

  const states = useRef<{ session: string; of: Map<string, boolean> } | null>(null);
  useEffect(() => {
    const before = states.current;
    states.current = { session, of: new Map(items.map((item) => [item.id, isLive(item)])) };
    if (!announces || before?.session !== session) return;
    const done = items.findLast((item) => before.of.get(item.id) !== undefined && before.of.get(item.id) !== isLive(item) && isSettled(item) && (isTrouble(item) || isDelivery(item) || item.background));
    if (done && done.state !== "stopped") announce(isTrouble(done) ? words.broke(done.title) : words.made(done.title));
  }, [items, session, announces, words]);

  const value = useMemo<OutputsState>(() => ({
    session, items, turns, made, view, current, latest, unseen, shown, ahead: view.following ? 0 : countAfter(items, view.mark), change, ...acts,
  }), [session, items, turns, made, view, current, latest, unseen, shown, change, acts]);
  const parts = useMemo<Inner>(() => ({ store, handlers, all, allTurns, peeks, waiting, over }), [store, handlers, all, allTurns, peeks, waiting]);
  return <Parts value={parts}><State value={value}>{children}</State></Parts>;
}
