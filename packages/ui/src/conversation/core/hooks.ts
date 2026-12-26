// Small behaviour every component shares.
import { useCallback, useLayoutEffect, useState, type RefObject } from "react";
import { useActing, type Acting } from "../../foundation/act.ts";
import { stride as strideOf, type Stride } from "../../foundation/focus.ts";
import { useLatestRef } from "../../foundation/hooks.ts";
import { useConversationSettings, useWords } from "../ConversationProvider";
import type { ConversationSize, Handled } from "../types";

export { useControlled, useCopy, useLatestRef as useLatest, useStable } from "../../foundation/hooks.ts";
export { cx, isComposing as composing } from "../../foundation/utils.ts";

export function useSize(size?: ConversationSize): ConversationSize {
  const { size: given } = useConversationSettings();
  return size ?? given;
}

export interface Action<A extends unknown[]> {
  /** Resolves to whether it went through. A second press while one is on its way does nothing. */
  run: (...args: A) => Promise<boolean>;
  busy: boolean;
  error?: string;
  clear: Acting["clear"];
}

/** Runs a callback that may take its time and may fail, for one control. */
export function useAction<A extends unknown[]>(handler: ((...args: A) => Handled) | undefined): Action<A> {
  const words = useWords(), { busy, error, run: act, clear } = useActing(words.failed), latest = useLatestRef(handler);
  const run = useCallback((...args: A) => {
    const work = latest.current;
    return work ? act("press", () => work(...args)) : Promise.resolve(false);
  }, [act, latest]);
  return { run, busy: busy !== undefined, error, clear };
}

/** Whether what is inside is taller than `limit` pixels. It follows the width, because the same words take more lines in a narrow window. `again` changes when the element was drawn anew.
 * With `low` it is known not to be and is not measured: in a long conversation each measuring lays out a row that is out of sight. */
export function useTaller(ref: RefObject<HTMLElement | null>, limit: number, again?: unknown, low = false): boolean {
  const [taller, setTaller] = useState(false);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node || low) return setTaller(false);
    const read = () => setTaller(node.scrollHeight > limit);
    read();
    if (typeof ResizeObserver === "undefined") return;
    const watch = new ResizeObserver(read);
    watch.observe(node);
    return () => watch.disconnect();
  }, [ref, limit, again, low]);
  return taller;
}

/** Where an arrow, Home or End leads in a list that stops at its ends unless told to go round. Undefined for any other key. */
export const stride = (key: string, at: number, count: number, orientation: Stride["orientation"] = "vertical", loop = false): number | undefined =>
  strideOf(key, at, count, { orientation, loop }) ?? undefined;
