/** 查找条：代码、变更与终端共用。 */
import { useCallback, useDeferredValue, useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { IconButton } from "../../foundation/button.tsx";
import type { SearchQuery, SearchResult } from "../core/search.ts";
import { isComposing } from "../../foundation/utils.ts";
import { useWords } from "../words.ts";
import "../../foundation/input.css";
import "../styles/base.css";

export interface FindState {
  open: boolean;
  query: SearchQuery;
  /** 打字时稍后一步的查询，长内容按它搜，不拖住输入。 */
  settled: SearchQuery;
  /** 当前是第几处，从 0 起；没有为 -1。 */
  at: number;
  /** 每次要求显示都加一，查找条据此重新聚焦。 */
  asked: number;
  setAt: (at: number) => void;
  change: (part: Partial<SearchQuery>) => void;
  show: (text?: string) => void;
  hide: () => void;
}

export function useFindState(): FindState {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState<SearchQuery>({ text: "" });
  const [at, setAt] = useState(-1);
  const [asked, setAsked] = useState(0);
  const settled = useDeferredValue(query);
  const change = useCallback((part: Partial<SearchQuery>) => setQuery((before) => ({ ...before, ...part })), []);
  const show = useCallback((text?: string) => {
    setOpen(true);
    setAsked((count) => count + 1);
    if (text) setQuery((before) => ({ ...before, text, regex: false }));
  }, []);
  const hide = useCallback(() => setOpen(false), []);
  return { open, query, settled, at, asked, setAt, change, show, hide };
}

/** 已选中的单行文字，拿来当要找的词。 */
export function selectedText(inside: HTMLElement | null): string | undefined {
  const selection = document.getSelection();
  if (!inside || !selection || selection.isCollapsed || !inside.contains(selection.anchorNode)) return undefined;
  const text = selection.toString();
  return text && text.length < 200 && !text.includes("\n") ? text : undefined;
}

export function FindBar({ find, result, onStep, onClose, placeholder, children }: {
  find: Pick<FindState, "query" | "at" | "asked" | "change">; result: Omit<SearchResult, "byLine">; onStep: (step: 1 | -1) => void; onClose: () => void; placeholder?: string; children?: ReactNode;
}) {
  const words = useWords();
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => {
    input.current?.focus({ preventScroll: true });
    input.current?.select();
  }, [find.asked]);

  const { query, change } = find;
  const count = result.matches.length;
  const press = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    event.stopPropagation();
    if (event.key === "Enter" || event.key === "F3") { event.preventDefault(); onStep(event.shiftKey ? -1 : 1); }
    else if (event.key === "Escape") { event.preventDefault(); onClose(); }
    else if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "f") { event.preventDefault(); input.current?.select(); }
    else if (event.altKey && !event.ctrlKey) {
      const key = event.code;
      if (key === "KeyC") change({ matchCase: !query.matchCase });
      else if (key === "KeyW") change({ wholeWord: !query.wholeWord });
      else if (key === "KeyR") change({ regex: !query.regex });
      else return;
      event.preventDefault();
    }
  };
  const said = result.error ? words.badPattern : !query.text ? "" : !count ? words.noMatches
    : words.matchOf(Math.max(0, find.at) + 1, count, result.capped);
  return (
    <div className="du-developer-find" role="search" onKeyDown={press}>
      <div className="du-foundation-field du-developer-find-field" data-size="xs" data-tone={result.error ? "danger" : undefined}>
        <Icon name="search" size="sm" />
        <input
          ref={input} type="text" value={query.text} placeholder={placeholder ?? words.find} aria-label={placeholder ?? words.find}
          aria-invalid={result.error ? true : undefined} spellCheck={false} autoComplete="off"
          onChange={(event) => change({ text: event.target.value })}
        />
        <IconButton size="xs" icon={<span className="du-developer-glyph" aria-hidden="true">Aa</span>} label={words.matchCase} shortcut="alt+c" pressed={!!query.matchCase} onClick={() => change({ matchCase: !query.matchCase })} />
        <IconButton size="xs" icon={<span className="du-developer-glyph" aria-hidden="true">{words.wholeWordMark}</span>} label={words.wholeWord} shortcut="alt+w" pressed={!!query.wholeWord} onClick={() => change({ wholeWord: !query.wholeWord })} />
        <IconButton size="xs" icon={<span className="du-developer-glyph" aria-hidden="true">.*</span>} label={words.regex} shortcut="alt+r" pressed={!!query.regex} onClick={() => change({ regex: !query.regex })} />
      </div>
      <span className="du-developer-find-count" role="status" title={result.error} data-problem={result.error ? true : undefined}>{said}</span>
      <IconButton size="xs" icon="arrowUp" label={words.previousMatch} shortcut="shift+enter" disabled={!count} onClick={() => onStep(-1)} />
      <IconButton size="xs" icon="arrowDown" label={words.nextMatch} shortcut="enter" disabled={!count} onClick={() => onStep(1)} />
      {children}
      <IconButton size="xs" icon="close" label={words.closeFind} shortcut="esc" onClick={onClose} />
    </div>
  );
}

/** 「转到行」：输入 `120` 或 `120:8`。 */
export function GotoBar({ count, onNavigate, onClose }: { count: number; onNavigate: (line: number) => void; onClose: () => void }) {
  const words = useWords();
  const [text, setText] = useState("");
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => input.current?.focus({ preventScroll: true }), []);
  const line = Number(/^\s*(\d+)/.exec(text)?.[1] ?? NaN);
  const wrong = text.trim() !== "" && !(line >= 1 && line <= count);
  return (
    <form
      className="du-developer-find" onSubmit={(event) => { event.preventDefault(); if (line >= 1 && line <= count) onNavigate(line); }}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (event.key === "Escape") { event.preventDefault(); onClose(); }
      }}
    >
      <div className="du-foundation-field du-developer-find-field du-developer-find-goto" data-size="xs" data-tone={wrong ? "danger" : undefined}>
        <Icon name="hash" size="sm" />
        <input
          ref={input} inputMode="numeric" value={text} placeholder={words.gotoRange(count)} aria-label={words.gotoLine}
          aria-invalid={wrong || undefined} autoComplete="off" onChange={(event) => setText(event.target.value)}
        />
      </div>
      <span className="du-developer-find-count" role="status">{wrong ? words.gotoRange(count) : ""}</span>
      <IconButton size="xs" icon="close" label={words.close} shortcut="esc" onClick={onClose} />
    </form>
  );
}
