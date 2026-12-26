/*
  取回来的内容放在这里，一项一格，按会话加编号认。
  会话切走时不必中止：晚到的结果只会落进自己那一格，不可能显示到别的会话里。
*/
import { useCallback, useEffect, useSyncExternalStore } from "react";
import { useLatest } from "../../foundation/hooks.ts";
import { reasonOf } from "../../foundation/utils.ts";
import type { OutputItem, OutputLoadRequest, OutputPiece } from "../types.ts";
import { isLive, isSettled, outputKey } from "./gather.ts";

export interface ContentSlot {
  readonly status: "idle" | "loading" | "ready" | "failed";
  readonly part: OutputLoadRequest["part"];
  /** 为哪一版取的。 */
  readonly revision: string;
  /** 上一次取到的。重新取的时候还在，画面不会空一下。 */
  readonly piece?: OutputPiece;
  /** piece 是不是完整的。 */
  readonly whole: boolean;
  readonly error?: string;
}

const EMPTY: ContentSlot = { status: "idle", part: "preview", revision: "", whole: false };
const LIMIT = 40;

export class ContentStore {
  private readonly slots = new Map<string, ContentSlot>();
  private readonly going = new Map<string, AbortController>();
  private readonly readers = new Map<string, Set<() => void>>();

  readonly read = (key: string): ContentSlot => this.slots.get(key) ?? EMPTY;

  readonly watch = (key: string, notify: () => void): (() => void) => {
    const own = this.readers.get(key) ?? new Set();
    this.readers.set(key, own.add(notify));
    return () => { own.delete(notify); if (!own.size && this.readers.get(key) === own) this.readers.delete(key); };
  };

  private put(key: string, slot: ContentSlot): void {
    this.slots.delete(key);
    this.slots.set(key, slot);
    // 没人在看的旧内容先让出来，再看时重新取。
    for (const old of this.slots.keys()) {
      if (this.slots.size <= LIMIT) break;
      if (!this.readers.has(old) && !this.going.has(old)) this.slots.delete(old);
    }
    this.readers.get(key)?.forEach((notify) => notify());
  }

  async load(key: string, revision: string, part: OutputLoadRequest["part"], work: (signal: AbortSignal) => Promise<OutputPiece | undefined>, failed: string): Promise<void> {
    this.going.get(key)?.abort();
    const control = new AbortController();
    this.going.set(key, control);
    const was = this.read(key);
    this.put(key, { ...was, status: "loading", part, revision, error: undefined });
    try {
      const got = await work(control.signal);
      if (this.going.get(key) !== control) return;
      this.going.delete(key);
      const piece = got ?? (part === "whole" ? was.piece : undefined);
      this.put(key, { status: "ready", part, revision, ...(piece ? { piece } : {}), whole: part === "whole" });
    } catch (error) {
      if (this.going.get(key) !== control) return;
      this.going.delete(key);
      this.put(key, { ...this.read(key), status: "failed", error: reasonOf(error, failed) });
    }
  }

  /** 整个撤掉时中止还在路上的。 */
  dispose(): void {
    for (const [key, control] of this.going) { control.abort(); this.slots.delete(key); }
    this.going.clear();
  }
}

export interface OutputReading {
  piece?: OutputPiece | undefined;
  /** 第一次取，手上什么都没有。 */
  loading: boolean;
  /** 手上有内容，正在取完整的或新的。 */
  refreshing: boolean;
  error?: string | undefined;
  /** 看到的已经是完整的。 */
  whole: boolean;
  /** 现在能不能去取完整的。还在写的不行。 */
  canWhole: boolean;
  load: (part: OutputLoadRequest["part"]) => Promise<void>;
  retry: () => Promise<void>;
}

/** 一项的内容：手上有就用手上的，没有就去取；换了版本重新取。 */
export function useReading(store: ContentStore, item: OutputItem, onLoad: ((item: OutputItem, request: OutputLoadRequest) => Promise<OutputPiece | undefined>) | undefined, failed: string, active = true): OutputReading {
  const key = outputKey(item);
  const subscribe = useCallback((notify: () => void) => store.watch(key, notify), [store, key]);
  const read = () => store.read(key);
  const slot = useSyncExternalStore(subscribe, read, read);
  const revision = `${item.revision ?? item.version ?? ""}:${isSettled(item)}`;
  const given = item.content ? { content: item.content, extent: item.extent } : undefined;
  const load = useLatest((part: OutputLoadRequest["part"]) => onLoad
    ? store.load(key, revision, part, (signal) => onLoad(item, { part, signal }), failed)
    : Promise.resolve());
  const fetchable = active && !given && !!onLoad && item.state !== "queued" && item.state !== "gone";
  const due = slot.revision !== revision || slot.status === "idle";
  useEffect(() => { if (fetchable && due) void load("preview"); }, [fetchable, due, key, revision, load]);
  const grows = !!item.every && isLive(item), again = fetchable && grows && !due && slot.status !== "loading";
  useEffect(() => { if (!again) return; const next = setTimeout(() => void load("preview"), item.every); return () => clearTimeout(next); }, [again, item.every, load]);

  const full = slot.whole && slot.revision === revision && !isLive(item);
  const piece = full ? slot.piece : given ?? slot.piece;
  const busy = slot.status === "loading";
  return {
    piece, whole: full, error: slot.status === "failed" && slot.revision === revision ? slot.error : undefined,
    loading: !piece && (busy || (fetchable && due)), refreshing: !!piece && busy && !grows,
    canWhole: !!onLoad && isSettled(item) && item.state !== "gone" && !full,
    load, retry: () => load(slot.part),
  };
}
