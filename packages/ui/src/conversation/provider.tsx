// The words, the size and the clock every component here reads. Without a provider: Chinese, medium, the machine's own clock.
import { createContext, use, useMemo, type ReactNode } from "react";
import type { AvatarSize } from "../foundation/avatar.tsx";
import { DocumentWordsProvider } from "../documents/words.tsx";
import { chinese, english, useWords as useSharedWords, WordsProvider } from "../foundation/words.tsx";
import type { ConversationSize, Participant } from "./types";
import { en, zh, type ConversationWords } from "./words";

export interface ConversationSettings {
  words: ConversationWords;
  /** 日期和星期用哪种语言写。 */
  locale: string;
  size: ConversationSize;
  /** 把所有计时停在这一刻，截图和测试时用。 */
  now?: number;
  /** 画带 `face` 的那几位，size 是像素。同一个函数要一直用下去，换了才重画。 */
  faces?: (who: Participant, size: AvatarSize) => ReactNode;
}

const Settings = createContext<ConversationSettings>({ words: zh, locale: "zh-CN", size: "medium" });

/** 按组替换界面文字，没写的保留原来的。 */
export type WordChanges = { [K in keyof ConversationWords]?: ConversationWords[K] extends (...args: never[]) => unknown ? ConversationWords[K] : ConversationWords[K] extends object ? Partial<ConversationWords[K]> : ConversationWords[K] };

export interface ConversationProviderProps {
  locale?: string;
  words?: WordChanges;
  size?: ConversationSize;
  now?: number;
  faces?: ConversationSettings["faces"];
  children: ReactNode;
}

const language = (locale: string) => locale.toLowerCase().split("-")[0], none = {};

function changed(base: ConversationWords, changes?: WordChanges): ConversationWords {
  if (!changes) return base;
  const out: Record<string, unknown> = { ...base };
  for (const [key, value] of Object.entries(changes)) {
    if (value === undefined) continue;
    const from = out[key];
    out[key] = typeof value === "object" && typeof from === "object" ? { ...from, ...value } : value;
  }
  return out as ConversationWords;
}

export function ConversationProvider({ locale, words, size, now, faces, children }: ConversationProviderProps) {
  const outer = use(Settings);
  const value = useMemo<ConversationSettings>(() => ({
    words: changed(locale === undefined ? outer.words : locale.toLowerCase().startsWith("zh") ? zh : en, words),
    locale: locale ?? outer.locale, size: size ?? outer.size, now: now ?? outer.now, faces: faces ?? outer.faces,
  }), [locale, words, size, now, faces, outer]);
  // Code, changes and terminals say their words in the language of the shared ones, so those follow the conversation's.
  const shared = useSharedWords(), follow = language(shared.locale) === language(value.locale) ? none : language(value.locale) === "zh" ? chinese : english;
  return <Settings value={value}><WordsProvider words={follow}><DocumentWordsProvider words={value.words.prose}>{children}</DocumentWordsProvider></WordsProvider></Settings>;
}

export const useConversationSettings = () => use(Settings);
export const useWords = () => use(Settings).words;
