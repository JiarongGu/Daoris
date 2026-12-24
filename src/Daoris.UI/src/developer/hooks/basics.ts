/** 各部件共用的小钩子。 */
import { useCallback, useEffect, useReducer, useRef, useState } from "react";
import { useActing } from "../../foundation/act.ts";
import { Highlighter, type Token } from "../core/highlight.ts";
import { languageName, normalLanguage } from "../core/language.ts";
import { useWords } from "../words.ts";

export { isTyping as typing } from "../../foundation/focus.ts";
export { useControlled, useLatestRef as useLatest, useWidth } from "../../foundation/hooks.ts";

/**
 * 按需高亮。滚到很远的地方时先给纯文本，后台分小段补算，算到了再画一次。
 * 返回的函数在每次画的时候调用。
 */
export function useHighlighter(lines: readonly string[], language: string): (line: number) => readonly Token[] {
  const kept = useRef<Highlighter | null>(null);
  const [source, setSource] = useState(() => new Highlighter(lines, language));
  let current = source;
  if (source.lines !== lines || source.language !== language) {
    current = new Highlighter(lines, language, kept.current);
    setSource(current);
  }
  const [, redraw] = useReducer((count: number) => count + 1, 0);
  useEffect(() => {
    kept.current = current;
    if (current.ready >= current.wanted) return;
    let timer = 0;
    const step = () => {
      current.advance(current.wanted, 7);
      if (current.ready >= current.wanted || current.ready >= current.lines.length) redraw();
      else timer = window.setTimeout(step, 0);
    };
    timer = window.setTimeout(step, 0);
    return () => window.clearTimeout(timer);
  });
  return useCallback((line: number) => current.at(line), [current]);
}

/** 语言给人看的名字。语言各有自己的名字，纯文本和日志不是语言，要照界面的语言说。 */
export function useLanguageName(): (id: string) => string {
  const { plainText, output } = useWords();
  return (id) => {
    const known = normalLanguage(id);
    return known === "text" ? plainText : known === "log" ? output : languageName(id);
  };
}

/** 一件可能要等的事：返回 Promise 时记着进行中，没成时留下原因。 */
export function useTask(): {
  busy: boolean; problem: string | null; clear: () => void; run: (work: () => unknown) => Promise<boolean>;
} {
  const { busy, problem, clear, run: start } = useActing(useWords().failed);
  const run = useCallback((work: () => unknown) => start("task", work), [start]);
  return { busy: busy !== undefined, problem: problem ?? null, clear, run };
}
