/**
 * 一份文件的变更：统一与左右两种排法，块间折叠，词级标出，行上评论，逐块取舍。
 * 可以自己滚动，也可以交给外层一起滚（`scroller`），多份文件连着看时用后一种。
 */
import { Badge } from "../../foundation/Status.tsx";
import {
  memo, useCallback, useImperativeHandle, useId, useMemo, useRef, useState,
  type ClipboardEvent, type CSSProperties, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type Ref,
} from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { announce } from "../../foundation/announce.ts";
import { useCopy } from "../../foundation/hooks.ts";
import { cx, isComposing } from "../../foundation/utils.ts";
import { wordSpans, type DiffLine, type DiffSide, type FileChange, type Hunk, type HunkDecision } from "../core/diff.ts";
import type { Token } from "../core/highlight.ts";
import { languageOf, normalLanguage } from "../core/language.ts";
import { formatHunk } from "../core/patch.ts";
import { holdsPick, lineRanges, NO_PICKS, pickAll, pickedLines, pickRun, type DiffPicks } from "../core/picks.ts";
import type { DiffAnchor, ReviewHandlers, ReviewThread } from "../core/review.ts";
import {
  anchorKey, buildRows, gapOf, gapRange, hunkTokens, lineKey, type DiffMode, type DiffRow, type Expansions,
} from "../core/rows.ts";
import { compileSearch, type SearchQuery } from "../core/search.ts";
import { columns, ROW_HEIGHT, widest, type DeveloperSize } from "../core/text.ts";
import { typing, useHighlighter, useLatest, useWidth } from "../hooks/basics.ts";
import { DraftContext, draftAnchors, draftKey, useDraftStore } from "../hooks/drafts.ts";
import { strideOf, useRowDrag, useSelectionHold } from "../hooks/lines.ts";
import { useVirtualRows } from "../../foundation/virtual.ts";
import { LineText, type Mark } from "../parts/LineText.tsx";
import type { MenuPlace } from "../../navigation/overlay/Menu.tsx";
import { PickedLines, type LineAction } from "../parts/PickedLines.tsx";
import { useWords } from "../words.ts";
import { CodeCommentComposer } from "./CodeCommentComposer.tsx";
import { ThreadCard } from "./Thread.tsx";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { MenuAt, type MenuEntry, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import "../styles/diff.css";

export type Decisions = Readonly<Record<string, HunkDecision | undefined>>;

/** 搜到的一处在这份变更的哪里。 */
export interface DiffFound { side: DiffSide; line: number; from: number }

export interface DiffViewHandle {
  focus: () => void;
  /** 滚到某一行；藏在空隙里就先展开。 */
  reveal: (anchor: DiffAnchor) => void;
  /** 走到第一处或最后一处改动；没有改动返回 false。 */
  revealChange: (which: "first" | "last") => boolean;
  comment: (anchor: DiffAnchor) => void;
  /** 从当前行走到下一处或上一处改动，返回是第几处；这份里没有了返回 -1。 */
  step: (way: 1 | -1) => number;
  /** 正看着新文件的哪一行。补丁没写行号时不知道。 */
  place: () => number | undefined;
}

export interface DiffViewProps extends ReviewHandlers {
  file: FileChange;
  mode?: DiffMode;
  size?: DeveloperSize;
  wrap?: boolean;
  language?: string;
  /** 外层的滚动元素。不给就自己滚；给 null 表示外层还没准备好。 */
  scroller?: HTMLElement | null;
  /** 自己滚动时，高度随内容长到最多这么多行，再长就滚。 */
  fit?: number;
  /** 外层粘住的页眉有多高。 */
  inset?: number;
  threads?: readonly ReviewThread[];
  activeThread?: string;
  decisions?: Decisions;
  /** 给了就能逐块采用或退回；再按一次同一个是撤回，传 null。 */
  onDecide?: (hunk: Hunk, decision: HunkDecision | null) => void;
  hunkActions?: (hunk: Hunk) => ReactNode;
  /** 对所选几行做的事。给了就在选中时浮出操作条，行菜单里也有。 */
  actions?: readonly LineAction[];
  /** 没有全文时，点「载入上下文」会叫它；补上 `before` 与 `after` 即可展开。 */
  onRequestContext?: () => void | Promise<unknown>;
  query?: SearchQuery;
  found?: DiffFound;
  /** 键盘走到头还要继续：1 往后，-1 往前。`by` 说是逐行走还是逐处改动走。不给时，逐处走会绕回另一头。 */
  onEdge?: (way: 1 | -1, by: "line" | "change") => void;
  label?: string;
  className?: string;
  ref?: Ref<DiffViewHandle>;
}

const NO_THREADS: readonly ReviewThread[] = [];
const NO_ACTIONS: readonly LineAction[] = [];
const NO_LINES: readonly string[] = [];
const NO_TOKENS: readonly Token[] = [];
const NO_MARKS: readonly Mark[] = [];
const STEP = 20;
const BAR = 32;

function lineNumber(row: DiffRow | undefined, side: DiffSide): number | undefined {
  if (row?.kind === "line") return side === "old" ? row.line.oldLine : row.line.newLine;
  if (row?.kind === "pair") return side === "old" ? row.left?.oldLine : row.right?.newLine;
  return undefined;
}

function lineOn(row: DiffRow | undefined, side: DiffSide): DiffLine | undefined {
  return row?.kind === "line" ? row.line : row?.kind === "pair" ? (side === "old" ? row.left : row.right) : undefined;
}

const lineText = (row: DiffRow, side: DiffSide): string => lineOn(row, side)?.text ?? "";

/** 单看这一行时，它算哪一侧。 */
function naturalSide(row: DiffRow | undefined, wanted: DiffSide = "new"): DiffSide {
  return lineNumber(row, wanted) !== undefined ? wanted : wanted === "new" ? "old" : "new";
}

/** 正在进行的一次选择：从哪一行起，在原来选好的上面加还是减。 */
interface Gesture { base: DiffPicks; from: string; side: DiffSide; off?: boolean }

export function DiffView(props: DiffViewProps) {
  const {
    file, mode = "unified", size = "md", wrap = false, scroller, fit, inset = 0, threads = NO_THREADS, activeThread, decisions,
    onDecide, hunkActions, actions = NO_ACTIONS, onRequestContext, query, found, onEdge, label, className, ref,
    onComment, onReply, onResolve, onEdit, onDelete, onResend, onApplySuggestion, drafts: allowDrafts,
  } = props;
  const words = useWords();
  const id = useId();
  const store = useDraftStore();
  const { copy } = useCopy();
  const language = props.language ? normalLanguage(props.language) : languageOf(file.path);
  const height = ROW_HEIGHT[size];
  const [own, setOwn] = useState<HTMLElement | null>(null);
  const [root, setRoot] = useState<HTMLElement | null>(null);
  const standalone = scroller === undefined;
  const view = scroller === undefined ? own : scroller;

  /* ---------- 行 ---------- */

  const [expansions, setExpansions] = useState<Expansions>({});
  const [expandedFor, setExpandedFor] = useState(file.hunks);
  if (expandedFor !== file.hunks) {
    setExpandedFor(file.hunks);
    setExpansions({});
  }
  const [drafts, setDrafts] = useState<readonly DiffAnchor[]>(() => draftAnchors(store, file.id));
  const bars = !!onDecide || !!hunkActions;
  const built = useMemo(
    () => buildRows(file, { mode, expansions, threads, drafts, bars }),
    [file, mode, expansions, threads, drafts, bars],
  );
  const { rows } = built;
  const latest = useLatest({ rows, built, file, found });

  const width = useWidth(root);
  const digits = useMemo(() => {
    let most = Math.max(file.before?.length ?? 0, file.after?.length ?? 0);
    for (const hunk of file.hunks) most = Math.max(most, hunk.oldStart + hunk.oldCount, hunk.newStart + hunk.newCount);
    return Math.max(2, String(most).length);
  }, [file]);
  const unit = height * 0.385;
  const gutter = mode === "split" ? (digits + 2) * unit + 32 : (digits * 2 + 2) * unit + 46;
  const cell = Math.max(80, (mode === "split" ? width / 2 : width) - gutter);
  const widestColumns = useMemo(
    () => wrap ? 0 : Math.max(widest(file.hunks.flatMap((hunk) => hunk.lines.map((line) => line.text))), Object.keys(expansions).length ? widest(file.after ?? NO_LINES) : 0),
    [file, wrap, expansions],
  );
  const estimate = useCallback((index: number) => {
    const row = rows[index];
    if (row.kind === "bar") return BAR;
    if (row.kind === "threads") return row.threads.reduce((sum, thread) => sum + (thread.resolved ? 40 : 64 + thread.comments.length * 72), 12);
    if (row.kind === "draft") return 176;
    if (!wrap || !width) return height;
    const longest = Math.max(columns(lineText(row, "old")), columns(lineText(row, "new")));
    return Math.max(1, Math.ceil((longest * unit) / cell)) * height;
  }, [rows, wrap, width, height, unit, cell]);
  const keyOf = useCallback((index: number) => rows[index].key, [rows]);
  const held = useSelectionHold();
  const virtual = useVirtualRows({
    count: rows.length, estimate, keyOf, scroller: view, inset, hold: held.hold,
    epoch: `${mode}${size}${wrap ? `w${width}` : ""}`,
  });
  const { scrollTo, indexAt } = virtual;

  /* ---------- 高亮与标记 ---------- */

  const oldTokens = useHighlighter(file.before ?? NO_LINES, language);
  const newTokens = useHighlighter(file.after ?? NO_LINES, language);
  const tokensOf = (line: DiffLine | undefined, hunk: Hunk | undefined): readonly Token[] => {
    if (!line) return NO_TOKENS;
    if (line.newLine !== undefined ? file.after : file.before) {
      return line.newLine !== undefined ? newTokens(line.newLine - 1) : oldTokens(line.oldLine! - 1);
    }
    return hunk ? hunkTokens(hunk, language).get(line) ?? NO_TOKENS : NO_TOKENS;
  };
  const pattern = useMemo(() => query?.text ? compileSearch(query).pattern : null, [query]);
  const markCache = useMemo(() => new WeakMap<DiffLine, readonly Mark[]>(), [pattern]);
  const marksOf = (line: DiffLine | undefined, hunk: Hunk | undefined): readonly Mark[] => {
    if (!line) return NO_MARKS;
    const here = found && (found.side === "old" ? line.oldLine : line.newLine) === found.line && (line.kind === "del") === (found.side === "old");
    let marks = here ? undefined : markCache.get(line);
    if (marks) return marks;
    const list: Mark[] = [];
    if (hunk && line.kind !== "context") {
      for (const span of wordSpans(hunk).get(line) ?? []) list.push({ ...span, kind: line.kind === "add" ? "added" : "removed" });
    }
    if (pattern) for (const match of line.text.matchAll(pattern)) {
      if (!match[0]) continue;
      list.push({ from: match.index, to: match.index + match[0].length, kind: "found" });
      if (here && match.index === found.from) list.push({ from: match.index, to: match.index + match[0].length, kind: "current" });
    }
    marks = list.length ? list : NO_MARKS;
    if (!here) markCache.set(line, marks);
    return marks;
  };

  /* ---------- 横向滚动：两侧同步，行号不动 ---------- */

  const slider = useRef<HTMLDivElement>(null);
  const slide = () => root?.style.setProperty("--du-developer-shift", `${-(slider.current?.scrollLeft ?? 0)}px`);
  const showColumn = useCallback((text: string, from: number) => {
    const bar = slider.current;
    if (!bar || wrap) return;
    const x = columns(text.slice(0, from)) * unit;
    if (x < bar.scrollLeft || x > bar.scrollLeft + cell - 60) bar.scrollLeft = Math.max(0, x - cell / 2);
  }, [cell, unit, wrap]);

  /* ---------- 当前行、所选的行 ---------- */

  const [cursor, setCursor] = useState<{ key: string; side: DiffSide } | null>(null);
  const [picks, setPicks] = useState(NO_PICKS);
  const gesture = useRef<Gesture | null>(null);
  /** 停在一行以后，人又自己滚开了。 */
  const strayed = useRef(false);
  const head = cursor ? built.at.get(cursor.key) ?? -1 : -1;
  const picked = useMemo(() => picks.keys.size ? pickedLines(file, picks) : null, [file, picks]);
  const unpick = useCallback(() => { gesture.current = null; setPicks(NO_PICKS); }, []);

  const originalOf = useCallback((anchor: DiffAnchor): string[] => {
    const lines: string[] = [];
    const from = anchor.startLine ?? anchor.line;
    const whole = anchor.side === "old" ? file.before : file.after;
    if (whole) return whole.slice(from - 1, anchor.line);
    for (const hunk of file.hunks) for (const line of hunk.lines) {
      const number = anchor.side === "old" ? line.oldLine : line.newLine;
      if (number !== undefined && number >= from && number <= anchor.line) lines.push(line.text);
    }
    return lines;
  }, [file]);

  const dragSide = useRef<DiffSide>("new");
  // 只有一列时增删都能选进来；左右对照时只选按下的那一侧。
  const within = (side: DiffSide) => mode === "split" ? side : undefined;
  /** 把这次选择拉到这一行。 */
  const pickTo = (row: DiffRow | undefined, side: DiffSide) => {
    const line = lineOn(row, side);
    const now = gesture.current;
    if (line && now) setPicks(pickRun(file, now.base, now.from, lineKey(line), { side: within(side), off: now.off }));
  };
  const pickRow = (index: number, extend: boolean, add: boolean) => {
    const row = rows[index];
    const side = naturalSide(row, dragSide.current);
    const line = lineOn(row, side);
    if (!row || !line) return;
    dragSide.current = side;
    strayed.current = false;
    setCursor({ key: row.key, side });
    const from = gesture.current;
    if (extend && from && (mode === "unified" || from.side === side)) {
      gesture.current = { base: add ? picks : NO_PICKS, from: from.from, side };
      pickTo(row, side);
      return;
    }
    const already = holdsPick(picks, line, within(side));
    gesture.current = { base: add ? picks : NO_PICKS, from: lineKey(line), side, off: add && already };
    // 只选了这一行时，再点一下是取消。
    if (!add && already && picks.keys.size === 1) setPicks(NO_PICKS);
    else pickTo(row, side);
  };
  const drag = useRowDrag({
    scroller: view, indexAt,
    onStart: (index, extend, add) => {
      root?.focus({ preventScroll: true });
      document.getSelection()?.removeAllRanges();
      pickRow(index, extend, add);
    },
    onMove: (index) => {
      const row = rows[index];
      if (!row || !lineOn(row, dragSide.current)) return;
      setCursor({ key: row.key, side: dragSide.current });
      pickTo(row, dragSide.current);
    },
  });
  const onGutter = useCallback((event: PointerEvent, side: DiffSide) => {
    dragSide.current = side;
    drag(event);
  }, [drag]);

  /* ---------- 展开与定位 ---------- */

  const open = useCallback((gap: number, way: "up" | "down" | "all") => {
    setExpansions((before) => {
      const now = before[gap] ?? { top: 0, bottom: 0 };
      const { count } = gapRange(latest.current.file, gap);
      const next = way === "all" ? { top: count, bottom: 0 }
        : way === "down" ? { ...now, top: now.top + STEP } : { ...now, bottom: now.bottom + STEP };
      return { ...before, [gap]: next };
    });
  }, [latest]);

  const findRow = useCallback((anchor: DiffAnchor) =>
    latest.current.rows.findIndex((row) => lineNumber(row, anchor.side) === anchor.line), [latest]);

  const reveal = useCallback((anchor: DiffAnchor) => {
    const go = () => {
      const index = findRow(anchor);
      if (index < 0) return;
      const { found: match, rows } = latest.current;
      setCursor({ key: rows[index].key, side: anchor.side });
      scrollTo(index, "center");
      if (match?.side === anchor.side && match.line === anchor.line) showColumn(lineText(rows[index], anchor.side), match.from);
    };
    if (findRow(anchor) >= 0) { go(); return; }
    const gap = gapOf(latest.current.file, anchor);
    if (gap < 0 || !latest.current.file.after) return;
    const { old, new: fresh, count } = gapRange(latest.current.file, gap);
    const offset = anchor.line - (anchor.side === "old" ? old : fresh);
    setExpansions((before) => {
      const now = before[gap] ?? { top: 0, bottom: 0 };
      return {
        ...before,
        [gap]: count <= 120 ? { top: count, bottom: 0 }
          : offset <= count / 2 ? { ...now, top: Math.max(now.top, offset + 6) } : { ...now, bottom: Math.max(now.bottom, count - offset + 7) },
      };
    });
    requestAnimationFrame(() => requestAnimationFrame(go));
  }, [findRow, latest, scrollTo, showColumn]);

  const stepChange = (way: 1 | -1): number => {
    const { changes } = built;
    // 人自己滚开以后，从眼前的地方接着找，不从先前停的那一行。
    const from = head < 0 || strayed.current ? virtual.first - (way > 0 ? 1 : 0) : head;
    // 往前走时，先回到所在这一处的开头。
    const next = way > 0 ? changes.findIndex((index) => index > from) : changes.findLastIndex((index) => index < from);
    if (next >= 0) toChange(changes[next]);
    return next;
  };
  const placeNow = () => {
    for (let index = head >= virtual.first && head <= virtual.last ? head : virtual.first; index < rows.length; index++) {
      const row = rows[index], line = lineNumber(row, "new");
      if (line !== undefined) return "hunk" in row && row.hunk?.unnumbered ? undefined : line;
    }
    return undefined;
  };
  const steps = useLatest({ stepChange, placeNow });

  const toChange = useCallback((index: number) => {
    const row = latest.current.rows[index];
    if (!row) return;
    strayed.current = false;
    setCursor({ key: row.key, side: naturalSide(row) });
    unpick();
    scrollTo(index, "center");
  }, [latest, scrollTo, unpick]);

  const comment = useCallback((anchor: DiffAnchor) => {
    const key = draftKey(file.id, anchor);
    if (!store.has(key)) store.set(key, "");
    setDrafts((before) => before.some((item) => anchorKey(item) === anchorKey(anchor)) ? before : [...before, anchor]);
    unpick();
    requestAnimationFrame(() => {
      const index = latest.current.built.at.get(`d${anchorKey(anchor)}`);
      if (index !== undefined) scrollTo(index, "nearest");
    });
  }, [file.id, latest, scrollTo, store, unpick]);
  const dropDraft = (anchor: DiffAnchor) => {
    store.delete(draftKey(file.id, anchor));
    setDrafts((before) => before.filter((item) => anchorKey(item) !== anchorKey(anchor)));
    root?.focus({ preventScroll: true });
  };

  useImperativeHandle(ref, () => ({
    focus: () => root?.focus({ preventScroll: true }),
    reveal,
    revealChange: (which) => {
      const { changes } = latest.current.built;
      if (!changes.length) return false;
      toChange(which === "first" ? changes[0] : changes[changes.length - 1]);
      root?.focus({ preventScroll: true });
      return true;
    },
    comment,
    step: (way) => steps.current.stepChange(way),
    place: () => steps.current.placeNow(),
  }), [comment, latest, reveal, root, steps, toChange]);

  const commentAt = useCallback((index: number, side: DiffSide) => {
    const { file, rows } = latest.current;
    const line = lineNumber(rows[index], side);
    if (line === undefined) return;
    // 分开选了几处时，评论写给这一行所在的那一段。
    const range = holdsPick(picks, lineOn(rows[index], side), side) ? lineRanges(file, { ...picks, side }).find((item) => line >= item.start && line <= item.end) : undefined;
    comment({ side, line: range?.end ?? line, startLine: range && range.start !== range.end ? range.start : undefined });
  }, [comment, latest, picks]);

  const decide = (hunk: Hunk, decision: HunkDecision) => {
    const next = decisions?.[hunk.id] === decision ? null : decision;
    onDecide?.(hunk, next);
    announce(next === "accepted" ? words.accepted : next === "rejected" ? words.rejected : words.decisionCleared);
  };

  /* ---------- 菜单与键盘 ---------- */

  const [menu, setMenu] = useState<{ anchor: MenuPlace; index: number; side: DiffSide } | null>(null);
  const closeMenu = useCallback(() => setMenu(null), []);
  /** 停在选区里就是整个选区，不在就只是这一行。 */
  const picksAt = (index: number, side: DiffSide): DiffPicks => {
    const line = lineOn(rows[index], side);
    return !line || holdsPick(picks, line, within(side)) ? picks : { side: within(side), keys: new Set([lineKey(line)]) };
  };
  const plainText = (now: DiffPicks) => pickedLines(file, now).lines.map((line) => line.text);
  const act = (action: LineAction, now: DiffPicks) => action.onSelect(lineRanges(file, now), pickedLines(file, now).text);
  const menuItems = (index: number, side: DiffSide): MenuEntryList => {
    const row = rows[index];
    const line = lineNumber(row, side);
    const lines = plainText(picksAt(index, side));
    const hunk = row.kind === "line" || row.kind === "pair" ? row.hunk : undefined;
    const numbered = !hunk?.unnumbered;
    return [
      ...actions.map(({ onSelect: _, ...action }): MenuEntry => ({ ...action, onSelect: () => act(actions.find(({ id }) => id === action.id)!, picksAt(index, side)) })),
      ...(actions.length ? [{ type: "separator" as const }] : []),
      ...(onComment && line !== undefined ? [{ id: "comment", label: lines.length > 1 ? words.commentLines(lines.length) : words.commentLine, icon: "chat" as const, shortcut: "c", onSelect: () => commentAt(index, side) }] : []),
      { id: "copy", label: lines.length > 1 ? words.copyLines(lines.length) : words.copyLine, icon: "copy", shortcut: "mod+c", onSelect: () => void copy(lines.join("\n")) },
      ...(numbered ? [{ id: "place", label: words.copyPlace, icon: "hash" as const, onSelect: () => void copy(`${side === "old" ? file.oldPath ?? file.path : file.path}:${line}`) }] : []),
      ...(hunk ? [{ type: "separator" as const }, { id: "patch", label: words.copyHunk, icon: "diff" as const, onSelect: () => void copy(`${formatHunk(hunk)}\n`) }] : []),
      ...(hunk && onDecide ? [
        { id: "accept", label: words.accept, icon: "check" as const, shortcut: "a", checked: decisions?.[hunk.id] === "accepted" ? true : undefined, onSelect: () => decide(hunk, "accepted") },
        { id: "reject", label: words.reject, icon: "undo" as const, shortcut: "x", checked: decisions?.[hunk.id] === "rejected" ? true : undefined, onSelect: () => decide(hunk, "rejected") },
      ] : []),
    ];
  };

  const press = (event: KeyboardEvent) => {
    if (isComposing(event) || typing(event.target) || event.target !== root) return;
    const mod = event.ctrlKey || event.metaKey;
    const row = rows[head];
    const side = cursor?.side ?? "new";
    const hunk = row && (row.kind === "line" || row.kind === "pair" || row.kind === "bar") ? row.hunk : undefined;
    const plain = !mod && !event.altKey;
    if (plain && (event.key === "n" || event.key === "p")) {
      if (stepChange(event.key === "n" ? 1 : -1) >= 0) { /* 已经走到 */ }
      else if (onEdge) onEdge(event.key === "n" ? 1 : -1, "change");
      else if (built.changes.length) {
        toChange(event.key === "n" ? built.changes[0] : built.changes[built.changes.length - 1]);
        announce(event.key === "n" ? words.backToFirst : words.backToLast);
      }
    } else if (mod && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "a") {
      document.getSelection()?.removeAllRanges();
      setPicks(pickAll(file));
    } else if (plain && event.key === "c" && onComment && lineNumber(row, side) !== undefined) commentAt(head, side);
    else if (plain && event.key === "a" && hunk && onDecide) decide(hunk, "accepted");
    else if (plain && event.key === "x" && hunk && onDecide) decide(hunk, "rejected");
    else if (event.key === "Enter" && row?.kind === "bar" && row.hidden && row.known) open(row.gap, "all");
    else if ((event.key === "Enter" || event.key === "ContextMenu" || (event.shiftKey && event.key === "F10")) && lineNumber(row, side) !== undefined) {
      const box = document.getElementById(`${id}-${head}`)?.getBoundingClientRect();
      if (box) setMenu({ anchor: { x: box.left + 40, y: box.bottom }, index: head, side });
    } else if (plain && !event.shiftKey && (event.key === "ArrowLeft" || event.key === "ArrowRight")) {
      const wanted = event.key === "ArrowLeft" ? "old" : "new";
      if (mode === "split" && row && lineNumber(row, wanted) !== undefined) setCursor({ key: row.key, side: wanted });
      else if (slider.current) slider.current.scrollLeft += event.key === "ArrowLeft" ? -48 : 48;
    } else if (event.key === "Escape") {
      if (!picked) return;
      unpick();
    } else {
      const from = head < 0 ? (event.key === "ArrowUp" ? virtual.last + 1 : virtual.first - 1) : head;
      let next = strideOf(event, from, rows.length, Math.max(1, virtual.last - virtual.first - 1));
      if (next === null) return;
      if (next === from && onEdge && (event.key === "ArrowDown" || event.key === "ArrowUp")) { onEdge(event.key === "ArrowDown" ? 1 : -1, "line"); event.preventDefault(); return; }
      const way = next >= from ? 1 : -1;
      const skip = (index: number) => rows[index]?.kind === "threads" || rows[index]?.kind === "draft";
      while (skip(next) && next + way >= 0 && next + way < rows.length) next += way;
      const target = rows[next];
      const fits = naturalSide(target, side);
      if (event.shiftKey) {
        const start = lineOn(row, side) ?? lineOn(target, side);
        const from = gesture.current ?? (start && { from: lineKey(start), side });
        if (from) {
          gesture.current = { base: NO_PICKS, from: from.from, side: from.side };
          pickTo(target, from.side);
        }
      } else unpick();
      strayed.current = false;
      setCursor({ key: target.key, side: target.kind === "bar" ? side : fits });
      scrollTo(next);
    }
    event.preventDefault();
    event.stopPropagation();
  };

  const onCopy = (event: ClipboardEvent) => {
    if (typing(event.target) || document.getSelection()?.isCollapsed === false) return;
    // 选了几行就是那几行，不看停在哪；没选才是停着的这一行。
    const lines = picked ? picked.lines.map((line) => line.text) : head < 0 ? [] : plainText(picksAt(head, cursor?.side ?? "new"));
    if (!lines.length) return;
    event.preventDefault();
    event.clipboardData.setData("text/plain", lines.join("\n"));
  };

  const sideAt = (target: EventTarget | null): DiffSide | undefined =>
    (target as HTMLElement | null)?.closest<HTMLElement>("[data-side]")?.dataset.side as DiffSide | undefined;
  const onContextMenu = (event: MouseEvent) => {
    const node = (event.target as HTMLElement).closest<HTMLElement>(".du-developer-diff-row");
    if (!node || document.getSelection()?.isCollapsed === false) return;
    const index = Number(node.dataset.index);
    const side = naturalSide(rows[index], sideAt(event.target) ?? "new");
    event.preventDefault();
    setCursor({ key: rows[index].key, side });
    setMenu({ anchor: { x: event.clientX, y: event.clientY }, index, side });
  };
  const onPointerDown = (event: PointerEvent) => {
    const target = event.target as HTMLElement;
    if (!target.closest(".du-developer-cell") || target.closest("button")) return;
    // 左右对照时只选得中一侧的文字，复制出来才是一段完整的代码。
    if (root) root.dataset.selecting = sideAt(target) ?? "";
    held.press(event, indexAt(event.clientY));
  };

  /* ---------- 画 ---------- */

  const handlers = { onReply, onResolve, onEdit, onDelete, onResend, onApplySuggestion };
  const drawn: ReactNode[] = [];
  for (let index = virtual.start; index < virtual.end; index++) {
    const row = rows[index];
    const shared = { "data-index": index, "data-key": row.key };
    if (row.kind === "bar") {
      drawn.push(
        <HunkBar
          key={row.key} {...shared} id={`${id}-${index}`} row={row} current={index === head} onOpen={open}
          picked={picks.keys.has(row.known && row.hidden ? `n${gapRange(file, row.gap).new + (expansions[row.gap]?.top ?? 0) + 1}` : row.key)} onRequestContext={onRequestContext}
          decision={row.hunk && decisions?.[row.hunk.id]} onDecide={onDecide && decide} actions={row.hunk && hunkActions?.(row.hunk)}
        />,
      );
    } else if (row.kind === "threads") {
      drawn.push(
        <div key={row.key} {...shared} ref={virtual.measure} role="row" className="du-developer-diff-note" data-side={mode === "split" ? row.side : undefined}>
          <div role="gridcell">
            {row.threads.map((thread) => (
              <ThreadCard key={thread.id} thread={thread} {...handlers} language={language} original={originalOf(thread.anchor)} current={thread.id === activeThread} />
            ))}
          </div>
        </div>,
      );
    } else if (row.kind === "draft") {
      const { anchor } = row;
      drawn.push(
        <div key={row.key} {...shared} ref={virtual.measure} role="row" className="du-developer-diff-note" data-side={mode === "split" ? row.side : undefined}>
          <div role="gridcell">
            <CodeCommentComposer
              keep={draftKey(file.id, anchor)} place={words.commentPlace(anchor.side === "old", anchor.startLine ?? anchor.line, anchor.line)}
              original={originalOf(anchor)} language={language} draftLabel={allowDrafts ? words.addToReview : undefined}
              onCancel={() => dropDraft(anchor)}
              onSubmit={async (body, options) => { await onComment?.(anchor, body, options); dropDraft(anchor); }}
            />
          </div>
        </div>,
      );
    } else {
      const decision = row.hunk && decisions?.[row.hunk.id];
      const left = row.kind === "pair" ? row.left : row.line;
      const right = row.kind === "pair" ? row.right : undefined;
      drawn.push(
        <DiffLineRow
          key={row.key} id={`${id}-${index}`} index={index} rowKey={row.key} split={mode === "split"} left={left} right={right}
          leftTokens={tokensOf(left, row.hunk)} rightTokens={right === left ? tokensOf(left, row.hunk) : tokensOf(right, row.hunk)}
          leftMarks={marksOf(left, row.hunk)} rightMarks={right === left ? marksOf(left, row.hunk) : marksOf(right, row.hunk)}
          current={index === head ? cursor!.side : undefined} decision={decision}
          leftPicked={holdsPick(picks, left, within("old"))} rightPicked={holdsPick(picks, right, within("new"))}
          numbered={!row.hunk?.unnumbered} commentable={!!onComment} onComment={commentAt} onGutter={onGutter} measure={wrap ? virtual.measure : undefined}
        />,
      );
    }
  }

  const css = {
    "--du-developer-digits": digits, "--du-developer-row": `${height}px`, "--du-developer-columns": widestColumns,
    maxHeight: standalone && fit ? fit * height + BAR : undefined,
  } as CSSProperties;
  const body = (
    <>
      <div
        ref={setRoot} className="du-developer-diff-grid" role="grid" tabIndex={0} aria-readonly="true" aria-rowcount={rows.length}
        aria-label={label ?? words.changesOf(file.path)} aria-activedescendant={head >= virtual.start && head < virtual.end ? `${id}-${head}` : undefined}
        onKeyDown={press} onCopy={onCopy} onContextMenu={onContextMenu} onPointerDown={onPointerDown}
        onWheel={(event) => {
          strayed.current = true;
          const amount = event.deltaX || (event.shiftKey ? event.deltaY : 0);
          if (amount && slider.current) slider.current.scrollLeft += amount;
        }}
      >
        <div ref={virtual.listRef} className="du-developer-list" role="presentation" style={{ height: virtual.total }}>
          <div className="du-developer-window" role="presentation" style={{ top: virtual.offset }}>{drawn}</div>
        </div>
      </div>
      {picked && (
        <PickedLines
          count={picked.lines.length} missed={picked.missed} copied={() => picked.lines.map((line) => line.text).join("\n")} actions={actions}
          onAction={(action) => { root?.focus({ preventScroll: true }); act(action, picks); unpick(); }} onClear={() => { unpick(); root?.focus({ preventScroll: true }); }}
        />
      )}
      {!wrap && (
        <div ref={slider} className="du-developer-diff-slider" aria-hidden="true" onScroll={slide}><div /></div>
      )}
    </>
  );
  return (
    <DraftContext value={store}>
      <div className={cx("du-developer-diff", className)} data-size={size} data-mode={mode} data-wrap={wrap || undefined} data-own={standalone || undefined} style={css}>
        {standalone ? <div ref={setOwn} className="du-developer-scroller">{body}</div> : body}
        {menu && <MenuAt at={menu.anchor} entries={menuItems(menu.index, menu.side)} label={words.lineActions} onClose={closeMenu} />}
      </div>
    </DraftContext>
  );
}

function HunkBar({ row, id, current, picked, onOpen, onRequestContext, decision, onDecide, actions, ...rest }: {
  row: Extract<DiffRow, { kind: "bar" }>; id: string; current: boolean; picked: boolean; onOpen: (gap: number, way: "up" | "down" | "all") => void;
  onRequestContext?: () => void | Promise<unknown>; decision?: HunkDecision; onDecide?: (hunk: Hunk, decision: HunkDecision) => void;
  actions?: ReactNode; "data-index": number; "data-key": string;
}) {
  const words = useWords();
  const { hunk, hidden, gap } = row;
  const { copy } = useCopy();
  return (
    <div {...rest} id={id} role="row" className="du-developer-hunk" data-current={current || undefined} data-picked={picked || undefined} data-decision={decision}>
      <span role="gridcell" className="du-developer-hunk-open">
        {row.down && hidden > STEP && <IconButton size="xs" icon="chevronDown" label={words.showNext(STEP)} tabIndex={-1} onClick={() => onOpen(gap, "down")} />}
        {row.up && hidden > STEP && <IconButton size="xs" icon="chevronUp" label={words.showPrevious(STEP)} tabIndex={-1} onClick={() => onOpen(gap, "up")} />}
        {hidden > 0 && hidden <= STEP && row.known && <IconButton size="xs" icon="unfold" label={words.showAllHidden(hidden)} tabIndex={-1} onClick={() => onOpen(gap, "all")} />}
      </span>
      <span role="gridcell" className="du-developer-hunk-text">
        {hidden > 0 && (row.known
          ? <button type="button" tabIndex={-1} title={words.showAllHidden(hidden)} onClick={() => onOpen(gap, "all")}>{words.hiddenLines(hidden)}</button>
          : onRequestContext
            ? <Button size="xs" variant="ghost" tabIndex={-1} action={onRequestContext}>{words.loadContext(hidden)}</Button>
            : <span>{words.hiddenLines(hidden)}</span>)}
        {hidden === 0 && hunk?.unnumbered && <span aria-hidden="true">⋯</span>}
        {hunk?.heading && <code title={hunk.heading}>{hunk.heading}</code>}
        {row.comments > 0 && <Badge size="sm" icon="chat">{words.commentCount(row.comments)}</Badge>}
      </span>
      {hunk && (onDecide || actions) && (
        <span role="gridcell" className="du-developer-hunk-actions">
          {actions}
          {onDecide && (
            <>
              <Button size="xs" variant="ghost" icon="undo" tabIndex={-1} aria-pressed={decision === "rejected"} onClick={() => onDecide(hunk, "rejected")}>{decision === "rejected" ? words.rejected : words.reject}</Button>
              <Button size="xs" variant="ghost" icon="check" tabIndex={-1} aria-pressed={decision === "accepted"} onClick={() => onDecide(hunk, "accepted")}>{decision === "accepted" ? words.accepted : words.accept}</Button>
            </>
          )}
          <MenuButton label={words.hunkActions} entries={[{ id: "copy", label: words.copyHunk, icon: "copy", onSelect: () => void copy(`${formatHunk(hunk)}\n`) }]} />
        </span>
      )}
    </div>
  );
}

interface DiffLineRowProps {
  id: string;
  index: number;
  rowKey: string;
  split: boolean;
  left?: DiffLine;
  right?: DiffLine;
  leftTokens: readonly Token[];
  rightTokens: readonly Token[];
  leftMarks: readonly Mark[];
  rightMarks: readonly Mark[];
  current?: DiffSide;
  leftPicked: boolean;
  rightPicked: boolean;
  decision?: HunkDecision;
  numbered: boolean;
  commentable: boolean;
  onComment: (index: number, side: DiffSide) => void;
  onGutter: (event: PointerEvent, side: DiffSide) => void;
  measure?: (node: HTMLElement | null) => (() => void) | undefined;
}

const SIGNS = { add: "+", del: "−", context: "" } as const;

const DiffLineRow = memo(function DiffLineRow(props: DiffLineRowProps) {
  const { index, split, left, right, current, leftPicked, rightPicked, numbered, commentable, onComment, onGutter } = props;
  const words = useWords();
  const plus = (side: DiffSide, line: number) => commentable && (
    <button type="button" className="du-developer-add-comment" tabIndex={-1} aria-label={words.commentOn(line)} title={words.commentLine} onClick={() => onComment(index, side)}>
      <Icon name="plus" size="xs" />
    </button>
  );
  const said = (line: DiffLine) => line.kind !== "context"
    && <span className="du-foundation-hidden">{line.kind === "add" ? words.addedLine : words.deletedLine}</span>;
  const ending = (line: DiffLine) => line.noNewline && <span className="du-developer-no-newline" title={words.noNewline}>⊘</span>;
  const row = {
    ref: props.measure, id: props.id, role: "row", className: "du-developer-diff-row", "data-index": index, "data-key": props.rowKey,
    "data-current": current ? true : undefined, "data-decision": props.decision,
  } as const;
  if (!split) {
    const line = left!;
    const side: DiffSide = line.kind === "del" ? "old" : "new";
    return (
      <div {...row} data-kind={line.kind} data-side={side} data-picked={leftPicked || undefined} aria-selected={leftPicked}>
        <span className="du-developer-gutter" role="rowheader" onPointerDown={(event) => { if (!(event.target as HTMLElement).closest("button")) onGutter(event, side); }}>
          {plus(side, (line.newLine ?? line.oldLine)!)}
          <span className="du-developer-number">{numbered && line.oldLine}</span>
          <span className="du-developer-number">{numbered && line.newLine}</span>
        </span>
        <span className="du-developer-sign" aria-hidden="true">{SIGNS[line.kind]}</span>
        <span className="du-developer-cell" role="gridcell">{said(line)}<LineText text={line.text} tokens={props.leftTokens} marks={props.leftMarks} />{ending(line)}</span>
      </div>
    );
  }
  const half = (side: DiffSide, line: DiffLine | undefined, tokens: readonly Token[], marks: readonly Mark[]) => {
    const number = side === "old" ? line?.oldLine : line?.newLine;
    if (!line || number === undefined) return <span className="du-developer-half" data-side={side} data-kind="none" role="gridcell" />;
    return (
      <span className="du-developer-half" data-side={side} data-kind={line.kind} data-picked={(side === "old" ? leftPicked : rightPicked) || undefined} data-current={current === side || undefined}>
        <span className="du-developer-gutter" role="rowheader" onPointerDown={(event) => { if (!(event.target as HTMLElement).closest("button")) onGutter(event, side); }}>
          {plus(side, number)}
          <span className="du-developer-number">{numbered && number}</span>
        </span>
        <span className="du-developer-sign" aria-hidden="true">{SIGNS[line.kind]}</span>
        <span className="du-developer-cell" role="gridcell">{said(line)}<LineText text={line.text} tokens={tokens} marks={marks} />{ending(line)}</span>
      </span>
    );
  };
  return (
    <div {...row} aria-selected={leftPicked || rightPicked}>
      {half("old", left, props.leftTokens, props.leftMarks)}
      {half("new", right, props.rightTokens, props.rightMarks)}
    </div>
  );
});
