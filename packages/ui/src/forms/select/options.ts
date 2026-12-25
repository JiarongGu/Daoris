import { useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { useEvent } from "../core/base.ts";
import { matchText } from "../core/match.ts";

export type OptionValue = string | number;

export interface Option<V extends OptionValue = string> {
  value: V;
  label: string;
  /** 第二行小字 */
  description?: string;
  icon?: ReactNode;
  /** 右侧的附加信息：快捷键、数量、状态 */
  end?: ReactNode;
  /** 同名的归到一组，组的先后按第一次出现 */
  group?: string;
  /** 停用；写成一句话就是停用的原因，会显示出来 */
  disabled?: boolean | string;
  /** 搜得到但不显示的词：别名、英文、多音字读音 */
  keywords?: readonly string[];
}

export type Row<V extends OptionValue> =
  | { kind: "group"; key: string; label: string }
  | { kind: "option"; key: string; option: Option<V>; ranges: [number, number][] }
  | { kind: "create"; key: string; text: string };

export type Filter<V extends OptionValue> = boolean | ((option: Option<V>, query: string) => boolean);

export function buildRows<V extends OptionValue>(
  options: readonly Option<V>[], query: string, filter: Filter<V> = true, create = false,
): Row<V>[] {
  const wanted = query.trim();
  const groups = new Map<string, { option: Option<V>; ranges: [number, number][]; score: number }[]>();
  let exact = false;
  for (const option of options) {
    let ranges: [number, number][] = [];
    let score = 0;
    if (wanted && filter !== false) {
      if (typeof filter === "function") {
        if (!filter(option, wanted)) continue;
      } else {
        const found = matchText(option.label, wanted, option.keywords);
        if (!found) continue;
        ranges = found.ranges;
        score = found.score;
      }
    }
    if (option.label.toLowerCase() === wanted.toLowerCase()) exact = true;
    const group = option.group ?? "";
    const list = groups.get(group);
    if (list) list.push({ option, ranges, score });
    else groups.set(group, [{ option, ranges, score }]);
  }
  const rows: Row<V>[] = [];
  const named = [...groups.entries()];
  if (wanted) {
    for (const [, list] of named) list.sort((a, b) => b.score - a.score);
    named.sort((a, b) => (b[1][0]?.score ?? 0) - (a[1][0]?.score ?? 0));
  }
  for (const [group, list] of named) {
    if (group) rows.push({ kind: "group", key: `g:${group}`, label: group });
    for (const { option, ranges } of list) rows.push({ kind: "option", key: `o:${typeof option.value}:${option.value}`, option, ranges });
  }
  if (create && wanted && !exact) rows.push({ kind: "create", key: "create", text: wanted });
  return rows;
}

export function canPick<V extends OptionValue>(row: Row<V> | undefined): boolean {
  return row !== undefined && (row.kind === "create" || (row.kind === "option" && !row.option.disabled));
}

export interface LoadContext {
  signal: AbortSignal;
  /** 已经有几条了；大于 0 是在往下翻页 */
  offset: number;
}

export type Loader<V extends OptionValue> = (
  query: string, context: LoadContext,
) => Promise<readonly Option<V>[] | { options: readonly Option<V>[]; more: boolean }>;

export type LoadState = "ready" | "loading" | "more" | "failed" | "short";

export interface Source<V extends OptionValue> {
  options: readonly Option<V>[];
  state: LoadState;
  retry: () => void;
  /** 滚到底时调用；没有更多就什么也不做 */
  more: () => void;
}

const nothing: readonly never[] = [];

/** 选项的来源：现成的，或者按查询去取。换了查询，旧请求作废；取到新的之前留着旧的，不闪白。 */
export function useSource<V extends OptionValue>({ options, load, query, open, minQuery = 0, delay = 220 }: {
  options?: readonly Option<V>[];
  load?: Loader<V>;
  query: string;
  open: boolean;
  minQuery?: number;
  delay?: number;
}): Source<V> {
  const [got, setGot] = useState<{ options: readonly Option<V>[]; more: boolean }>({ options: nothing, more: false });
  const [state, setState] = useState<LoadState>("ready");
  const [turn, setTurn] = useState(0);
  const run = useRef<AbortController | null>(null);
  const first = useRef(true);
  const fetchPart = useEvent(async (offset: number) => {
    run.current?.abort();
    const now = new AbortController();
    run.current = now;
    setState(offset ? "more" : "loading");
    try {
      const answer = await load!(query.trim(), { signal: now.signal, offset });
      if (now.signal.aborted) return;
      const part = "more" in answer ? answer : { options: answer, more: false };
      setGot((last) => ({ options: offset ? [...last.options, ...part.options] : part.options, more: part.more }));
      setState("ready");
    } catch {
      if (!now.signal.aborted) setState("failed");
    }
  });
  const remote = load !== undefined;
  const short = remote && query.trim().length < minQuery;
  useEffect(() => {
    if (!remote || !open) return;
    if (short) {
      run.current?.abort();
      setGot({ options: nothing, more: false });
      setState("short");
      return;
    }
    // 刚打开就去取，打字时等一等
    const timer = setTimeout(() => void fetchPart(0), first.current ? 0 : delay);
    first.current = false;
    setState("loading");
    return () => clearTimeout(timer);
  }, [remote, open, short, query, turn, delay, fetchPart]);
  useEffect(() => {
    if (!open) first.current = true;
  }, [open]);
  useEffect(() => () => run.current?.abort(), []);
  return {
    options: remote ? got.options : options ?? nothing,
    state: remote ? state : "ready",
    retry: () => setTurn((last) => last + 1),
    more: () => {
      if (remote && got.more && state === "ready") void fetchPart(got.options.length);
    },
  };
}

/** 选过的选项记下来：换了查询、列表里没有它了，名字仍然写得出来。 */
export function useRemembered<V extends OptionValue>(options: readonly Option<V>[], extra?: readonly Option<V>[]) {
  const seen = useRef(new Map<V, Option<V>>());
  const table = useMemo(() => {
    const now = new Map<V, Option<V>>();
    for (const option of extra ?? []) now.set(option.value, option);
    for (const option of options) now.set(option.value, option);
    return now;
  }, [options, extra]);
  return {
    find: (value: V): Option<V> => table.get(value) ?? seen.current.get(value) ?? { value, label: String(value) },
    keep: (option: Option<V>) => {
      seen.current.set(option.value, option);
    },
  };
}
