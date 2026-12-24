// 词、语言、时区和钟。不包 Provider 也能用：中文、本机时区、本机的钟。
import { createContext, use, useMemo, type ReactNode } from "react";
import { useNow } from "../foundation/hooks.ts";
import { localZone } from "./core/dates.ts";
import { en, zh, type OperationsWords } from "./words.ts";

export interface OperationsSettings {
  words: OperationsWords;
  locale: string;
  /** 显示时刻用的时区。定时工作各有自己的时区，不受它影响。 */
  zone: string;
  /** 把所有的钟停在这一刻，用于截图和测试。 */
  now?: number;
}

const Settings = createContext<OperationsSettings>({ words: zh, locale: "zh-CN", zone: localZone() });

/** 要替换的词，逐组给；没给的保持原样。 */
export type WordChanges = { [K in keyof OperationsWords]?: OperationsWords[K] extends (...args: never[]) => unknown ? OperationsWords[K] : OperationsWords[K] extends object ? Partial<OperationsWords[K]> : string };

function changed(base: OperationsWords, changes: WordChanges | undefined): OperationsWords {
  if (!changes) return base;
  const out: Record<string, unknown> = { ...base };
  for (const [key, value] of Object.entries(changes)) {
    const from = out[key];
    if (value !== undefined) out[key] = typeof value === "object" && typeof from === "object" ? { ...from, ...value } : value;
  }
  return out as OperationsWords;
}

export interface OperationsProviderProps {
  /** zh 开头用中文，其余用英文。 */
  locale?: string;
  words?: WordChanges;
  zone?: string;
  now?: number;
  children: ReactNode;
}

export function OperationsProvider({ locale, words, zone, now, children }: OperationsProviderProps) {
  const outer = use(Settings);
  const value = useMemo<OperationsSettings>(() => ({
    words: changed(locale === undefined ? outer.words : locale.toLowerCase().startsWith("zh") ? zh : en, words),
    locale: locale ?? outer.locale, zone: zone ?? outer.zone, now: now ?? outer.now,
  }), [locale, words, zone, now, outer]);
  return <Settings value={value}>{children}</Settings>;
}

export const useOperationsSettings = () => use(Settings);
export const useWords = (): OperationsWords => use(Settings).words;

/** 会走的现在。minute 每 20 秒看一次，够说“几分钟前”；second 用于走动的表。 */
export function useClock(grain: "second" | "minute" = "minute"): number {
  const { now } = use(Settings);
  const live = useNow(now !== undefined ? 0 : grain === "second" ? 1000 : 20_000);
  return now ?? live;
}
