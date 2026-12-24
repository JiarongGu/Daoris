/* 一次 @ 或 / 的查询：各来源各自取，各自出错，旧结果留到新结果来。 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { filterOptions } from "../core/options.tsx";
import type { TriggerMatch } from "../core/trigger.ts";
import type { PromptSource, SuggestItem } from "../types.ts";

export type Ranged = SuggestItem & { ranges?: readonly (readonly [number, number])[] };
export interface SuggestGroup {
  source: PromptSource;
  items: readonly Ranged[];
  /** 没有列出来的条数。 */
  rest: number;
  busy: boolean;
  failed?: string;
}

interface Loaded { key: string; items: readonly SuggestItem[]; busy: boolean; failed?: string }

export interface SuggestState {
  groups: readonly SuggestGroup[];
  flat: readonly { source: PromptSource; item: Ranged }[];
  path: readonly SuggestItem[];
  enter: (item: SuggestItem) => void;
  leave: () => void;
  retry: () => void;
  busy: boolean;
}

const none: readonly SuggestItem[] = [];

export function useSuggest(sources: readonly PromptSource[], match: TriggerMatch | undefined, wait = 110): SuggestState {
  const [path, setPath] = useState<readonly SuggestItem[]>(none);
  const [loaded, setLoaded] = useState<Readonly<Record<string, Loaded>>>({});
  const [attempt, setAttempt] = useState(0);
  const latest = useRef(sources);
  useEffect(() => { latest.current = sources; });

  const anchor = match ? `${match.trigger}${match.from}` : "";
  const [seen, setSeen] = useState(anchor);
  // 换了一处触发，从最外层重新开始。
  if (seen !== anchor) { setSeen(anchor); setPath(none); setLoaded({}); }

  const trigger = match?.trigger;
  const mine = useMemo(() => trigger ? sources.filter(source => source.trigger === trigger) : [], [sources, trigger]);
  const names = mine.map(source => source.id).join("\n");
  const query = match?.query ?? "";
  const depth = path.map(item => item.id).join("/");

  useEffect(() => {
    if (!anchor) return;
    const control = new AbortController();
    const asked = latest.current.filter(source => names.split("\n").includes(source.id) && typeof source.items === "function");
    const run = (source: PromptSource) => {
      const key = `${depth}|${query}`;
      const done = (change: Omit<Loaded, "key" | "busy">) => { if (!control.signal.aborted) setLoaded(all => ({ ...all, [source.id]: { ...change, key, busy: false } })); };
      const fail = (reason: unknown) => done({ items: none, failed: reason instanceof Error ? reason.message : String(reason) });
      try {
        const result = (source.items as Exclude<PromptSource["items"], readonly SuggestItem[]>)({ text: query, path, signal: control.signal });
        if (!(result instanceof Promise)) { done({ items: result }); return; }
        setLoaded(all => ({ ...all, [source.id]: { key, items: all[source.id]?.items ?? none, busy: true } }));
        result.then(items => done({ items }), fail);
      } catch (reason) { fail(reason); }
    };
    // 刚打开立刻问；接着打字时停一停再问。
    const timer = setTimeout(() => asked.forEach(run), query ? wait : 0);
    return () => { clearTimeout(timer); control.abort(); };
  }, [anchor, names, query, depth, path, attempt, wait]);

  const groups = useMemo<SuggestGroup[]>(() => mine.flatMap(source => {
    const live = typeof source.items === "function";
    const own = loaded[source.id];
    // 函数来源还没有任何结果，也算在等。
    const busy = live && (!own || own.busy);
    const all: readonly Ranged[] = live ? own?.items ?? none : path.length ? none : filterOptions(source.items as readonly SuggestItem[], query);
    const limit = source.limit ?? 8;
    return [{ source, items: all.slice(0, limit), rest: Math.max(0, all.length - limit), busy, ...(own?.failed === undefined ? {} : { failed: own.failed }) }];
  }), [mine, loaded, query, path]);

  const flat = useMemo(() => groups.flatMap(group => group.items.map(item => ({ source: group.source, item }))), [groups]);
  return {
    groups, flat, path,
    enter: useCallback((item: SuggestItem) => setPath(before => [...before, item]), []),
    leave: useCallback(() => setPath(before => before.slice(0, -1)), []),
    retry: useCallback(() => setAttempt(n => n + 1), []),
    busy: groups.some(group => group.busy),
  };
}
