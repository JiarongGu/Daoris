// What each conversation keeps while another one is on screen: the words not sent yet, and the line that was being read.
import { useCallback, useLayoutEffect, useMemo, useRef, useState, type RefObject } from "react";
import { useLatest } from "./hooks";
import { nearEnd, readingRow, topOf as top } from "./follow";
import type { Folds } from "./seek";

export interface ConversationDrafts<T> {
  /** 某个对话的草稿。没写过时是 undefined。 */
  of: (id: string) => T | undefined;
  /** 存下草稿。空的草稿不留。 */
  set: (id: string, draft: T | undefined) => void;
  /** 哪些对话里有没发的话，给列表标出来。 */
  ids: ReadonlySet<string>;
}

export interface ConversationDraftsOptions<T> {
  initial?: Record<string, T>;
  /** 什么算没写。不写时，空文字和空数组算。 */
  blank?: (draft: T) => boolean;
  /** 每次改动后通知，宿主可以存起来，下次打开还在。 */
  onChange?: (drafts: Record<string, T>) => void;
}

const nothing = (draft: unknown) => draft === undefined || draft === null || typeof draft === "string" && !draft.trim() || Array.isArray(draft) && !draft.length;

/** 每个对话各有一份草稿，互不影响。草稿可以是文字，也可以是输入区自己的格式。 */
export function useConversationDrafts<T>({ initial, blank = nothing, onChange }: ConversationDraftsOptions<T> = {}): ConversationDrafts<T> {
  const [drafts, setDrafts] = useState<Record<string, T>>(initial ?? {}), latest = useLatest({ blank, onChange }), held = useRef(drafts);
  const set = useCallback((id: string, draft: T | undefined) => {
    const { [id]: before, ...rest } = held.current;
    if (draft === before) return;
    held.current = draft === undefined || latest.current.blank(draft) ? rest : { ...held.current, [id]: draft };
    setDrafts(held.current);
    latest.current.onChange?.(held.current);
  }, [latest]);
  return useMemo(() => ({ of: id => drafts[id], set, ids: new Set(Object.keys(drafts)) }), [drafts, set]);
}

/** 看到哪里：最上面露出的是哪一条，露出多少。停在最新处时 `end` 为真，那一条收在过程里时 `shut` 为真。`folds` 记着人展开和收起过什么。 */
export interface ReadingPlace { entry?: string; offset: number; end: boolean; shut?: boolean; folds?: Folds }

function read(room: HTMLElement): ReadingPlace {
  const line = top(room), row = readingRow(room.querySelector('[role="feed"]')?.children, line);
  return { entry: row?.dataset.entry, offset: row ? top(row) - line : 0, end: nearEnd(room), shut: row?.dataset.trail === "shut" };
}

export interface ReadingPlaceOptions {
  /** 内容载入好了没有。没好之前不恢复。 */
  ready?: boolean;
  /** 这次不恢复，例如正要跳到搜索命中的那一条。有没看过的内容时照常恢复，它们在下面等着。 */
  skip?: boolean;
  /** 自己给一份，离开过的都记在里面。要跨重启留着，开始时放进上次存下的，再用 `onRest` 存新的。 */
  places?: Map<string, ReadingPlace>;
  /** 停下来看了一会儿、换走或者关窗时告诉你哪个对话看到了哪里。滚动途中不说。 */
  onRest?: (place: ReadingPlace, id: string) => void;
}

/** Reading rests once nothing has moved for this long. */
const resting = 400;

/**
 * 切回一个对话时，停在上次看到的那一行，展开过的还是展开的。
 * 传入 `ConversationFlow` 的 ref 和对话编号，把返回的那一份交给 `ConversationFlow` 的 `folds`，并照常给它写上 `key={id}`。上次停在最新处的，仍从最新处或未读处打开。
 */
export function useReadingPlace(flow: RefObject<{ room: () => HTMLElement | null; resume: (place: ReadingPlace) => boolean } | null>, id: string, { ready = true, skip = false, places, onRest }: ReadingPlaceOptions = {}): Folds {
  const [own] = useState(() => new Map<string, ReadingPlace>()), latest = useLatest({ skip, onRest }), kept = places ?? own, folds = useMemo(() => kept.get(id)?.folds ?? {}, [kept, id]);
  useLayoutEffect(() => {
    const room = flow.current?.room();
    if (!room || !ready) return;
    const before = latest.current.skip ? undefined : kept.get(id);
    if (before && !before.end) flow.current!.resume(before);
    let timer: ReturnType<typeof setTimeout> | undefined;
    const rest = () => {
      if (timer === undefined) return;
      clearTimeout(timer);
      timer = undefined;
      latest.current.onRest?.(kept.get(id)!, id);
    };
    const note = () => {
      if (!room.isConnected || !room.clientHeight) return;
      kept.set(id, { ...read(room), folds });
      clearTimeout(timer);
      timer = setTimeout(rest, resting);
    };
    window.addEventListener("pagehide", rest);
    room.addEventListener("scroll", note, { passive: true });
    // What is opened or written below moves the foot away without a scroll.
    const watch = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(note);
    if (room.firstElementChild) watch?.observe(room.firstElementChild);
    return () => {
      room.removeEventListener("scroll", note);
      window.removeEventListener("pagehide", rest);
      watch?.disconnect();
      rest();
    };
  }, [flow, id, ready, latest, kept, folds]);
  return folds;
}
