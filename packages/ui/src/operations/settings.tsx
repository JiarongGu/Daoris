// 时区和钟。不包 Provider 也能用：本机时区、本机的钟。
import { createContext, use, useMemo, type ReactNode } from "react";
import { useNow } from "../foundation/hooks.ts";
import { localZone } from "./core/dates.ts";
import { defineWords, useTable, useWords as useSharedWords } from "../foundation/words.tsx";
import { en, zh, type OperationsWords } from "./words.ts";

interface Given {
  /** 显示时刻用的时区。定时工作各有自己的时区，不受它影响。 */
  zone: string;
  /** 把所有的钟停在这一刻，用于截图和测试。 */
  now?: number;
}
export interface OperationsSettings extends Given { words: OperationsWords; locale: string }

const Settings = createContext<Given>({ zone: localZone() });

export interface OperationsProviderProps extends Partial<Given> { children: ReactNode }

export function OperationsProvider({ zone, now, children }: OperationsProviderProps) {
  const outer = use(Settings);
  const value = useMemo<Given>(() => ({ zone: zone ?? outer.zone, now: now ?? outer.now }), [zone, now, outer]);
  return <Settings value={value}>{children}</Settings>;
}

export const operationsWords = defineWords("operations", zh, en);
export const useWords = (): OperationsWords => useTable(operationsWords);
export function useOperationsSettings(): OperationsSettings {
  const given = use(Settings), words = useWords(), { locale } = useSharedWords();
  return useMemo(() => ({ ...given, words, locale }), [given, words, locale]);
}

/** 会走的现在。minute 每 20 秒看一次，够说“几分钟前”；second 用于走动的表。 */
export function useClock(grain: "second" | "minute" = "minute"): number {
  const { now } = use(Settings);
  const live = useNow(now !== undefined ? 0 : grain === "second" ? 1000 : 20_000);
  return now ?? live;
}
