/** 代码阅读：高亮、行号、折叠、查找、按行选择与行操作，几万行也只画眼前的。 */
import {
  memo, useCallback, useEffect, useId, useImperativeHandle, useMemo, useRef, useState,
  type ClipboardEvent, type CSSProperties, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type Ref,
} from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Button, IconButton, CopyButton } from "../../foundation/Button.tsx";
import { enclosing, foldRanges, visibleLines } from "../core/folding.ts";
import type { Token } from "../core/highlight.ts";
import { languageOf, normalLanguage } from "../core/language.ts";
import { countRanges, formatRanges, holdsLine, joinRange, NO_RANGES, withoutRange, type LineRange } from "../core/ranges.ts";
import { nearestMatch, searchLines, type Match } from "../core/search.ts";
import { columns, indentOf, indentUnit, ROW_HEIGHT, splitLines, splitPath, widest, type DeveloperSize } from "../core/text.ts";
import { useCopy } from "../../foundation/hooks.ts";
import { cx, isComposing } from "../../foundation/utils.ts";
import { typing, useControlled, useHighlighter, useLanguageName, useLatest, useWidth } from "../hooks/basics.ts";
import { rangeOf, strideOf, useRowDrag, useSelectionHold, type RowCursor } from "../hooks/lines.ts";
import { useNearEnd } from "../hooks/follow.ts";
import { useVirtualRows, type ScrollAlign } from "../../foundation/virtual.ts";
import { CodeSkeleton } from "../parts/Controls.tsx";
import { FindBar, GotoBar, selectedText, useFindState } from "../parts/Find.tsx";
import { LineText, type Mark } from "../parts/LineText.tsx";
import type { MenuPlace } from "../../navigation/overlay/Menu.tsx";
import { PickedLines, type LineAction } from "../parts/PickedLines.tsx";
import { Ruler, type RulerMark } from "../parts/Ruler.tsx";
import { useWords } from "../words.ts";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { MenuAt, type MenuEntry, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "../styles/code.css";

export interface CodeDiagnostic {
  id?: string;
  /** 从 1 起。 */
  line: number;
  /** 从 1 起；不给就只标这一行，不画波浪线。 */
  column?: number;
  /** 不含。 */
  endColumn?: number;
  severity: "error" | "warning" | "info";
  message: string;
  /** 谁说的，例如 `tsc`。 */
  source?: string;
  code?: string;
}

export interface CodeHighlight extends LineRange { tone?: "accent" | "added" | "removed" | "changed" }

/** 插在某行下面的一块内容，例如批注。 */
export interface CodeNote { id: string; line: number; content: ReactNode }

export interface LineBlame { id: string; author: string; when: string; summary: string; /** 是 AI 写的。 */ agent?: boolean }

export interface CodeViewHandle {
  focus: () => void;
  reveal: (line: number, align?: ScrollAlign) => void;
  select: (lines: readonly LineRange[]) => void;
  find: (text?: string) => void;
  foldAll: () => void;
  unfoldAll: () => void;
}

export interface CodeViewProps {
  value: string;
  path?: string;
  /** 不给就从 `path` 认。 */
  language?: string;
  size?: DeveloperSize;
  /** `frame` 自带边框，`bare` 用来嵌进别的面板。 */
  variant?: "frame" | "bare";
  loading?: boolean;
  /** `failed` 时说清出了什么事。 */
  error?: string;
  onRetry?: () => void;
  /** 第一行的行号，默认 1。看文件的一段时用。 */
  firstLine?: number;
  /** 打开时停在这一行并标出来。它还没载到时，先要后面的。 */
  line?: number;
  lineNumbers?: boolean;
  foldable?: boolean;
  toolbar?: boolean;
  /** 滚动时把外层代码钉在顶上，默认开。 */
  stickyScope?: boolean;
  tabSize?: number;
  wrap?: boolean;
  defaultWrap?: boolean;
  onWrapChange?: (wrap: boolean) => void;
  /** 选中的几段，按先后排好。没选就是空的。 */
  selected?: readonly LineRange[];
  defaultSelected?: readonly LineRange[];
  onSelectedChange?: (lines: readonly LineRange[]) => void;
  highlights?: readonly CodeHighlight[];
  diagnostics?: readonly CodeDiagnostic[];
  notes?: readonly CodeNote[];
  blame?: (line: number) => LineBlame | undefined;
  onOpenBlame?: (blame: LineBlame) => void;
  actions?: readonly LineAction[];
  /** 还没载全的长文件。不知道一共多少行就不写 `total`；`ahead` 是快看到末尾时自己接着要，不用人按。 */
  partial?: { total?: number; busy?: boolean; ahead?: boolean; onMore?: () => void };
  /** 工具栏右侧自己的按钮。 */
  end?: ReactNode;
  /** 代码上方的一条话，例如「文件已在磁盘上改动」。 */
  notice?: ReactNode;
  label?: string;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<CodeViewHandle>;
}

const NO_HIGHLIGHTS: readonly CodeHighlight[] = [];
const NO_DIAGNOSTICS: readonly CodeDiagnostic[] = [];
const NO_NOTES: readonly CodeNote[] = [];
const NO_ACTIONS: readonly LineAction[] = [];
const NO_MARKS: readonly Mark[] = [];
const PINNED = 4;
const WEIGHT = { error: 2, warning: 1, info: 0 } as const;

export function CodeView(props: CodeViewProps) {
  const {
    value, path, size = "md", variant = "frame", loading, error, onRetry, firstLine = 1, lineNumbers = true,
    foldable = true, toolbar = true, stickyScope = true, tabSize = 4, highlights = NO_HIGHLIGHTS,
    diagnostics = NO_DIAGNOSTICS, notes = NO_NOTES, blame, onOpenBlame, actions = NO_ACTIONS, partial, end: extras, notice,
    label, className, style, ref,
  } = props;
  const status = error !== undefined ? "failed" : loading ? "loading" : "ready";
  const words = useWords();
  const languageName = useLanguageName();
  const id = useId();
  const language = props.language ? normalLanguage(props.language) : languageOf(path, value);
  const row = ROW_HEIGHT[size];
  const [view, setView] = useState<HTMLDivElement | null>(null);
  const [wrap, setWrap] = useControlled(props.wrap, props.defaultWrap ?? false, props.onWrapChange);
  const [chosen, setChosen] = useControlled(props.selected, props.defaultSelected ?? NO_RANGES, props.onSelectedChange);
  const chosenCount = countRanges(chosen);
  const { copy } = useCopy();
  const find = useFindState();
  const [bar, setBar] = useState<"find" | "goto" | null>(null);
  const [menu, setMenu] = useState<{ anchor: MenuPlace; ranges: readonly LineRange[] } | null>(null);

  const lines = useMemo(() => value === "" ? [] : splitLines(value), [value]);
  const tokensAt = useHighlighter(lines, language);
  const folds = useMemo(() => foldRanges(foldable || stickyScope ? lines : [], tabSize, language), [lines, foldable, stickyScope, tabSize, language]);
  const [folded, setFolded] = useState<ReadonlySet<number>>(() => new Set());
  // 换了内容，原来的折叠位置就不作数了；同一份文件往后追加的不算换。
  const [foldedFor, setFoldedFor] = useState({ path, head: lines[0] });
  if (foldedFor.path !== path || foldedFor.head !== lines[0]) {
    setFoldedFor({ path, head: lines[0] });
    if (folded.size) setFolded(new Set());
  }

  /* ---------- 排成行：非负是代码行，负数是批注 ---------- */

  const { items, rowOf } = useMemo(() => {
    const seen = visibleLines(lines.length, folds, folded);
    const where = new Int32Array(lines.length).fill(-1);
    if (!notes.length) {
      seen.forEach((line, index) => { where[line] = index; });
      return { items: seen, rowOf: where };
    }
    const below = new Map<number, number[]>();
    notes.forEach((note, index) => {
      const line = note.line - firstLine;
      const list = below.get(line);
      if (list) list.push(index);
      else below.set(line, [index]);
    });
    const result: number[] = [];
    for (const line of seen) {
      where[line] = result.length;
      result.push(line);
      for (const index of below.get(line) ?? []) result.push(-1 - index);
    }
    return { items: Int32Array.from(result), rowOf: where };
  }, [lines, folds, folded, notes, firstLine]);

  const width = useWidth(view);
  const guide = useMemo(() => indentUnit(lines, tabSize), [lines, tabSize]);
  const digits = Math.max(2, String(firstLine + Math.max(lines.length, partial?.total ?? 0)).length);
  const contentColumns = useMemo(() => wrap ? 0 : widest(lines, tabSize), [lines, tabSize, wrap]);
  const perRow = wrap && width ? Math.max(20, Math.floor((width - (digits + 6) * row * 0.4) / (row * 0.385))) : 0;
  const estimate = useCallback((index: number) => {
    const item = items[index];
    if (item < 0) return 96;
    return perRow ? Math.max(1, Math.ceil(columns(lines[item], tabSize) / perRow)) * row : row;
  }, [items, lines, perRow, row, tabSize]);
  const keyOf = useCallback((index: number) => {
    const item = items[index];
    return item < 0 ? `n${notes[-1 - item].id}` : item;
  }, [items, notes]);
  const headroom = useCallback((index: number) => {
    const item = items[index];
    return !stickyScope || wrap || item < 0 ? 0 : Math.min(PINNED, enclosing(folds, item).length) * row;
  }, [items, folds, row, stickyScope, wrap]);

  const held = useSelectionHold();
  const rows = useVirtualRows({
    count: items.length, estimate, keyOf, scroller: view, epoch: wrap ? `w${size}:${width}` : size, headroom, hold: held.hold,
  });

  /* ---------- 当前行与选择 ---------- */

  const [cursor, setCursor] = useState<RowCursor | null>(null);
  const lineAt = useCallback((index: number) => {
    // 落在批注上时算它上面那一行。
    let at = Math.min(index, items.length - 1);
    while (at > 0 && items[at] < 0) at--;
    return Math.max(0, items[at] ?? 0);
  }, [items]);
  const head = cursor ? cursor.head : -1;
  const latest = useLatest({ lines, items, rowOf, chosen, cursor, firstLine, folds, folded });

  /** 这次在原来选好的上面加还是减。 */
  const gesture = useRef<{ base: readonly LineRange[]; off?: boolean }>({ base: NO_RANGES });
  const choose = useCallback((next: RowCursor, { base, off }: { base: readonly LineRange[]; off?: boolean } = { base: NO_RANGES }) => {
    setCursor(next);
    const { start, end } = rangeOf(next);
    setChosen((off ? withoutRange : joinRange)(base, { start: start + firstLine, end: end + firstLine }));
  }, [firstLine, setChosen]);

  const reveal = useCallback((line: number, align: ScrollAlign = "nearest") => {
    const { folds: map, rowOf: where } = latest.current;
    if (line < 0 || line >= where.length) return;
    if (where[line] >= 0) { rows.scrollTo(where[line], align); return; }
    // 藏在折叠里：先把外面几层打开，画好再滚过去。
    const outer = new Set(enclosing(map, line));
    setFolded((before) => new Set([...before].filter((start) => !outer.has(start))));
    requestAnimationFrame(() => requestAnimationFrame(() => {
      const at = latest.current.rowOf[line];
      if (at >= 0) rows.scrollTo(at, align);
    }));
  }, [latest, rows.scrollTo]);

  const toggleFold = useCallback((line: number) => {
    setFolded((before) => {
      const next = new Set(before);
      if (!next.delete(line)) next.add(line);
      return next;
    });
  }, []);
  const foldAll = useCallback(() => setFolded(new Set(latest.current.folds.byStart.keys())), [latest]);
  const unfoldAll = useCallback(() => setFolded(new Set()), []);

  const drag = useRowDrag({
    scroller: view, indexAt: rows.indexAt,
    onStart: (index, extend, add) => {
      view?.focus({ preventScroll: true });
      document.getSelection()?.removeAllRanges();
      const line = lineAt(index);
      const already = holdsLine(chosen, line + firstLine);
      const from = extend && cursor ? cursor.anchor : line;
      gesture.current = { base: add ? chosen : NO_RANGES, off: add && already && !extend };
      choose({ anchor: from, head: line }, gesture.current);
      // 只选了这一行时，再点一下是取消。
      if (!add && !extend && already && chosenCount === 1) setChosen(NO_RANGES);
    },
    onMove: (index) => { if (cursor) choose({ anchor: cursor.anchor, head: lineAt(index) }, gesture.current); },
  });

  const textOf = useCallback((ranges: readonly LineRange[]) => {
    const { lines: all, firstLine: first } = latest.current;
    // 缩进也是原文，在 Python 与 YAML 里还有意思，所以照原样给。折叠起来的行也在。
    return ranges.flatMap((range) => all.slice(range.start - first, range.end - first + 1)).join("\n");
  }, [latest]);

  /* ---------- 查找 ---------- */

  const result = useMemo(
    () => bar === "find" ? searchLines(lines.length, (line) => lines[line], find.settled) : searchLines(0, () => "", { text: "" }),
    [bar, lines, find.settled],
  );
  const current: Match | undefined = result.matches[find.at];
  const goMatch = useCallback((at: number, matches: readonly Match[]) => {
    find.setAt(at);
    const match = matches[at];
    if (!match) return;
    reveal(match.line, "center");
    if (!view || wrap) return;
    // 横向也要看得见。
    const unit = row * 0.385;
    const x = columns(lines[match.line].slice(0, match.from), tabSize) * unit;
    const room = view.clientWidth - (digits + 6) * unit;
    if (x < view.scrollLeft || x > view.scrollLeft + room - 60) view.scrollLeft = Math.max(0, x - room / 2);
  }, [digits, find.setAt, lines, reveal, row, tabSize, view, wrap]);
  const step = (delta: 1 | -1) => {
    const count = result.matches.length;
    if (count) goMatch((Math.max(find.at, delta > 0 ? -1 : 0) + delta + count) % count, result.matches);
  };
  useEffect(() => {
    if (bar !== "find") return;
    const from = head >= 0 ? head : Math.max(0, items[rows.first] ?? 0);
    goMatch(nearestMatch(result.matches, from), result.matches);
    // 只在换了要找的词时跳；翻看途中内容更新不把人拽走。
  }, [bar, find.settled]);

  const openFind = useCallback((text?: string) => { setBar("find"); find.show(text); }, [find.show]);
  const closeBar = () => {
    setBar(null);
    find.hide();
    if (current) setCursor({ anchor: current.line, head: current.line });
    view?.focus({ preventScroll: true });
  };

  useImperativeHandle(ref, () => ({
    focus: () => view?.focus({ preventScroll: true }),
    reveal: (line, align = "center") => {
      reveal(line - firstLine, align);
      setCursor({ anchor: line - firstLine, head: line - firstLine });
    },
    select: (ranges) => {
      setChosen(ranges);
      const range = ranges[0];
      setCursor(range ? { anchor: range.start - firstLine, head: range.end - firstLine } : null);
      if (range) reveal(range.start - firstLine, "center");
    },
    find: openFind, foldAll, unfoldAll,
  }), [firstLine, foldAll, openFind, reveal, setChosen, unfoldAll, view]);

  const target = props.line === undefined ? undefined : props.line - firstLine;
  const arrived = target !== undefined && target < lines.length;
  useEffect(() => {
    if (!arrived || !view) return;
    reveal(Math.max(0, target), "center");
    setCursor({ anchor: Math.max(0, target), head: Math.max(0, target) });
    // 后面的内容接着载入时不再拉回来。
  }, [target, arrived, view]);
  const more = partial?.busy ? undefined : partial?.onMore;
  useEffect(() => { if (target !== undefined && !arrived) more?.(); });
  useNearEnd(view, partial?.ahead ? more : undefined);

  /* ---------- 每行的标记 ---------- */

  const problems = useMemo(() => {
    const byLine = new Map<number, CodeDiagnostic[]>();
    for (const item of diagnostics) {
      const list = byLine.get(item.line - firstLine);
      if (list) list.push(item);
      else byLine.set(item.line - firstLine, [item]);
    }
    for (const list of byLine.values()) list.sort((a, b) => WEIGHT[b.severity] - WEIGHT[a.severity]);
    return byLine;
  }, [diagnostics, firstLine]);
  const problemMarks = useMemo(() => {
    const byLine = new Map<number, readonly Mark[]>();
    for (const [line, list] of problems) {
      const marks: Mark[] = [];
      for (const item of list) {
        if (item.column === undefined || lines[line] === undefined) continue;
        const from = item.column - 1;
        const word = /^[\w$]+/.exec(lines[line].slice(from))?.[0].length ?? 1;
        marks.push({ from, to: item.endColumn ? item.endColumn - 1 : from + word, kind: item.severity });
      }
      if (marks.length) byLine.set(line, marks);
    }
    return byLine;
  }, [problems, lines]);
  const foundMarks = useMemo(() => {
    const byLine = new Map<number, readonly Mark[]>();
    for (const [line, matches] of result.byLine) {
      byLine.set(line, matches.map((match) => ({ from: match.from, to: match.to, kind: "found" as const })));
    }
    return byLine;
  }, [result]);
  const marksOf = (line: number): readonly Mark[] => {
    const wrong = problemMarks.get(line);
    const found = foundMarks.get(line);
    if (current?.line === line) return [...(wrong ?? []), ...(found ?? []), { from: current.from, to: current.to, kind: "current" }];
    return wrong && found ? [...wrong, ...found] : wrong ?? found ?? NO_MARKS;
  };
  const toneOf = (line: number) => {
    const at = line + firstLine;
    if (line === target) return "accent";
    return highlights.find((mark) => at >= mark.start && at <= mark.end)?.tone ?? (highlights.some((mark) => at >= mark.start && at <= mark.end) ? "accent" : undefined);
  };
  const rulerMarks = useMemo(() => {
    const marks: RulerMark[] = [];
    // 折叠起来的行也标在它外层露出来的那一行上。
    const shown = (line: number) => {
      let at = line;
      while (at > 0 && rowOf[at] < 0) at--;
      return rowOf[at] ?? 0;
    };
    for (const match of result.matches) marks.push({ row: shown(match.line), tone: "found" });
    for (const item of diagnostics) if (item.line - firstLine < lines.length) marks.push({ row: shown(item.line - firstLine), tone: item.severity });
    for (const mark of highlights) {
      for (let line = mark.start; line <= mark.end; line++) {
        if (line - firstLine < lines.length) marks.push({ row: shown(line - firstLine), tone: mark.tone === "added" ? "added" : mark.tone === "removed" ? "removed" : "selected" });
      }
    }
    return marks;
  }, [result, diagnostics, highlights, rowOf, firstLine, lines.length]);

  const pinned = useMemo(() => {
    const result: number[] = [];
    if (!stickyScope || wrap || !items.length) return result;
    for (let depth = 0; depth < PINNED; depth++) {
      const item = items[rows.first + depth];
      if (item === undefined || item < 0) break;
      const outer = enclosing(folds, item)[depth];
      if (outer === undefined || rowOf[outer] >= rows.first + depth) break;
      result.push(outer);
    }
    return result;
  }, [stickyScope, wrap, items, rows.first, folds, rowOf]);

  /* ---------- 行菜单 ---------- */

  /** 停在选区里就是整个选区，不在就只是这一行。 */
  const rangesFor = useCallback((line: number): readonly LineRange[] => {
    const at = line + latest.current.firstLine;
    const now = latest.current.chosen;
    return holdsLine(now, at) ? now : [{ start: at, end: at }];
  }, [latest]);
  const openMenu = useCallback((anchor: MenuPlace, line: number) => {
    const ranges = rangesFor(line);
    setCursor((before) => before && before.head === line ? before : { anchor: line, head: line });
    setMenu({ anchor, ranges });
  }, [rangesFor]);
  const closeMenu = useCallback(() => setMenu(null), []);
  const menuItems = (ranges: readonly LineRange[]): MenuEntryList => {
    const own: MenuEntry[] = actions.map(({ onSelect, ...action }) => ({ ...action, onSelect: () => onSelect(ranges, textOf(ranges)) }));
    const place = `${path}:${formatRanges(ranges)}`;
    const count = countRanges(ranges);
    const fold = count === 1 && foldable ? folds.byStart.get(ranges[0].start - firstLine) : undefined;
    return [
      ...own, ...(own.length ? [{ type: "separator" as const }] : []),
      { id: "copy", label: count === 1 ? words.copyLine : words.copyLines(count), icon: "copy", shortcut: "mod+c", onSelect: () => void copy(textOf(ranges)) },
      ...(path ? [{ id: "place", label: words.copyPlace, icon: "hash" as const, onSelect: () => void copy(place) }] : []),
      ...(fold ? [{
        id: "fold", label: folded.has(fold.start) ? words.unfold : words.fold, icon: folded.has(fold.start) ? "unfold" as const : "fold" as const,
        shortcut: folded.has(fold.start) ? "right" : "left", onSelect: () => toggleFold(fold.start),
      }] : []),
    ];
  };

  /* ---------- 事件 ---------- */

  const press = (event: KeyboardEvent) => {
    if (isComposing(event) || typing(event.target)) return;
    const jump = event.ctrlKey || event.metaKey;
    const key = event.key.toLowerCase();
    const inside = event.target === view;
    if (jump && !event.altKey && key === "f") openFind(selectedText(view));
    else if (jump && !event.altKey && key === "g") setBar("goto");
    else if (event.key === "F3") { if (bar === "find") step(event.shiftKey ? -1 : 1); else openFind(); }
    else if (event.altKey && !jump && event.code === "KeyZ") setWrap(!wrap);
    else if (!inside) return;
    else if (jump && key === "a") {
      if (lines.length) choose({ anchor: 0, head: lines.length - 1 });
      document.getSelection()?.removeAllRanges();
    } else if (event.key === "Escape") {
      if (!chosenCount && !bar) return;
      if (chosenCount) setChosen(NO_RANGES);
      else closeBar();
    } else if (head >= 0 && !jump && !event.altKey && actions.some((action) => action.shortcut === key && !action.disabled)) {
      const ranges = rangesFor(head);
      actions.find((action) => action.shortcut === key && !action.disabled)?.onSelect(ranges, textOf(ranges));
    } else if ((event.key === "ContextMenu" || (event.shiftKey && event.key === "F10") || event.key === "Enter") && head >= 0) {
      const node = document.getElementById(`${id}-${head}`);
      const box = node?.getBoundingClientRect();
      if (box && view) openMenu({ x: view.getBoundingClientRect().left + 28, y: box.bottom - 2 }, head);
    } else if (event.key === "ArrowLeft" && head >= 0 && foldable && !event.shiftKey && !jump) {
      if (folds.byStart.has(head) && !folded.has(head)) toggleFold(head);
      else {
        const outer = enclosing(folds, head).pop();
        if (outer === undefined) return;
        setCursor({ anchor: outer, head: outer });
        reveal(outer);
      }
    } else if (event.key === "ArrowRight" && head >= 0 && folded.has(head) && !jump) toggleFold(head);
    else {
      const at = head >= 0 && rowOf[head] >= 0 ? rowOf[head] : rows.first - 1;
      const page = Math.max(1, rows.last - rows.first - 1);
      let next = strideOf(event, at, items.length, page);
      if (next === null) return;
      const way = next >= at ? 1 : -1;
      while (items[next] < 0 && next + way >= 0 && next + way < items.length) next += way;
      const line = lineAt(next);
      if (event.shiftKey) choose({ anchor: cursor?.anchor ?? line, head: line });
      else { setCursor({ anchor: line, head: line }); setChosen(NO_RANGES); }
      rows.scrollTo(rowOf[line] >= 0 ? rowOf[line] : next);
    }
    event.preventDefault();
    event.stopPropagation();
  };

  const onCopy = (event: ClipboardEvent) => {
    // 选了文字就照浏览器的来；只选了行，就把整行交出去，包括没画出来的。
    if (typing(event.target) || document.getSelection()?.isCollapsed === false) return;
    const ranges = chosenCount ? chosen : head >= 0 ? [{ start: head + firstLine, end: head + firstLine }] : NO_RANGES;
    if (!ranges.length) return;
    event.preventDefault();
    event.clipboardData.setData("text/plain", textOf(ranges));
  };

  const onContextMenu = (event: MouseEvent) => {
    const node = (event.target as HTMLElement).closest<HTMLElement>("[data-line]");
    if (!node || document.getSelection()?.isCollapsed === false || (event.target as HTMLElement).closest(".du-developer-note")) return;
    event.preventDefault();
    openMenu({ x: event.clientX, y: event.clientY }, Number(node.dataset.line));
  };

  /* ---------- 画 ---------- */

  const { folder, name } = splitPath(path ?? "");
  const empty = status === "ready" && !lines.length;
  const unknown = !!partial && partial.total === undefined;
  const showBlame = !!blame;
  const drawn: ReactNode[] = [];
  let lastBlame: string | undefined = rows.start > 0 && blame && items[rows.start - 1] >= 0 ? blame(items[rows.start - 1] + firstLine)?.id : undefined;
  for (let index = rows.start; index < rows.end; index++) {
    const item = items[index];
    if (item < 0) {
      const note = notes[-1 - item];
      drawn.push(
        <div key={`n${note.id}`} className="du-developer-note" role="row" data-key={`n${note.id}`} data-index={index} ref={rows.measure}>
          <div role="gridcell" style={{ width: width || undefined }}>{note.content}</div>
        </div>,
      );
      continue;
    }
    const at = item + firstLine;
    const fold = foldable ? folds.byStart.get(item) : undefined;
    const who = blame?.(at);
    drawn.push(
      <CodeRow
        key={item} id={`${id}-${item}`} index={index} line={item} number={at} text={lines[item]} tokens={tokensAt(item)}
        marks={marksOf(item)} selected={holdsLine(chosen, at)} current={item === head} tone={toneOf(item)}
        hidden={fold && folded.has(item) ? fold.end - fold.start : 0} foldable={!!fold}
        tail={fold && folded.has(item) ? lines[fold.end + 1]?.trim() ?? "" : ""}
        guides={Math.floor((indentOf(lines[item], tabSize) - 1) / guide)} numbers={lineNumbers} diagnostics={problems.get(item)}
        blame={showBlame ? who ?? null : undefined} blameFirst={who?.id !== lastBlame} onBlame={onOpenBlame}
        onFold={toggleFold} onMenu={openMenu} onDrag={drag} measure={wrap ? rows.measure : undefined}
      />,
    );
    lastBlame = who?.id;
  }

  const css = {
    "--du-developer-digits": digits, "--du-developer-columns": contentColumns, "--du-developer-tab": tabSize, "--du-developer-guide": guide, ...style,
  } as CSSProperties;

  return (
    <section
      className={cx("du-developer-frame", "du-developer-code", className)} data-size={size} data-variant={variant}
      data-wrap={wrap || undefined} style={css} aria-label={label ?? path ?? words.code}
      onKeyDown={press}
    >
      {toolbar && (
        <header className="du-developer-toolbar">
          <div className="du-developer-title">
            {path && <><Icon name="fileCode" size="md" /><span className="du-developer-path" title={path}><span>{folder}</span><strong>{name}</strong></span></>}
            <span className="du-developer-meta" role="status">
              {chosen.length > 1 ? words.pickedCount(chosenCount) : chosenCount ? words.selectedLines(chosen[0].start, chosen[0].end)
                : status === "ready" ? `${languageName(language)} · ${words.lineCount(partial?.total ?? lines.length, unknown)}` : languageName(language)}
            </span>
          </div>
          <div className="du-developer-tools">
            {extras}
            <IconButton size="sm" icon="search" label={words.find} shortcut="mod+f" pressed={bar === "find"} disabled={empty || status !== "ready"} onClick={() => bar === "find" ? closeBar() : openFind(selectedText(view))} />
            <IconButton size="sm" icon="wrap" label={words.wrap} shortcut="alt+z" pressed={wrap} onClick={() => setWrap(!wrap)} />
            <CopyButton value={() => chosenCount ? textOf(chosen) : value} label={chosenCount ? words.copySelected : words.copyAll} />
            <MenuButton
              label={words.more}
              entries={[
                { id: "goto", label: words.gotoLine, icon: "hash", shortcut: "mod+g", disabled: empty, onSelect: () => setBar("goto") },
                ...(foldable ? [
                  { id: "fold", label: words.foldAll, icon: "fold" as const, disabled: !folds.ranges.length, onSelect: foldAll },
                  { id: "unfold", label: words.unfoldAll, icon: "unfold" as const, disabled: !folded.size, onSelect: unfoldAll },
                ] : []),
                ...(path ? [{ type: "separator" as const }, { id: "path", label: words.copyPath, icon: "copy" as const, onSelect: () => void copy(path) }] : []),
              ]}
            />
          </div>
        </header>
      )}
      {bar === "find" && <FindBar find={find} result={result} onStep={step} onClose={closeBar} />}
      {bar === "goto" && (
        <GotoBar
          count={firstLine + lines.length - 1} onClose={closeBar}
          onNavigate={(line) => { reveal(line - firstLine, "center"); closeBar(); setCursor({ anchor: line - firstLine, head: line - firstLine }); }}
        />
      )}
      {notice && <div className="du-developer-notice">{notice}</div>}
      {status === "loading" ? <CodeSkeleton label={words.loading} />
        : status === "failed" ? (
          <Empty icon="failure" tone="danger" title={words.codeFailed} actions={onRetry && <Button size="sm" icon="refresh" onClick={onRetry}>{words.retry}</Button>} description={error} />
        ) : empty ? <Empty icon="file" title={words.emptyFile} />
          : (
            <div className="du-developer-body">
              <div
                ref={setView} className="du-developer-scroller" role="grid" tabIndex={0} aria-readonly="true" aria-multiselectable="true"
                aria-label={words.codeOf(name || languageName(language))} aria-rowcount={unknown ? -1 : partial?.total ?? lines.length}
                aria-activedescendant={head >= 0 && rowOf[head] >= rows.start && rowOf[head] < rows.end ? `${id}-${head}` : undefined}
                onCopy={onCopy} onContextMenu={onContextMenu}
              >
                {pinned.length > 0 && (
                  <div className="du-developer-pinned" aria-hidden="true">
                    <div>
                      {pinned.map((line) => (
                        <div key={line} className="du-developer-row" onClick={() => { reveal(line, "start"); setCursor({ anchor: line, head: line }); }}>
                          {showBlame && <span className="du-developer-blame" />}
                          <span className="du-developer-gutter">{lineNumbers && <span className="du-developer-number">{line + firstLine}</span>}<span className="du-developer-fold" /></span>
                          <span className="du-developer-cell"><LineText text={lines[line]} tokens={tokensAt(line)} /></span>
                        </div>
                      ))}
                    </div>
                  </div>
                )}
                <div ref={rows.listRef} className="du-developer-list" role="presentation" style={{ height: rows.total }} onPointerDown={(event) => {
                  if ((event.target as HTMLElement).closest(".du-developer-cell") && !(event.target as HTMLElement).closest("button")) held.press(event, rows.indexAt(event.clientY));
                }}>
                  <div className="du-developer-window" role="presentation" style={{ top: rows.offset }}>{drawn}</div>
                </div>
              </div>
              <Ruler count={items.length} marks={rulerMarks} onJump={(index) => rows.scrollTo(index, "center")} />
              {chosenCount > 0 && (
                <PickedLines
                  count={chosenCount} copied={() => textOf(chosen)} actions={actions}
                  onAction={(action) => { view?.focus({ preventScroll: true }); action.onSelect(chosen, textOf(chosen)); setChosen(NO_RANGES); }} onClear={() => { setChosen(NO_RANGES); view?.focus({ preventScroll: true }); }}
                />
              )}
            </div>
          )}
      {partial && status === "ready" && (partial.total === undefined ? !partial.ahead || partial.busy : lines.length < partial.total) && (
        <footer className="du-developer-partial">
          <span>{words.partial(lines.length, partial.total)}</span>
          {partial.onMore && !partial.ahead && <Button size="sm" variant="ghost" busy={partial.busy} onClick={partial.onMore}>{words.loadMore}</Button>}
        </footer>
      )}
      {menu && <MenuAt at={menu.anchor} label={words.lineActions} onClose={closeMenu}
        entries={[{ type: "label", label: menu.ranges.length > 1 ? words.pickedCount(countRanges(menu.ranges)) : words.lineRange(menu.ranges[0].start, menu.ranges[0].end) }, ...menuItems(menu.ranges)]} />}
    </section>
  );
}

interface CodeRowProps {
  id: string;
  index: number;
  line: number;
  number: number;
  text: string;
  tokens: readonly Token[];
  marks: readonly Mark[];
  selected: boolean;
  current: boolean;
  tone?: string;
  foldable: boolean;
  hidden: number;
  tail: string;
  /** 画几条缩进参考线，从 0 起；没有缩进为 -1。 */
  guides: number;
  numbers: boolean;
  diagnostics?: readonly CodeDiagnostic[];
  /** undefined 表示这份代码不显示来历，null 表示这一行没有来历。 */
  blame?: LineBlame | null;
  blameFirst: boolean;
  onBlame?: (blame: LineBlame) => void;
  onFold: (line: number) => void;
  onMenu: (anchor: MenuPlace, line: number) => void;
  onDrag: (event: PointerEvent) => void;
  measure?: (node: HTMLElement | null) => (() => void) | undefined;
}

const CodeRow = memo(function CodeRow(props: CodeRowProps) {
  const words = useWords();
  const { line, number, diagnostics, blame } = props;
  const first = diagnostics?.[0];
  return (
    <div
      ref={props.measure} id={props.id} className="du-developer-row" role="row" aria-rowindex={number} aria-selected={props.selected}
      data-line={line} data-index={props.index} data-key={line} data-current={props.current || undefined} data-tone={props.tone}
      data-severity={first?.severity}
      style={props.guides >= 0 ? { "--du-developer-indent": props.guides } as CSSProperties : undefined}
    >
      {blame !== undefined && (
        <span className="du-developer-blame" role="gridcell" data-first={props.blameFirst || undefined} title={blame ? `${blame.summary}\n${blame.author} · ${blame.when}` : undefined}>
          {blame && props.blameFirst && (
            <button type="button" tabIndex={-1} disabled={!props.onBlame} onClick={() => props.onBlame?.(blame)}>
              <Icon name={blame.agent ? "agent" : "person"} size="xs" /><span>{blame.author}</span><time>{blame.when}</time>
            </button>
          )}
        </span>
      )}
      <span className="du-developer-gutter" role="rowheader">
        <button
          type="button" className="du-developer-line-menu" tabIndex={-1} aria-label={words.actionsOfLine(number)} title={words.lineActions}
          onClick={(event) => props.onMenu(event.currentTarget, line)}
        ><Icon name="more" size="xs" /></button>
        {props.numbers && <span className="du-developer-number" onPointerDown={props.onDrag}>{number}</span>}
        <span className="du-developer-fold">
          {props.foldable && (
            <button
              type="button" tabIndex={-1} aria-expanded={!props.hidden} aria-label={props.hidden ? words.unfoldLine(number) : words.foldLine(number)}
              data-folded={props.hidden ? true : undefined} onClick={() => props.onFold(line)}
            ><Icon name="chevronDown" size="xs" /></button>
          )}
        </span>
      </span>
      <span className="du-developer-cell" role="gridcell">
        <LineText text={props.text} tokens={props.tokens} marks={props.marks} />
        {props.hidden > 0 && (
          <button type="button" className="du-developer-folded" tabIndex={-1} onClick={() => props.onFold(line)}>{words.hiddenLines(props.hidden)}</button>
        )}
        {props.hidden > 0 && /^[}\])]/.test(props.tail) && <span className="du-developer-fold-tail" aria-hidden="true">{props.tail}</span>}
        {first && (
          <span className="du-developer-inline-problem" data-tone={first.severity} title={diagnostics!.map((item) => item.message).join("\n")}>
            <Icon name={first.severity === "error" ? "failure" : first.severity === "warning" ? "alert" : "info"} size="xs" />
            {first.message}{diagnostics!.length > 1 && <em>{words.andMore(diagnostics!.length - 1)}</em>}
          </span>
        )}
      </span>
    </div>
  );
});
