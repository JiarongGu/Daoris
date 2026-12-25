import { useCallback, useMemo, useRef, useState } from "react";
import { useActing } from "../../foundation/act.ts";
import { reasonOf as sharedReason } from "../../foundation/utils.ts";
import type { Awaitable } from "./types.ts";

export interface Task {
  pending: boolean;
  /** 上一次失败的原因；下一次开始时清掉。 */
  error: string | undefined;
  /** 执行一个可能异步的动作。成功返回 true；失败记下原因并返回 false，不向外抛。 */
  run: (action: () => Awaitable<unknown>) => Promise<boolean>;
  clear: () => void;
}

const failed = "没有完成，请再试一次";
export const reasonOf = (error: unknown): string => sharedReason(error, failed);

/** 宿主回调的进行中与失败。重复按下只算一次。 */
export function useTask(): Task {
  const { busy, problem: error, run: act, clear } = useActing(failed);
  const pending = busy !== undefined;
  const run = useCallback((action: () => Awaitable<unknown>) => act("task", action), [act]);
  return useMemo(() => ({ pending, error, run, clear }), [pending, error, run, clear]);
}

export interface Selection {
  ids: ReadonlySet<string>;
  has: (id: string) => boolean;
  /** range 为真时从上一次点的那一项连选到这一项。 */
  toggle: (id: string, range?: boolean) => void;
  all: () => void;
  clear: () => void;
}

/** 多选。列表变短后，已经不在的项自动离开选择。 */
export function useSelection(order: readonly string[]): Selection {
  const [picked, setPicked] = useState<ReadonlySet<string>>(new Set());
  const last = useRef<string>(undefined);
  const ids = useMemo(() => {
    const known = new Set(order);
    return new Set([...picked].filter((id) => known.has(id)));
  }, [picked, order]);
  const toggle = (id: string, range = false) => {
    const next = new Set(ids);
    const from = last.current === undefined ? -1 : order.indexOf(last.current);
    const to = order.indexOf(id);
    if (range && from >= 0 && to >= 0) {
      for (const each of order.slice(Math.min(from, to), Math.max(from, to) + 1)) next.add(each);
    } else if (!next.delete(id)) next.add(id);
    last.current = id;
    setPicked(next);
  };
  return { ids, has: (id) => ids.has(id), toggle, all: () => setPicked(new Set(order)), clear: () => setPicked(new Set()) };
}

/** 外面的值变了就跟上，自己改动期间不被冲掉。 */
export function useDraft(value: string): { draft: string; setDraft: (next: string) => void; dirty: boolean; reset: () => void } {
  const [base, setBase] = useState(value);
  const [draft, setDraft] = useState(value);
  if (base !== value) {
    setBase(value);
    if (draft === base) setDraft(value);
  }
  return { draft, setDraft, dirty: draft !== value, reset: () => setDraft(value) };
}
