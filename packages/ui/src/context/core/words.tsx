import { createContext, use, useMemo, type ReactNode } from "react";
import * as continuity from "../continuity/words.ts";
import * as instructions from "../instructions/words.ts";
import * as knowledge from "../knowledge/words.ts";
import * as memory from "../memory/words.ts";
import * as projects from "../projects/words.ts";
import * as rail from "../rail/words.ts";
import * as research from "../research/words.ts";
import * as contextWindow from "../window/words.ts";
import * as shared from "./common.ts";

/** 组件自己会说的话，按组件分组。需要数字和名字的写成函数，语序由各语言自己决定。 */
export const contextChinese = { ...shared, ...rail, ...projects, ...instructions, ...knowledge, ...contextWindow, ...memory, ...continuity, ...research };
export type ContextWords = typeof contextChinese;
export type ContextWordsChange = { [Group in keyof ContextWords]?: Partial<ContextWords[Group]> };

const Words = createContext<ContextWords>(contextChinese);

export interface ContextWordsProviderProps {
  /** 只写要换掉的句子，其余沿用外层。 */
  words: ContextWordsChange;
  children: ReactNode;
}

/** 换掉这个目录里组件的说法：换语言，或者换成产品自己的叫法。日期与数字的写法跟随 foundation 的 WordsProvider。 */
export function ContextWordsProvider({ words, children }: ContextWordsProviderProps) {
  const outer = use(Words);
  const merged = useMemo(() => {
    const next: Record<string, object> = { ...outer };
    for (const [group, change] of Object.entries(words)) next[group] = { ...next[group], ...change };
    return next as unknown as ContextWords;
  }, [outer, words]);
  return <Words value={merged}>{children}</Words>;
}

export const useContextWords = (): ContextWords => use(Words);
