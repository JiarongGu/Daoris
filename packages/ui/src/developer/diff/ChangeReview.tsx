/**
 * 审阅一批变更：左边文件清单，右边连着看或一份一份看，评论、取舍、已看过、结论都在一处。
 * 单键快捷键只在本部件里、且不在打字时生效；按 `?` 看全部。
 */
import {
  useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode,
} from "react";
import { Icon } from "../parts/icons.tsx";
import { Button, CopyButton, IconButton } from "../../foundation/button.tsx";
import { announce } from "../../foundation/announce.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import { countChanges, type DiffSide, type FileChange, type Hunk, type HunkDecision } from "../core/diff.ts";
import { formatPatch } from "../core/patch.ts";
import type { ReviewHandlers, ReviewThread } from "../core/review.ts";
import { overviewOf, type DiffMode } from "../core/rows.ts";
import { compileSearch, type Match, type SearchResult } from "../core/search.ts";
import { clamp, type DeveloperSize } from "../core/text.ts";
import { treeOrder } from "../core/tree.ts";
import { typing, useControlled, useLatest, useWidth } from "../hooks/basics.ts";
import { DraftContext, useDraftStore } from "../hooks/drafts.ts";
import { useNearEnd } from "../hooks/follow.ts";
import { CodeSkeleton } from "../parts/controls.tsx";
import { FindBar, selectedText, useFindState } from "../parts/find.tsx";
import { Panel, usePanel } from "../parts/panel.tsx";
import type { LineAction } from "../parts/picked.tsx";
import { Ruler } from "../parts/ruler.tsx";
import { useWords } from "../words.ts";
import { ChangeTree } from "./ChangeTree.tsx";
import { DiffFile, FILE_HEADER, type DiffFileProps } from "./DiffFile.tsx";
import { DiffStat, StatusMark } from "./DiffStat.tsx";
import type { Decisions, DiffFound, DiffViewHandle } from "./DiffView.tsx";
import { ReviewSubmit, type ReviewSubmission } from "./ReviewSubmit.tsx";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/review.css";

export interface ChangeReviewProps extends ReviewHandlersOfFiles {
  files: readonly FileChange[];
  title?: ReactNode;
  /** 标题下面的一句，例如谁的哪次改动。 */
  subtitle?: ReactNode;
  status?: "ready" | "loading" | "failed";
  problem?: string;
  onRetry?: () => void;
  size?: DeveloperSize;
  /** `auto` 在放得下两列时左右对照，放不下时一列。选定了的排法遇到太窄的地方也先排成一列。 */
  mode?: DiffMode | "auto";
  defaultMode?: DiffMode | "auto";
  onModeChange?: (mode: DiffMode) => void;
  wrap?: boolean;
  defaultWrap?: boolean;
  onWrapChange?: (wrap: boolean) => void;
  /** `stream` 连着看，`focus` 一次一份。 */
  layout?: "stream" | "focus";
  defaultLayout?: "stream" | "focus";
  onLayoutChange?: (layout: "stream" | "focus") => void;
  current?: string;
  defaultCurrent?: string;
  onCurrentChange?: (file: string) => void;
  viewed?: ReadonlySet<string>;
  defaultViewed?: ReadonlySet<string>;
  onViewedChange?: (viewed: ReadonlySet<string>) => void;
  threads?: readonly ReviewThread[];
  /** 按 `FileChange.id` 放各块的取舍。 */
  decisions?: Readonly<Record<string, Decisions | undefined>>;
  onDecide?: (file: FileChange, hunk: Hunk, decision: HunkDecision | null) => void;
  /** 给了就有「提交审阅」。 */
  onSubmit?: (review: ReviewSubmission) => unknown;
  /** 只有一份时不再画文件自己的页眉，名字和操作都放在顶栏。外面已经是一块面板时用。 */
  plain?: boolean;
  /** 补丁的原文。给了就照原样复制，不给就从 `files` 写出来。 */
  patch?: string;
  /** 对所选几行做的事。 */
  actions?: readonly LineAction[];
  /** 补丁还没载全，快看到末尾时会接着要。 */
  partial?: { busy?: boolean; onMore?: () => void };
  /** `line` 是正看着的那一行，补丁没写行号时没有。 */
  onOpenFile?: (file: FileChange, line?: number) => void;
  onRequestContext?: (file: FileChange) => void | Promise<unknown>;
  /** 单份文件的额外内容与状态。 */
  fileProps?: (file: FileChange) => Pick<DiffFileProps, "status" | "problem" | "onRetry" | "extras" | "menu" | "hunkActions"> | undefined;
  /** 工具栏右侧自己的按钮。 */
  extras?: ReactNode;
  className?: string;
  style?: CSSProperties;
}

