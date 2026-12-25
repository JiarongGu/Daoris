// The size, the clock and the faces every component here reads. Without a provider: medium, the machine's own clock.
import { createContext, use, useMemo, type ReactNode } from "react";
import type { AvatarSize } from "../foundation/avatar.tsx";
import { defineWords, useTable, useWords as useSharedWords } from "../foundation/words.tsx";
import type { ConversationSize, Participant } from "./types";
import { en, zh, type ConversationWords } from "./words";

interface Given {
  size: ConversationSize;
  /** 把所有计时停在这一刻，截图和测试时用。 */
  now?: number;
  /** 画带 `face` 的那几位。同一个函数要一直用下去，换了才重画。 */
  faces?: (who: Participant, size: AvatarSize) => ReactNode;
}
export interface ConversationSettings extends Given {
  words: ConversationWords;
  /** 日期和星期用哪种语言写。 */
  locale: string;
}

const Settings = createContext<Given>({ size: "medium" });

export interface ConversationProviderProps extends Partial<Given> { children: ReactNode }

export const conversationWords = defineWords("conversation", zh, en);
export const useWords = (): ConversationWords => useTable(conversationWords);

export function ConversationProvider({ size, now, faces, children }: ConversationProviderProps) {
  const outer = use(Settings);
  const value = useMemo<Given>(() => ({ size: size ?? outer.size, now: now ?? outer.now, faces: faces ?? outer.faces }), [size, now, faces, outer]);
  return <Settings value={value}>{children}</Settings>;
}

export function useConversationSettings(): ConversationSettings {
  const given = use(Settings), words = useWords(), { locale } = useSharedWords();
  return useMemo(() => ({ ...given, words, locale }), [given, words, locale]);
}
