// 词、语言、遮挡和钟。不包 Provider 也能用：中文、不遮挡、本机的钟。
import { createContext, use, useMemo, type ReactNode } from "react";
import { useNow } from "../foundation/hooks.ts";
import { en, zh, type AccessWords } from "./words.ts";

export interface AccessSettings {
  words: AccessWords;
  /** 遮住邮箱之类能认出人的字，按一下才露出来。录屏和共享屏幕时用。 */
  conceal: boolean;
  /** 把所有的钟停在这一刻，用于截图和测试。 */
  now?: number;
}

const Settings = createContext<AccessSettings>({ words: zh, conceal: false });

/** 要替换的词，逐组给；没给的保持原样。 */
export type AccessWordChanges = { [K in keyof AccessWords]?: AccessWords[K] extends string ? string : Partial<AccessWords[K]> };

function changed(base: AccessWords, changes: AccessWordChanges | undefined): AccessWords {
  if (!changes) return base;
  const out: Record<string, unknown> = { ...base };
  for (const [key, value] of Object.entries(changes)) if (value !== undefined) out[key] = typeof value === "object" ? { ...out[key] as object, ...value } : value;
  return out as unknown as AccessWords;
}

export interface AccessProviderProps {
  /** zh 开头用中文，其余用英文。 */
  locale?: string;
  words?: AccessWordChanges;
  conceal?: boolean;
  now?: number;
  children: ReactNode;
}

export function AccessProvider({ locale, words, conceal, now, children }: AccessProviderProps) {
  const outer = use(Settings);
  const value = useMemo<AccessSettings>(() => ({
    words: changed(locale === undefined ? outer.words : locale.toLowerCase().startsWith("zh") ? zh : en, words),
    conceal: conceal ?? outer.conceal, now: now ?? outer.now,
  }), [locale, words, conceal, now, outer]);
  return <Settings value={value}>{children}</Settings>;
}

export const useAccessSettings = (): AccessSettings => use(Settings);
export const useAccessWords = (): AccessWords => use(Settings).words;

/** 会走的现在。minute 每 20 秒看一次，够判断过没过期；second 用于倒数。 */
export function useAccessClock(grain: "second" | "minute" = "minute"): number {
  const { now } = use(Settings);
  const live = useNow(now !== undefined ? 0 : grain === "second" ? 1000 : 20_000);
  return now ?? live;
}
