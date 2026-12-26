// 遮挡和钟。不包 Provider 也能用：不遮挡、本机的钟。
import { createContext, use, useMemo, type ReactNode } from "react";
import { useNow } from "../foundation/hooks.ts";
import { defineWords, useTable } from "../foundation/words.tsx";
import { en, zh, type AccessWords } from "./words.ts";

interface Given {
  /** 遮住邮箱之类能认出人的字，按一下才露出来。录屏和共享屏幕时用。 */
  conceal: boolean;
  /** 把所有的钟停在这一刻，用于截图和测试。 */
  now?: number;
}
export interface AccessSettings extends Given { words: AccessWords }

const Settings = createContext<Given>({ conceal: false });

export interface AccessProviderProps extends Partial<Given> { children: ReactNode }

export function AccessProvider({ conceal, now, children }: AccessProviderProps) {
  const outer = use(Settings);
  const value = useMemo<Given>(() => ({ conceal: conceal ?? outer.conceal, now: now ?? outer.now }), [conceal, now, outer]);
  return <Settings value={value}>{children}</Settings>;
}

export const accessWords = defineWords("identity", zh, en);
export const useAccessWords = (): AccessWords => useTable(accessWords);
export function useAccessSettings(): AccessSettings {
  const given = use(Settings), words = useAccessWords();
  return useMemo(() => ({ ...given, words }), [given, words]);
}

/** 会走的现在。minute 每 20 秒看一次，够判断过没过期；second 用于倒数。 */
export function useAccessClock(grain: "second" | "minute" = "minute"): number {
  const { now } = use(Settings);
  const live = useNow(now !== undefined ? 0 : grain === "second" ? 1000 : 20_000);
  return now ?? live;
}
