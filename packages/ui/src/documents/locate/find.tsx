import { useCallback, useEffect, useMemo, useRef, useState, type HTMLAttributes, type RefObject } from "react";
import { IconButton, TextButton } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { indexElement, LEAF, leafMap, rangeOf } from "../core/anchor.ts";
import type { TextIndex } from "../core/anchor.ts";
import { paint, reveal } from "../core/dom.ts";
import { findText } from "../core/find.ts";
import type { FindMatch, FindOptions } from "../core/find.ts";
import { useWords } from "../../foundation/words.tsx";
import { useDocumentWords } from "../words.tsx";
import { visibleLeaf } from "./follow.ts";
import "./find.css";

export interface FoundMatch extends FindMatch {
  /** 在哪一节里。开头没有标题的部分是空的。 */
  section: string;
}

export interface FindState {
  query: string;
  setQuery: (query: string) => void;
  options: FindOptions;
  setOptions: (options: FindOptions) => void;
  matches: readonly FoundMatch[];
  /** 正停在第几处，从 0 起；没有结果时是 -1。 */
  current: number;
  go: (at: number) => void;
  next: () => void;
  previous: () => void;
}

export interface UseFindOptions {
  /** 内容换了就换一个值。正文自己的变动会自动跟上。 */
  version?: unknown;
  /** 查找栏收起时设为 false，着色随之去掉，查过的字还留着。 */
  enabled?: boolean;
}

const nothing: { matches: FoundMatch[]; current: number } = { matches: [], current: -1 };

/** 查找从读者眼前的第一片文字往下数。 */
function visibleStart(root: HTMLElement, index: TextIndex): number {
  const at = index.places.get(visibleLeaf(root)?.getAttribute(LEAF) ?? "");
  return at === undefined ? 0 : index.starts[at];
}

/** 在 root 里查找。凡是带 data-du-text 的文字都找得到，收起来的也算，跳过去时会自己展开。 */
export function useFind(root: RefObject<HTMLElement | null>, { version, enabled = true }: UseFindOptions = {}): FindState {
  const [query, changeQuery] = useState("");
  const [options, changeOptions] = useState<FindOptions>({});
  const [found, setFound] = useState(nothing);
  const [moved, setMoved] = useState(0);
  const ranges = useRef<(Range | undefined)[]>([]);
  const origin = useRef<number>(undefined);
  const follow = useRef(false);

  useEffect(() => {
    const node = root.current;
    if (!node || !enabled || !query.trim()) {
      ranges.current = [];
      if (!query.trim()) origin.current = undefined;
      setFound(nothing);
      return;
    }
    const index = indexElement(node);
    const leaves = leafMap(node);
    const headings = index.leaves.flatMap((leaf, at) => (/^H[1-6]$/u.test(leaves.get(leaf.id)?.tagName ?? "") ? [{ from: index.starts[at], text: leaf.text }] : []));
    const matches = findText(index, query, options).map((match): FoundMatch => ({ ...match, section: headings.findLast((heading) => heading.from <= match.from)?.text ?? "" }));
    ranges.current = matches.map((match) => rangeOf(leaves, match.spans));
    const from = origin.current ?? visibleStart(node, index);
    origin.current = from;
    const at = matches.findIndex((match) => match.from >= from);
    setFound({ matches, current: matches.length === 0 ? -1 : Math.max(0, at) });
  }, [root, query, options, enabled, version, moved]);

  useEffect(() => {
    const own = ranges.current;
    const here = own[found.current];
    const undo = [
      paint("du-documents-find", own.filter((range, at): range is Range => range !== undefined && at !== found.current)),
      paint("du-documents-find-current", here ? [here] : []),
    ];
    if (follow.current && here) {
      follow.current = false;
      reveal(here);
    }
    return () => undo.forEach((each) => each());
  }, [found]);

  // 标注、折叠、流式输出都会换掉文字节点，着色要跟着重来，但不把读者带走
  const searching = enabled && query.trim() !== "";
  useEffect(() => {
    const node = root.current;
    if (!node || !searching) return;
    let frame = 0;
    const observer = new MutationObserver(() => { frame ||= requestAnimationFrame(() => { frame = 0; setMoved((count) => count + 1); }); });
    observer.observe(node, { childList: true, characterData: true, subtree: true });
    return () => { observer.disconnect(); cancelAnimationFrame(frame); };
  }, [root, searching, version]);

  const go = useCallback((at: number) => {
    follow.current = true;
    setFound((old) => {
      if (old.matches.length === 0) return old;
      const current = (at + old.matches.length) % old.matches.length;
      origin.current = old.matches[current].from;
      return { ...old, current };
    });
  }, []);
  const setQuery = useCallback((next: string) => { follow.current = true; changeQuery(next); }, []);
  const setOptions = useCallback((next: FindOptions) => { follow.current = true; changeOptions(next); }, []);
  return useMemo(() => ({
    query, setQuery, options, setOptions, matches: found.matches, current: found.current, go,
    next: () => go(found.current + 1), previous: () => go(found.current - 1),
  }), [query, setQuery, options, setOptions, found, go]);
}