/** 与单份文件时一样，只是新评论多带上文件。 */
export interface ReviewHandlersOfFiles extends Omit<ReviewHandlers, "onComment"> {
  onComment?: (file: FileChange, ...rest: Parameters<NonNullable<ReviewHandlers["onComment"]>>) => ReturnType<NonNullable<ReviewHandlers["onComment"]>>;
}

/** 比这还窄时清单盖在内容上，和 review.css 里的一致。 */
const NARROW = 720;
/** 这么宽才自己排成左右两列；比 `TIGHT` 还窄，两列都读不成。 */
const ROOMY = 880;
const TIGHT = 560;
/** 不到这么多行，一眼看得完，不用标尺。 */
const RULED = 30;

interface Place extends Match { file: string; side: DiffSide }

const NO_THREADS: readonly ReviewThread[] = [];
const NONE: ReadonlySet<string> = new Set();

export function ChangeReview(props: ChangeReviewProps) {
  const {
    files, title, subtitle, status = "ready", problem, onRetry, size = "medium", threads = NO_THREADS, decisions, onDecide, onSubmit,
    plain, patch, actions, partial, onOpenFile, onRequestContext, fileProps, extras, className, style,
    onComment, onReply, onResolve, onEdit, onDelete, onResend, onApplySuggestion, drafts,
  } = props;
  const words = useWords();
  const store = useDraftStore();
  const [chosen, setMode] = useControlled<DiffMode | "auto">(props.mode, props.defaultMode ?? "unified", (next) => { if (next !== "auto") props.onModeChange?.(next); });
  const [wrap, setWrap] = useControlled(props.wrap, props.defaultWrap ?? false, props.onWrapChange);
  const [layout, setLayout] = useControlled(props.layout, props.defaultLayout ?? "stream", props.onLayoutChange);
  const [viewed, setViewed] = useControlled(props.viewed, props.defaultViewed ?? NONE, props.onViewedChange);
  const ordered = useMemo(() => treeOrder(files), [files]);
  const [wantedFile, setCurrent] = useControlled(props.current, props.defaultCurrent ?? "", props.onCurrentChange);
  const current = ordered.some((file) => file.id === wantedFile) ? wantedFile : ordered[0]?.id ?? "";
  const [folds, setFolds] = useState<Readonly<Record<string, boolean | undefined>>>({});
  const [side, setSide] = useState(272);
  const [scroller, setScroller] = useState<HTMLDivElement | null>(null);
  const [root, setRoot] = useState<HTMLElement | null>(null);
  // 只有一份就不用挑。窄的时候清单盖在内容上，要看才打开，挑好一份就收起。
  const [wanted, setListing] = useState<boolean>();
  const width = useWidth(root), narrow = width > 0 && width <= NARROW, many = files.length > 1, single = plain && !many ? files[0] : undefined, tight = width > 0 && width < TIGHT, listing = many && (wanted ?? !narrow);
  const mode: DiffMode = tight ? "unified" : chosen === "auto" ? (width >= ROOMY ? "split" : "unified") : chosen;
  const pick = (file: string) => {
    if (narrow) { setListing(undefined); root?.querySelector<HTMLElement>("[data-lister]")?.focus(); }
    goFile(file);
  };
  const [active, setActive] = useState<string | null>(null);
  const find = useFindState();
  const submit = usePanel();
  const help = usePanel();

  const handles = useRef(new Map<string, DiffViewHandle>());
  const arrive = useRef<((handle: DiffViewHandle) => void) | null>(null);
  /** 刚从清单点过来：在人自己滚动之前，不让滚动位置改写「当前文件」。 */
  const pinned = useRef(false);
  const latest = useLatest({ ordered, current, layout, folds, viewed });

  const collapsed = (file: string) => folds[file] ?? (layout === "stream" && viewed.has(file));
  const node = useCallback((file: string) => scroller?.querySelector<HTMLElement>(`[data-file="${CSS.escape(file)}"]`), [scroller]);

  const goFile = useCallback((file: string, then?: (handle: DiffViewHandle) => void) => {
    pinned.current = true;
    arrive.current = null;
    setCurrent(file);
    const handle = then && handles.current.get(file);
    if (then) setFolds((before) => ({ ...before, [file]: false }));
    if (then && handle) { then(handle); return; }
    // 没有可比内容的文件等不到 `then`，先把卡片带到眼前总没错。
    if (then) arrive.current = then;
    node(file)?.scrollIntoView({ block: "start" });
  }, [node, setCurrent]);

  // 一份一份看时，换了文件就从头看起。
  useEffect(() => {
    if (layout === "focus" && scroller && !arrive.current) scroller.scrollTop = 0;
  }, [current, layout, scroller]);

  // 刚展开或刚换过来的文件，等它画好了再走到要去的那一行。
  useEffect(() => {
    if (!arrive.current) return;
    const handle = handles.current.get(current);
    if (!handle) return;
    const then = arrive.current;
    arrive.current = null;
    requestAnimationFrame(() => then(handle));
  });

  useEffect(() => {
    if (!scroller || layout !== "stream") return;
    let frame = 0;
    const settle = () => {
      frame = 0;
      if (pinned.current) return;
      const top = scroller.getBoundingClientRect().top + FILE_HEADER;
      let found: string | undefined;
      for (const item of scroller.querySelectorAll<HTMLElement>("[data-file]")) {
        if (item.getBoundingClientRect().top > top && found) break;
        found = item.dataset.file;
      }
      if (found) setCurrent(found);
    };
    const scroll = () => { frame ||= requestAnimationFrame(settle); };
    const free = () => { pinned.current = false; };
    scroller.addEventListener("scroll", scroll, { passive: true });
    for (const name of ["wheel", "pointerdown", "keydown"]) scroller.addEventListener(name, free, { passive: true });
    return () => {
      cancelAnimationFrame(frame);
      scroller.removeEventListener("scroll", scroll);
      for (const name of ["wheel", "pointerdown", "keydown"]) scroller.removeEventListener(name, free);
    };
  }, [scroller, layout, setCurrent]);

  const view = (changed: readonly FileChange[], on: boolean) => {
    const next = new Set(viewed);
    for (const file of changed) if (on) next.add(file.id); else next.delete(file.id);
    setViewed(next);
    setFolds((before) => {
      const rest = { ...before };
      for (const file of changed) delete rest[file.id];
      return rest;
    });
    // 收起后这张卡片可能整个跑到上面去了，把它带回眼前。
    if (changed.length === 1 && layout === "stream") requestAnimationFrame(() => node(changed[0].id)?.scrollIntoView({ block: "nearest" }));
  };
  const stepFile = (way: 1 | -1) => {
    const at = ordered.findIndex((file) => file.id === current) + way;
    if (!ordered[at]) { announce(way > 0 ? words.lastFile : words.firstFile); return; }
    const { id } = ordered[at];
    goFile(id);
    requestAnimationFrame(() => requestAnimationFrame(() => handles.current.get(id)?.focus()));
  };
  const [visited, visit] = useState<{ file: string; at: number } | null>(null);
  const edge = (from: string, way: 1 | -1, by: "line" | "change") => {
    const { ordered: all, folds: map, viewed: seen, layout: now } = latest.current;
    // 收起的和没有可比内容的跳过去。
    const readable = (file: FileChange) => file.hunks.length > 0 && !(map[file.id] ?? (now === "stream" && seen.has(file.id)));
    const start = all.findIndex((file) => file.id === from);
    const ahead = way > 0 ? all.slice(start + 1) : all.slice(0, start).reverse();
    // 逐处看改动，走到头就绕回另一头；按住方向键逐行走，停在尽头。
    const round = by === "line" ? [] : way > 0 ? all.slice(0, start + 1) : all.slice(start).reverse();
    const next = ahead.find(readable);
    const file = next ?? round.find(readable);
    if (!file) { announce(way > 0 ? words.lastChange : words.firstChange); return; }
    if (!next) announce(way > 0 ? words.backToFirst : words.backToLast);
    goFile(file.id, (handle) => { handle.revealChange(way > 0 ? "first" : "last"); });
    visit({ file: file.id, at: way > 0 ? 0 : countChanges(file) - 1 });
  };
  const stepChange = (way: 1 | -1) => {
    const at = handles.current.get(current)?.step(way) ?? -1;
    if (at < 0) edge(current, way, "change");
    else visit({ file: current, at });
  };
  const changes = useMemo(() => {
    let before = 0;
    const from = new Map(ordered.map((file) => { const at = before; before += countChanges(file); return [file.id, at]; }));
    return { from, count: before };
  }, [ordered]);
  const nth = visited && changes.from.has(visited.file) ? changes.from.get(visited.file)! + visited.at + 1 : 0;

  /* ---------- 评论 ---------- */

  const byFile = useMemo(() => {
    const map = new Map<string, ReviewThread[]>();
    for (const thread of threads) {
      const key = thread.file ?? files[0]?.id ?? "";
      const list = map.get(key);
      if (list) list.push(thread);
      else map.set(key, [thread]);
    }
    return map;
  }, [threads, files]);
  const open = useMemo(() => ordered.flatMap((file) =>
    (byFile.get(file.id) ?? []).filter((thread) => !thread.resolved).sort((a, b) => a.anchor.line - b.anchor.line)
      .map((thread) => ({ thread, file: file.id }))), [ordered, byFile]);
  const counts = useMemo(() => Object.fromEntries([...byFile].map(([file, list]) => [
    file, list.reduce((sum, thread) => sum + (thread.resolved ? 0 : thread.comments.length), 0),
  ])), [byFile]);
  const pending = threads.reduce((sum, thread) => sum + thread.comments.filter((comment) => comment.state === "draft").length, 0);
  const at = open.findIndex((item) => item.thread.id === active);
  const stepThread = (way: 1 | -1) => {
    if (!open.length) return;
    const next = open[((at < 0 && way < 0 ? 0 : at) + way + open.length) % open.length];
    setActive(next.thread.id);
    goFile(next.file, (handle) => {
      handle.reveal(next.thread.anchor);
      // 评论在那一行下面，可能还在画面外；位置已失效的评论则列在文件末尾。
      window.setTimeout(() => root?.querySelector(`[data-thread="${CSS.escape(next.thread.id)}"]`)?.scrollIntoView({ block: "nearest" }), 80);
    });
  };

  /* ---------- 查找 ---------- */

  const places = useMemo<Omit<SearchResult, "matches"> & { matches: readonly Place[] }>(() => {
    const matches: Place[] = [];
    const none = { matches, byLine: new Map(), capped: false };
    if (!find.open) return none;
    const { pattern, problem: wrong } = compileSearch(find.settled);
    if (!pattern) return { ...none, problem: wrong };
    for (const file of ordered) for (const hunk of file.hunks) for (const line of hunk.lines) {
      for (const match of line.text.matchAll(pattern)) {
        if (!match[0]) continue;
        const old = line.kind === "del";
        matches.push({ file: file.id, side: old ? "old" : "new", line: (old ? line.oldLine : line.newLine)!, from: match.index, to: match.index + match[0].length });
        if (matches.length >= 5000) return { ...none, capped: true };
      }
    }
    return none;
  }, [ordered, find.open, find.settled]);
  const place: Place | undefined = find.open ? places.matches[find.at] : undefined;
  const goPlace = (index: number) => {
    find.setAt(index);
    const target = places.matches[index];
    if (target) goFile(target.file, (handle) => handle.reveal({ side: target.side, line: target.line }));
  };
  const stepPlace = (way: 1 | -1) => {
    const count = places.matches.length;
    if (count) goPlace((Math.max(find.at, way > 0 ? -1 : 0) + way + count) % count);
  };
  const seek = useLatest(goPlace);
  useEffect(() => {
    if (!find.open) return;
    const order = latest.current.ordered.findIndex((file) => file.id === latest.current.current);
    const first = places.matches.findIndex((item) => latest.current.ordered.findIndex((file) => file.id === item.file) >= order);
    seek.current(first < 0 && places.matches.length ? 0 : first);
    // 只在换了要找的词时跳。
  }, [find.open, find.settled]);
  const closeFind = () => { find.hide(); handles.current.get(current)?.focus(); };

  /* ---------- 键盘 ---------- */

  const press = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    const mod = event.ctrlKey || event.metaKey;
    if (mod && event.key.toLowerCase() === "f" && !event.shiftKey && !event.altKey) find.show(selectedText(root));
    else if (event.key === "F3") stepPlace(event.shiftKey ? -1 : 1);
    else if (event.key === "F7") stepChange(event.shiftKey ? -1 : 1);
    else if (event.altKey && !mod && event.code === "KeyZ") setWrap(!wrap);
    else if (mod || event.altKey || typing(event.target)) return;
    else if (event.key === "]") stepFile(1);
    else if (event.key === "[") stepFile(-1);
    else if (event.key === ".") stepThread(1);
    else if (event.key === ",") stepThread(-1);
    else if (event.key === "u") setMode(mode === "unified" ? "split" : "unified");
    else if (event.key === "w") setWrap(!wrap);
    else if (event.key === "v") { const file = ordered.find((item) => item.id === current); if (file) view([file], !viewed.has(current)); }
    else if (event.key === "/" && many) { setListing(true); requestAnimationFrame(() => root?.querySelector<HTMLElement>(".du-developer-review-list input")?.focus()); }
    else if (event.key === "?") { const button = root?.querySelector<HTMLElement>("[data-help]"); if (button) help.toggle(button); }
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  const resize = (event: PointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) return;
    const from = event.clientX - side;
    const target = event.currentTarget;
    target.setPointerCapture(event.pointerId);
    const move = (next: globalThis.PointerEvent) => setSide(clamp(next.clientX - from, 180, 480));
    const end = () => { target.removeEventListener("pointermove", move); target.removeEventListener("lostpointercapture", end); };
    target.addEventListener("pointermove", move);
    target.addEventListener("lostpointercapture", end);
  };

  /* ---------- 画 ---------- */

  const total = useMemo(() => files.reduce((sum, file) => ({ additions: sum.additions + file.additions, deletions: sum.deletions + file.deletions }), { additions: 0, deletions: 0 }), [files]);
  const seen = files.filter((file) => viewed.has(file.id)).length;
  const shown = layout === "focus" ? ordered.filter((file) => file.id === current) : ordered;
  const ready = status === "ready" && files.length > 0;
  useNearEnd(scroller, ready && !partial?.busy && shown.at(-1) === ordered.at(-1) ? partial?.onMore : undefined);
  const overview = useMemo(
    () => overviewOf(layout === "focus" ? ordered.filter((file) => file.id === current) : ordered.filter((file) => !(folds[file.id] ?? viewed.has(file.id))), mode),
    [ordered, layout, layout === "focus" && current, folds, viewed, mode],
  );
  const goRow = (row: number) => {
    const place = overview.placeAt(row);
    if (place) goFile(place.file, (handle) => handle.reveal(place));
  };
  const placed = (file: FileChange) => onOpenFile?.(file, handles.current.get(file.id)?.place());
  const shortcuts: [string, string][] = [
    ["n", words.nextChange], ["p", words.previousChange], ["]", words.nextFile], ["[", words.previousFile], [".", words.nextComment], [",", words.previousComment],
    ["c", words.commentLine], ...(onDecide ? [["a", words.accept], ["x", words.reject]] as [string, string][] : []), ["v", words.markViewed], ["u", words.toggleMode],
    ["w", words.wrap], ...(many ? [["/", words.filterFiles]] as [string, string][] : []), ["mod+f", words.findInChanges],
  ];

  return (
    <DraftContext value={store}>
      <section ref={setRoot} className={cx("du-developer-frame", "du-developer-review", className)} data-plain={plain || undefined} style={style} aria-label={words.review} onKeyDown={press}>
        <header className="du-developer-toolbar du-developer-review-bar">
          {many && <IconButton size="sm" data-lister="" icon="panelLeft" label={words.changedFiles} pressed={listing} onClick={() => setListing(!listing)} />}
          <div className="du-developer-review-title">
            {title ? <strong>{title}</strong> : single && <strong title={single.path}>{single.path}</strong>}
            <span className="du-developer-meta">
              {subtitle}{subtitle && ready && " · "}
              {ready && <>{single ? single.status !== "modified" && <StatusMark status={single.status} /> : words.fileCount(files.length)} <DiffStat {...total} /></>}
            </span>
          </div>
          {ready && many && (
            <span className="du-developer-progress" title={words.viewedOf(seen, files.length)}>
              <span role="progressbar" aria-label={words.viewedOf(seen, files.length)} aria-valuemin={0} aria-valuemax={files.length} aria-valuenow={seen}><i style={{ width: `${(seen / files.length) * 100}%` }} /></span>
              {words.viewedOf(seen, files.length)}
            </span>
          )}
          <div className="du-developer-tools">
            {ready && changes.count > 0 && (
              <span className="du-developer-stepper">
                <IconButton size="sm" icon="arrowUp" label={words.previousChange} shortcut="shift+F7" onClick={() => stepChange(-1)} />
                <span role="status">{nth ? `${nth} / ` : ""}{changes.count}{partial?.onMore ? "+" : ""}</span>
                <IconButton size="sm" icon="arrowDown" label={words.nextChange} shortcut="F7" onClick={() => stepChange(1)} />
              </span>
            )}
            {open.length > 0 && (
              <span className="du-developer-stepper">
                <IconButton size="sm" icon="chevronUp" label={words.previousComment} shortcut="," onClick={() => stepThread(-1)} />
                <button type="button" onClick={() => stepThread(1)}>{at < 0 ? words.openComments(open.length) : words.commentAt(at + 1, open.length)}</button>
                <IconButton size="sm" icon="chevronDown" label={words.nextComment} shortcut="." onClick={() => stepThread(1)} />
              </span>
            )}
            {!tight && <Segments size="sm"
              iconOnly label={words.diffMode} value={mode} onChange={setMode}
              options={[{ value: "unified", label: words.unified, icon: <Icon name="unified" size="sm" /> }, { value: "split", label: words.split, icon: "columns" }]}
            />}
            <IconButton size="sm" icon="search" label={words.findInChanges} shortcut="mod+f" pressed={find.open} disabled={!ready} onClick={() => find.open ? closeFind() : find.show()} />
            <MenuButton
              label={words.viewOptions}
              entries={[
                { id: "wrap", label: words.wrap, shortcut: "w", checked: wrap, onSelect: () => setWrap(!wrap) },
                { id: "focus", label: words.oneAtATime, checked: layout === "focus", onSelect: () => setLayout(layout === "focus" ? "stream" : "focus") },
                { type: "separator" },
                { id: "expand", label: words.expandAll, icon: "unfold", disabled: layout === "focus", onSelect: () => setFolds(Object.fromEntries(files.map((file) => [file.id, false]))) },
                { id: "collapse", label: words.collapseAll, icon: "fold", disabled: layout === "focus", onSelect: () => setFolds(Object.fromEntries(files.map((file) => [file.id, true]))) },
              ]}
            />
            <IconButton size="sm" data-help="" icon="keyboard" label={words.shortcuts} shortcut="?" aria-haspopup="dialog" aria-expanded={!!help.anchor} onClick={(event) => help.toggle(event.currentTarget)} />
            {single && ready && onOpenFile && single.status !== "deleted" && <IconButton size="sm" icon="external" label={words.openFile} onClick={() => placed(single)} />}
            {plain && ready && <CopyButton value={() => patch ?? files.map((file) => formatPatch(file)).join("")} label={words.copyPatch} />}
            {extras}
            {onSubmit && (
              <Button size="sm" variant="solid" disabled={!ready} aria-haspopup="dialog" aria-expanded={!!submit.anchor} onClick={(event) => submit.toggle(event.currentTarget)}>
                {pending ? words.submitWith(pending) : words.submitReview}
              </Button>
            )}
          </div>
        </header>
        {find.open && <FindBar find={find} result={places} onStep={stepPlace} onClose={closeFind} placeholder={words.findInChanges} />}
        {status === "loading" ? <CodeSkeleton rows={14} className="du-developer-review-wait" />
          : status === "failed" ? <Empty icon="failure" tone="danger" title={words.reviewFailed} actions={onRetry && <Button size="sm" icon="refresh" onClick={onRetry}>{words.retry}</Button>} description={problem} />
            : !files.length ? <Empty icon="success" title={words.noChanges} />
              : (
                <div className="du-developer-review-body" data-listing={listing || undefined} style={{ "--du-developer-side": `${side}px` } as CSSProperties}>
                  {listing && (
                    <>
                      <aside className="du-developer-review-list">
                        <ChangeTree files={ordered} current={current} comments={counts} viewed={viewed} onViewedChange={view} onSelect={(file) => pick(file.id)} />
                      </aside>
                      <div
                        className="du-developer-splitter" role="separator" aria-orientation="vertical" aria-label={words.resizeList} tabIndex={0}
                        aria-valuemin={180} aria-valuemax={480} aria-valuenow={side} onPointerDown={resize} onDoubleClick={() => setSide(272)}
                        onKeyDown={(event) => {
                          if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
                          event.preventDefault();
                          setSide((before) => clamp(before + (event.key === "ArrowRight" ? 16 : -16), 180, 480));
                        }}
                      />
                    </>
                  )}
                  <div ref={setScroller} className="du-developer-review-files" data-layout={layout}>
                    {shown.map((file) => (
                      <DiffFile
                        key={file.id} file={file} bare={!!single} heavyAfter={single && Infinity} actions={actions} scroller={scroller} mode={mode} wrap={wrap} size={size} threads={byFile.get(file.id)} activeThread={active ?? undefined}
                        current={file.id === current} collapsed={collapsed(file.id)} onCollapsedChange={(next) => setFolds((before) => ({ ...before, [file.id]: next }))}
                        viewed={viewed.has(file.id)} onViewedChange={(on) => view([file], on)}
                        decisions={decisions?.[file.id]} onDecide={onDecide && ((hunk, decision) => onDecide(file, hunk, decision))}
                        onComment={onComment && ((anchor, body, options) => onComment(file, anchor, body, options))}
                        onReply={onReply} onResolve={onResolve} onEdit={onEdit} onDelete={onDelete} onResend={onResend} onApplySuggestion={onApplySuggestion} drafts={drafts}
                        onRequestContext={onRequestContext && (() => onRequestContext(file))} onOpenFile={onOpenFile && (() => placed(file))}
                        query={find.open ? find.settled : undefined} found={foundIn(place, file.id)} onEdge={(way, by) => edge(file.id, way, by)}
                        ref={(handle) => { if (handle) handles.current.set(file.id, handle); else handles.current.delete(file.id); }}
                        {...fileProps?.(file)}
                      />
                    ))}
                    {partial?.busy && <p className="du-developer-review-more" role="status">{words.loading}</p>}
                    {layout === "focus" && many && (
                      <nav className="du-developer-review-turn" aria-label={words.changedFiles}>
                        <Button size="sm" variant="ghost" icon="chevronLeft" disabled={ordered[0]?.id === current} onClick={() => stepFile(-1)}>{words.previousFile}</Button>
                        <span>{ordered.findIndex((file) => file.id === current) + 1} / {ordered.length}</span>
                        <Button size="sm" variant="ghost" trailing="chevronRight" disabled={ordered[ordered.length - 1]?.id === current} onClick={() => stepFile(1)}>{words.nextFile}</Button>
                      </nav>
                    )}
                  </div>
                  {overview.count >= RULED && <Ruler count={overview.count} marks={overview.marks} onJump={goRow} />}
                </div>
              )}
        {submit.anchor && onSubmit && (
          <Panel anchor={submit.anchor} label={words.submitReview} onClose={submit.close}>
            <ReviewSubmit onSubmit={onSubmit} onDone={submit.close} drafts={pending} unviewed={files.length - seen} open={open.length} />
          </Panel>
        )}
        {help.anchor && (
          <Panel anchor={help.anchor} label={words.shortcuts} onClose={help.close}>
            <dl className="du-developer-shortcuts">{shortcuts.map(([keys, said]) => <div key={keys}><dt>{said}</dt><dd><Shortcut keys={keys} /></dd></div>)}</dl>
          </Panel>
        )}
      </section>
    </DraftContext>
  );
}

function foundIn(place: Place | undefined, file: string): DiffFound | undefined {
  return place && place.file === file ? { side: place.side, line: place.line, from: place.from } : undefined;
}
