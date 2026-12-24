/* 光标前面是不是正在写 @ 或 /。 */
import { MARK } from "./draft.ts";

export interface TriggerRule {
  char: string;
  aliases?: readonly string[] | undefined;
  where?: "start" | "space" | "word" | undefined;
}

export interface TriggerMatch {
  trigger: string;
  /** 触发字符的位置。 */
  from: number;
  /** 光标的位置。 */
  to: number;
  query: string;
}

const REACH = 80;

const known: Record<string, readonly string[]> = { "@": ["＠"], "/": ["／", "、"], "#": ["＃"] };

/** 中文输入法下同一个键打出来的字，默认也算。 */
export const aliasesOf = (rule: TriggerRule): readonly string[] => rule.aliases ?? known[rule.char] ?? [];

export function findTrigger(flat: string, caret: number, rules: readonly TriggerRule[]): TriggerMatch | undefined {
  for (let at = caret - 1; at >= 0 && caret - at <= REACH; at -= 1) {
    const char = flat[at]!;
    if (/\s/.test(char) || char === MARK) return undefined;
    for (const rule of rules) {
      const alias = char !== rule.char;
      if (alias && !aliasesOf(rule).includes(char)) continue;
      const before = at === 0 ? "" : flat[at - 1]!;
      const where = rule.where ?? (rule.char === "@" ? "word" : "space");
      const start = before === "";
      // 顿号平常就是标点，只有写在最开头才当成斜杠。
      const fits = start || (char !== "、" && (where === "space" ? /\s/.test(before) || before === MARK : where === "word" && !/[A-Za-z0-9_.+-]/.test(before)));
      if (fits) return { trigger: rule.char, from: at, to: caret, query: flat.slice(at + 1, caret) };
    }
  }
  return undefined;
}