export interface FindBarProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  find: FindState;
  onClose?: () => void;
  /** 打开时直接能打字，已有的字全选。 */
  autoFocus?: boolean;
  /** 结果列表开着没有。给了 onListChange 才有这个按钮。 */
  list?: boolean;
  onListChange?: (open: boolean) => void;
}

/** 查找栏。回车下一处，Shift 加回车上一处，Escape 关掉。 */
export function FindBar({ find, onClose, autoFocus = true, list, onListChange, className, ref, ...rest }: FindBarProps) {
  const words = useDocumentWords();
  const common = useWords();
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => { if (autoFocus) input.current?.select(); }, [autoFocus]);
  const total = find.matches.length;
  const asked = find.query.trim() !== "";
  return (
    <div ref={ref} role="search" aria-label={words.find} {...rest} className={cx("du-documents-find", className)} data-none={(asked && total === 0) || undefined}>
      <div className="du-documents-find-field">
        <Icon name="search" size="md" />
        <input ref={input} value={find.query} placeholder={words.findPlaceholder} aria-label={words.findPlaceholder} spellCheck={false} autoComplete="off" enterKeyHint="search"
          onChange={(event) => find.setQuery(event.target.value)}
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            if (event.key === "Enter") { event.preventDefault(); (event.shiftKey ? find.previous : find.next)(); }
            else if (event.key === "Escape" && onClose) { event.preventDefault(); event.stopPropagation(); onClose(); }
          }} />
        <span className="du-documents-find-count" role="status" aria-label={!asked ? undefined : total === 0 ? words.findNone : words.findCount(find.current + 1, total)}>
          {!asked ? "" : total === 0 ? words.findNone : words.position(find.current + 1, total)}
        </span>
        <button type="button" className="du-documents-find-option" aria-pressed={find.options.exact ?? false} title={words.findExact} aria-label={words.findExact} onClick={() => find.setOptions({ ...find.options, exact: !find.options.exact })}>Aa</button>
        <button type="button" className="du-documents-find-option" aria-pressed={find.options.wholeWord ?? false} title={words.findWord} aria-label={words.findWord} onClick={() => find.setOptions({ ...find.options, wholeWord: !find.options.wholeWord })}><span>ab</span></button>
      </div>
      <IconButton size="sm" icon="chevronUp" label={words.findPrevious} shortcut="Shift+Enter" disabled={total === 0} onClick={find.previous} />
      <IconButton size="sm" icon="chevronDown" label={words.findNext} shortcut="Enter" disabled={total === 0} onClick={find.next} />
      {onListChange && <IconButton size="sm" icon="list" label={words.findResults} pressed={list ?? false} onClick={() => onListChange(!list)} />}
      {onClose && <IconButton size="sm" icon="close" label={common.close} shortcut="Esc" onClick={onClose} />}
    </div>
  );
}

export interface FindResultsProps extends HTMLAttributes<HTMLDivElement> {
  find: FindState;
  /** 先画多少条，其余按下再画。 */
  most?: number;
}

/** 每一处连同前后文，按所在的节分组。 */
export function FindResults({ find, most = 120, className, ...rest }: FindResultsProps) {
  const words = useDocumentWords();
  const list = useRef<HTMLDivElement>(null);
  const [all, setAll] = useState(false);
  const roving = useRoving({ selector: "[data-result]", orientation: "vertical", loop: false });
  useEffect(() => { list.current?.querySelector("[aria-current]")?.scrollIntoView({ block: "nearest" }); }, [find.current]);
  const shown = all ? find.matches : find.matches.slice(0, most);
  if (find.matches.length === 0) return <p className="du-documents-find-empty">{find.query.trim() ? words.findNone : words.findPlaceholder}</p>;
  return (
    <div ref={list} role="group" aria-label={words.findResults} {...rest} className={cx("du-documents-find-results", className)} onKeyDown={roving}>
      {shown.map((match, at) => (
        <div key={at}>
          {(at === 0 || match.section !== shown[at - 1].section) && <div className="du-documents-find-section">{match.section || words.beginning}</div>}
          <button type="button" data-result="" tabIndex={at === Math.max(0, Math.min(find.current, shown.length - 1)) ? 0 : -1} aria-current={at === find.current || undefined} onClick={() => find.go(at)}>
            {match.before}<mark>{match.text.replace(/\n/gu, " ")}</mark>{match.after}
          </button>
        </div>
      ))}
      {shown.length < find.matches.length && <TextButton onClick={() => setAll(true)}>{words.more}（{find.matches.length - shown.length}）</TextButton>}
    </div>
  );
}
