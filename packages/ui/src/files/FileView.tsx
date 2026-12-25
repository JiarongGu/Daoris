import { listening, MenuAt } from "../navigation/overlay/Menu.tsx";
import type { MenuAtProps } from "../navigation/overlay/Menu.tsx";
import { memo, useEffect, useId, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { CSSProperties, ClipboardEvent, DragEvent, FocusEvent, KeyboardEvent, MouseEvent, PointerEvent as ReactPointerEvent, ReactNode, Ref } from "react";
import { VisuallyHidden } from "../foundation/text.tsx";
import { Empty, ErrorState } from "../foundation/empty.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import "./base.css";
import "./view.css";
import { ProgressBar } from "../foundation/loading.tsx";
import { extent, fitColumns, resolveColumns, StatusMark } from "./columns.tsx";
import type { FileColumn, FileColumnId } from "./columns.tsx";
import { beginFileDrag, isOutsideDrag, readFileDrag, readOutsideFiles, setFileDragImage, useFileDrag, wantsCopy } from "./drag.ts";
import type { FileDrag } from "./drag.ts";
import { describeKind, formatWhen, groupEntries, kindOf, sortEntries } from "./format.ts";
import { FileGlyph, FileName, FileThumb } from "./glyph.tsx";
import { commandKey, composing, cx, findByPrefix, useAnnouncer, useControlled, useEvent, useNow, useTypeahead, useWidth } from "./hooks.ts";
import { NameField } from "./NameField.tsx";
import { after, moveIds, sameOrder } from "./reorder.ts";
import { useFileSelection } from "./selection.ts";
import type { FileSelectionMode } from "./selection.ts";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { CheckMark } from "../foundation/check.tsx";
import type { FileEntry, FileGrouping, FileLayout, FileMoveEvent, FileReorderEvent, FileSort, FileTileSize, FileTime, OutsideFiles } from "./types.ts";

export interface FileViewHandle {
  focus: () => void;
  /** 滚到这一项，选中它并把焦点放上去。 */
  reveal: (id: string) => void;
  rename: (id: string) => void;
  selectAll: () => void;
}

export interface FileViewProps {
  entries: readonly FileEntry[];
  /** 读屏听到的名字，通常是文件夹名。 */
  label: string;
  layout?: FileLayout;
  /** 缩略图大小，只在 grid 里起作用。 */
  size?: FileTileSize;
  /** 缩略图裁满还是完整放下。 */
  fit?: "cover" | "contain";

  sort?: FileSort;
  onSortChange?: (sort: FileSort) => void;
  /** 传进来时已经排好，只用 sort 画表头。 */
  presorted?: boolean;
  groupBy?: FileGrouping;

  /** 明细的列。放不下时自动藏掉次要的。 */
  columns?: readonly (FileColumnId | FileColumn)[];
  columnWidths?: Readonly<Record<string, number>>;
  onColumnWidthsChange?: (widths: Readonly<Record<string, number>>) => void;
  /** 在表头上点右键能选的列。 */
  columnChoices?: readonly (FileColumnId | FileColumn)[];
  onColumnsChange?: (ids: readonly string[]) => void;

  selectionMode?: FileSelectionMode;
  selectedIds?: readonly string[];
  defaultSelectedIds?: readonly string[];
  onSelectionChange?: (ids: readonly string[]) => void;

  /** 双击或回车。alternate 表示按着 Ctrl 或用中键。 */
  onOpen?: (entries: readonly FileEntry[], how: { alternate: boolean }) => void;
  /** 空格键快速看一眼。不写时空格用来勾选。 */
  onPreview?: (entry: FileEntry) => void;
  onFavorite?: (entry: FileEntry, favorite: boolean) => void;

  renamingId?: string | null;
  onRenamingChange?: (id: string | null) => void;
  onRename?: (entry: FileEntry, name: string) => void;
  validateName?: (name: string, entry: FileEntry) => string | null;
  /** Delete 键。permanent 表示按着 Shift。 */
  onDelete?: (entries: readonly FileEntry[], how: { permanent: boolean }) => void;
  onClipboard?: (event: { action: "copy" | "cut" | "paste"; ids: readonly string[]; entries: readonly FileEntry[] }) => void;
  /** 剪切后还没粘贴的，画淡一些。 */
  cutIds?: readonly string[];

  /** 右键菜单。targets 为空时是点在空白处。 */
  menu?: (targets: readonly FileEntry[]) => MenuEntryList;
  onAction?: (action: string, targets: readonly FileEntry[]) => void;

  /** 拖进文件夹。写了才能拖。 */
  onMove?: (event: FileMoveEvent) => void;
  /** 拖动排序。只在 sort.key 为 manual 或没有 sort 时起作用。 */
  onReorder?: (event: FileReorderEvent) => void;
  /** 返回 false 或一句原因，表示不能放。 */
  canDrop?: (drag: FileDrag, targetId: string | null) => boolean | string;
  /** 从系统里拖进来或粘贴进来。 */
  onReceive?: (files: OutsideFiles, targetId: string | null) => void;
  /** 拖着文件在文件夹上停了一会儿。 */
  onHoverOpen?: (folder: FileEntry) => void;

  /** 标出匹配的字，也决定空着时怎么说。 */
  query?: string;
  onClearQuery?: () => void;

  loading?: boolean;
  error?: string | null;
  onRetry?: () => void;
  empty?: ReactNode;
  hasMore?: boolean;
  onLoadMore?: () => void;

  /** 固定的“现在”，用于截图和测试。 */
  now?: FileTime;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<FileViewHandle>;
}

type Place = "into" | "before" | "after";

interface Drop {
  /** null 表示当前这一层。 */
  id: string | null;
  place: Place;
  copy: boolean;
  outside: boolean;
  /** 不能放的原因。 */
  refusal: string | null;
}

const defaultColumns: readonly FileColumnId[] = ["name", "modified", "size", "kind"];
const glyphSizes: Record<FileTileSize, number> = { sm: 44, md: 60, lg: 84 };

const entryOf = (target: EventTarget | null) => (target instanceof Element ? target.closest<HTMLElement>("[data-entry]") : null);
const partOf = (target: EventTarget | null) => (target instanceof Element ? target.closest<HTMLElement>("[data-part]") : null);

/* ---------- 一项 ---------- */

interface RowProps {
  entry: FileEntry;
  layout: FileLayout;
  size: FileTileSize;
  fit: "cover" | "contain";
  columns: readonly FileColumn[];
  query: string;
  now: FileTime;
  selectable: boolean;
  checkable: boolean;
  selected: boolean;
  current: boolean;
  cut: boolean;
  movable: boolean;
  hasMenu: boolean;
  canFavorite: boolean;
  drop: Place | null;
  /** 正在改名时，同层其他的名字。 */
  renaming: readonly string[] | null;
  validateName: (name: string, entry: FileEntry) => string | null | undefined;
  onRenamed: (entry: FileEntry, name: string) => void;
  onRenameCancelled: () => void;
  checksName: boolean;
}

/* 事件都在外层统一接，这里只画。所以几千项里改一项，只重画那一项。 */
const Row = memo(function Row(props: RowProps) {
  const { entry, layout, columns, query, selected, drop, renaming } = props;
  const kind = kindOf(entry);
  const name =
    renaming !== null ? (
      <NameField
        value={entry.name}
        taken={renaming}
        folder={kind === "folder"}
        label={`给“${entry.name}”改名`}
        validate={props.checksName ? (text) => props.validateName(text, entry) ?? null : undefined}
        onCommit={(text) => props.onRenamed(entry, text)}
        onCancel={props.onRenameCancelled}
      />
    ) : null;

  const marks = (
    <>
      {entry.locked && (
        <span className="du-files-status" title={entry.lockedReason ?? "已锁住"}>
          <Icon name="lock" size="sm" />
          <span className="du-foundation-hidden">{entry.lockedReason ?? "已锁住"}</span>
        </span>
      )}
      {entry.status && entry.status !== "synced" && !(layout === "details" && columns.some((column) => column.id === "status")) && <StatusMark entry={entry} />}
    </>
  );
  const star = (props.canFavorite || entry.favorite) && (
    <span className="du-files-star" data-part={props.canFavorite ? "favorite" : undefined} data-on={entry.favorite || undefined} title={props.canFavorite ? (entry.favorite ? "取消收藏" : "收藏") : "已收藏"}>
      <Icon name="star" size="sm" />
      {entry.favorite && <span className="du-foundation-hidden">已收藏</span>}
    </span>
  );
  const check = props.checkable && (
    <span className="du-files-row-check" data-part="check">
      <CheckMark checked={selected} />
    </span>
  );
  const more = props.hasMenu && (
    <span className="du-files-row-more" data-part="more" title="更多操作" aria-hidden="true">
      <Icon name="more" />
    </span>
  );

  return (
    <div
      role="row"
      data-entry={entry.id}
      data-kind={kind}
      data-selected={selected || undefined}
      data-cut={props.cut || undefined}
      data-drop={drop ?? undefined}
      data-renaming={renaming !== null || undefined}
      data-missing={entry.status === "missing" || undefined}
      aria-selected={props.selectable ? selected : undefined}
      tabIndex={props.current ? 0 : -1}
      draggable={props.movable && renaming === null}
      className={cx("du-files-row", `du-files-row-${layout}`)}
    >
      {layout === "details" ? (
        columns.map((column) =>
          column.id === "name" ? (
            <div key="name" role="gridcell" className="du-files-cell du-files-cell-name" data-part="name">
              {check}
              {entry.thumbnail || entry.cover ? <FileThumb entry={entry} glyphSize={20} className="du-files-row-thumb" /> : <FileGlyph kind={kind} size={20} hue={entry.hue} open={drop === "into"} />}
              {name ?? <FileName name={entry.name} query={query} />}
              <span className="du-files-row-marks">
                {marks}
                {star}
              </span>
              {more}
            </div>
          ) : (
            <div key={column.id} role="gridcell" className="du-files-cell" data-align={column.align}>
              {column.render(entry, { now: props.now })}
            </div>
          ),
        )
      ) : layout === "list" ? (
        <div role="gridcell" className="du-files-cell du-files-cell-name">
          {check}
          <FileGlyph kind={kind} size={18} hue={entry.hue} open={drop === "into"} />
          {name ?? <FileName name={entry.name} query={query} />}
          <span className="du-files-row-marks">
            {marks}
            {star}
          </span>
        </div>
      ) : (
        <div role="gridcell" className="du-files-tile">
          <FileThumb entry={entry} glyphSize={glyphSizes[props.size]} fit={props.fit} open={drop === "into"} className="du-files-tile-thumb" />
          <span className="du-files-tile-top">
            {check}
            {star}
            {more}
          </span>
          <span className="du-files-tile-text">
            {name ?? <FileName name={entry.name} query={query} lines={props.size === "sm" ? 1 : 2} />}
            {props.size !== "sm" && (
              <span className="du-files-tile-meta">
                {marks}
                <span title={describeKind(entry)}>
                  {extent(entry)}
                  {props.size === "lg" && entry.modifiedAt !== undefined && ` · ${formatWhen(entry.modifiedAt, props.now)}`}
                </span>
              </span>
            )}
          </span>
        </div>
      )}
    </div>
  );
});

/* ---------- 上下左右 ---------- */

/** 按画面上的位置找上一行或下一行里横向最近的一项。page 是跨多远，0 为一行。 */
function vertical(items: readonly HTMLElement[], from: HTMLElement, down: boolean, page: number): HTMLElement | null {
  const top = from.offsetTop;
  const middle = from.offsetLeft + from.offsetWidth / 2;
  const ahead = items.filter((item) => (down ? item.offsetTop > top + 2 : item.offsetTop < top - 2));
  if (ahead.length === 0) return null;
  const tops = ahead.map((item) => item.offsetTop);
  const near = down ? Math.min(...tops) : Math.max(...tops);
  let row = near;
  if (page > 0) {
    const reach = tops.filter((value) => Math.abs(value - top) <= page);
    if (reach.length > 0) row = down ? Math.max(...reach) : Math.min(...reach);
  }
  let best: HTMLElement | null = null;
  let distance = Infinity;
  for (const item of ahead) {
    if (Math.abs(item.offsetTop - row) > 2) continue;
    const away = Math.abs(item.offsetLeft + item.offsetWidth / 2 - middle);
    if (away < distance) {
      best = item;
      distance = away;
    }
  }
  return best;
}

/* ---------- 整个文件格 ---------- */

/** 文件格与明细。选择、键盘、框选、改名、拖放都按桌面习惯；所有结果只以事件送出。 */
export function FileView(props: FileViewProps) {
  const {
    entries, label, layout = "grid", size = "md", fit = "cover", sort, onSortChange, presorted, groupBy = "none",
    columns = defaultColumns, columnChoices, onColumnsChange, selectionMode = "multiple", onOpen, onPreview, onFavorite,
    onRename, onDelete, onClipboard, cutIds, menu, onAction, onMove, onReorder, canDrop, onReceive, onHoverOpen,
    query = "", onClearQuery, loading, error, onRetry, empty, hasMore, onLoadMore, className, style,
  } = props;

  const id = useId();
  const scroller = useRef<HTMLDivElement>(null);
  const band = useRef<HTMLDivElement>(null);
  const now = useNow(props.now);
  const drag = useFileDrag();
  const [popup, setPopup] = useState<Pick<MenuAtProps, "at" | "label" | "entries">>();
  const typed = useTypeahead();
  const [spoken, say] = useAnnouncer();
  const width = useWidth(scroller);

  const [folded, setFolded] = useState<ReadonlySet<string>>(() => new Set());
  const [renamingId, setRenamingId] = useControlled<string | null>(props.renamingId, null, props.onRenamingChange);
  const [widths, setWidths] = useControlled<Readonly<Record<string, number>>>(props.columnWidths, {}, props.onColumnWidthsChange);
  const [focusId, setFocusId] = useState<string | null>(null);
  const [drop, setDrop] = useState<Drop | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  /* ----- 看得见的先后 ----- */

  const sorted = useMemo(() => (sort && !presorted ? sortEntries(entries, sort) : entries), [entries, sort, presorted]);
  const groups = useMemo(() => groupEntries(sorted, groupBy, now), [sorted, groupBy, now]);
  const visible = useMemo(() => groups.filter((group) => !folded.has(group.id)).flatMap((group) => group.entries), [groups, folded]);
  const order = useMemo(() => visible.map((entry) => entry.id), [visible]);
  const byId = useMemo(() => new Map(entries.map((entry) => [entry.id, entry])), [entries]);
  const cut = useMemo(() => new Set(cutIds), [cutIds]);

  const selection = useFileSelection({
    order,
    mode: selectionMode,
    selectedIds: props.selectedIds,
    defaultSelectedIds: props.defaultSelectedIds,
    onSelectionChange: props.onSelectionChange,
  });
  const many = selectionMode === "multiple";
  const pick = (ids: readonly string[]) => ids.map((one) => byId.get(one)).filter((entry): entry is FileEntry => entry !== undefined);
  const chosen = () => pick(selection.ids);

  /* ----- 列 ----- */

  const allColumns = useMemo(() => resolveColumns(columns), [columns]);
  const shownKey = fitColumns(allColumns, widths, width - 24).map((column) => column.id).join("\n");
  const shownColumns = useMemo(() => {
    const keep = new Set(shownKey.split("\n"));
    return allColumns.filter((column) => keep.has(column.id));
  }, [allColumns, shownKey]);
  const template = shownColumns.map((column) => (column.id === "name" ? "minmax(120px, 1fr)" : `${widths[column.id] ?? column.width ?? 120}px`)).join(" ");

  /* ----- 焦点：一次只有一项能被 Tab 到 ----- */

  const lastIndex = useRef(0);
  const within = useRef(false);
  const known = focusId !== null && order.includes(focusId);
  const current = known ? focusId : (selection.ids[0] ?? order[Math.min(lastIndex.current, order.length - 1)] ?? null);
  const items = () => Array.from(scroller.current?.querySelectorAll<HTMLElement>("[data-entry]") ?? []);
  const elementOf = (one: string | null) => (one === null ? undefined : items().find((item) => item.dataset.entry === one));

  const focusItem = (one: string | null) => {
    const element = elementOf(one);
    if (!element) return;
    element.focus({ preventScroll: true });
    element.scrollIntoView({ block: "nearest", inline: "nearest" });
  };

  useEffect(() => {
    if (current !== null) lastIndex.current = Math.max(0, order.indexOf(current));
  }, [current, order]);

  /* 有焦点的那一项被删掉或移走后，把焦点交给原位置上的下一项。 */
  useLayoutEffect(() => {
    if (!within.current || renamingId !== null) return;
    if (document.activeElement && document.activeElement !== document.body) return;
    (elementOf(current) ?? scroller.current)?.focus({ preventScroll: true });
  });

  useImperativeHandle(props.ref, () => ({
    focus: () => (elementOf(current) ?? scroller.current)?.focus(),
    reveal: (one) => {
      setFolded(new Set());
      selection.press(one);
      setFocusId(one);
      requestAnimationFrame(() => focusItem(one));
    },
    rename: (one) => setRenamingId(one),
    selectAll: selection.selectAll,
  }));

  /* ----- 改名 ----- */

  const startRename = (one: string) => {
    const entry = byId.get(one);
    if (!entry || !onRename) return;
    if (entry.locked) refuse(entry.lockedReason ?? `“${entry.name}”锁住了，不能改名`);
    else setRenamingId(one);
  };
  const validateName = useEvent(props.validateName);
  const onRenamed = useEvent((entry: FileEntry, name: string) => {
    setRenamingId(null);
    onRename?.(entry, name);
  });
  const onRenameCancelled = useEvent(() => setRenamingId(null));

  /* ----- 一句话的提示，两秒后消失 ----- */

  const refusing = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const refuse = (text: string) => {
    clearTimeout(refusing.current);
    setRefusal(text);
    say(text);
    refusing.current = setTimeout(() => setRefusal(null), 2400);
  };
  useEffect(() => () => clearTimeout(refusing.current), []);

  /* ----- 打开、删除、菜单 ----- */

  const open = (targets: readonly FileEntry[], alternate: boolean) => {
    if (targets.length > 0) onOpen?.(targets, { alternate });
  };

  const openMenu = (targets: readonly FileEntry[], anchor: { x: number; y: number } | HTMLElement) => {
    const list = menu?.(targets);
    if (!list) return;
    setPopup({
      at: anchor,
      label: targets.length === 0 ? `${label}的操作` : targets.length === 1 ? `“${targets[0]?.name}”的操作` : `${targets.length} 项的操作`,
      entries: [
        targets.length > 1 && { type: "label", label: `已选 ${targets.length} 项` },
        /* 改名就在这里发生，外面不用再接一次。 */
        ...listening(list, (item) => { if (item.id === "rename" && targets[0] && onRename) startRename(targets[0].id); else onAction?.(item.id, targets); }),
      ],
    });
  };

  /* ----- 鼠标与触摸 ----- */

  const pending = useRef<string | null>(null);
  const pointer = useRef("mouse");
  const banding = useRef(false);

  /* 从空白处拖出一个框。框到谁就选谁，碰到边缘自己滚。 */
  const startBand = (event: ReactPointerEvent, additive: boolean) => {
    const root = scroller.current;
    const box = band.current;
    if (!root || !box || !many) return;
    const frame = root.getBoundingClientRect();
    if (event.clientX - frame.left > root.clientWidth || event.clientY - frame.top > root.clientHeight) return;
    const base = additive ? selection.ids : [];
    const held = new Set(base);
    const at = (x: number, y: number) => ({
      x: Math.max(0, Math.min(root.scrollWidth, x - frame.left + root.scrollLeft)),
      y: Math.max(0, Math.min(root.scrollHeight, y - frame.top + root.scrollTop)),
    });
    const origin = at(event.clientX, event.clientY);
    let last = { x: event.clientX, y: event.clientY };
    let boxes: { id: string; left: number; top: number; right: number; bottom: number }[] = [];
    let started = false;
    let raf = 0;
    banding.current = true;

    const draw = () => {
      const here = at(last.x, last.y);
      const left = Math.min(origin.x, here.x);
      const top = Math.min(origin.y, here.y);
      const right = Math.max(origin.x, here.x);
      const bottom = Math.max(origin.y, here.y);
      Object.assign(box.style, { left: `${left}px`, top: `${top}px`, width: `${right - left}px`, height: `${bottom - top}px` });
      const hit = boxes.filter((item) => item.left < right && item.right > left && item.top < bottom && item.bottom > top).map((item) => item.id);
      const touched = new Set(hit);
      selection.replace([...base.filter((one) => !touched.has(one)), ...hit.filter((one) => !held.has(one))]);
    };
    const roll = () => {
      const pull = last.y < frame.top + 24 ? last.y - frame.top - 24 : last.y > frame.bottom - 24 ? last.y - frame.bottom + 24 : 0;
      if (pull !== 0) {
        root.scrollTop += pull * 0.35;
        draw();
      }
      raf = requestAnimationFrame(roll);
    };
    const move = (moved: PointerEvent) => {
      last = { x: moved.clientX, y: moved.clientY };
      if (!started) {
        if (Math.hypot(last.x - event.clientX, last.y - event.clientY) < 5) return;
        started = true;
        boxes = items().map((item) => ({
          id: item.dataset.entry ?? "",
          left: item.offsetLeft,
          top: item.offsetTop,
          right: item.offsetLeft + item.offsetWidth,
          bottom: item.offsetTop + item.offsetHeight,
        }));
        box.hidden = false;
        raf = requestAnimationFrame(roll);
      }
      draw();
    };
    const end = () => {
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", end);
      window.removeEventListener("pointercancel", end);
      cancelAnimationFrame(raf);
      box.hidden = true;
      /* 松手后还会来一次点击和可能的拖动，等它们过去。 */
      setTimeout(() => {
        banding.current = false;
      }, 0);
    };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", end);
    window.addEventListener("pointercancel", end);
  };

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    pointer.current = event.pointerType;
    pending.current = null;
    if (event.button !== 0 || event.pointerType !== "mouse") return;
    const target = event.target as Element;
    if (target.closest("[data-chrome]")) return;
    const part = partOf(target)?.dataset.part;
    if (part && part !== "name") return;
    const one = entryOf(target)?.dataset.entry;
    const keys = { toggle: commandKey(event), extend: event.shiftKey };
    if (one === undefined) {
      if (!keys.toggle && !keys.extend) selection.clear();
      startBand(event, keys.toggle || keys.extend);
      return;
    }
    if (renamingId === one) return;
    if (selection.has(one) && !keys.toggle && !keys.extend) {
      /* 可能是要拖走这一组，松手没动才换成只选它。 */
      pending.current = one;
      return;
    }
    selection.press(one, keys);
    if (layout === "details" && part !== "name" && !keys.toggle && !keys.extend) startBand(event, false);
  };

  const onClick = (event: MouseEvent<HTMLDivElement>) => {
    const element = entryOf(event.target);
    const one = element?.dataset.entry;
    const entry = one === undefined ? undefined : byId.get(one);
    if (!one || !entry || !element) {
      if (pointer.current !== "mouse" && !(event.target as Element).closest("[data-chrome]")) selection.clear();
      return;
    }
    const part = partOf(event.target)?.dataset.part;
    if (part === "check") selection.press(one, { toggle: !event.shiftKey, extend: event.shiftKey });
    else if (part === "favorite") onFavorite?.(entry, !entry.favorite);
    else if (part === "more") {
      const targets = selection.has(one) ? chosen() : [entry];
      const frame = (partOf(event.target) ?? element).getBoundingClientRect();
      if (!selection.has(one)) selection.press(one);
      /* 先把焦点放在这一项上，菜单关掉后才有地方回。 */
      element.focus({ preventScroll: true });
      openMenu(targets, { x: frame.left, y: frame.bottom });
    } else if (pointer.current !== "mouse") {
      /* 手指点：已经在多选就接着加减，否则选中。 */
      selection.press(one, { toggle: many && selection.ids.length > 0 && !(selection.ids.length === 1 && selection.has(one)) });
    } else if (pending.current === one) selection.press(one);
    pending.current = null;
  };

  const onDoubleClick = (event: MouseEvent<HTMLDivElement>) => {
    const part = partOf(event.target)?.dataset.part;
    const entry = byId.get(entryOf(event.target)?.dataset.entry ?? "");
    if (entry && (!part || part === "name")) open([entry], commandKey(event));
  };

  const onAuxClick = (event: MouseEvent<HTMLDivElement>) => {
    const entry = byId.get(entryOf(event.target)?.dataset.entry ?? "");
    if (event.button === 1 && entry) open([entry], true);
  };

  const onContextMenu = (event: MouseEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (target.closest("input, textarea")) return;
    if (target.closest("[data-chrome='head']")) {
      if (!columnChoices || !onColumnsChange) return;
      event.preventDefault();
      openColumnMenu({ x: event.clientX, y: event.clientY });
      return;
    }
    if (!menu) return;
    event.preventDefault();
    const element = entryOf(target);
    const one = element?.dataset.entry;
    if (!one || !element) {
      const root = scroller.current;
      if (root && target === root && current !== null && selection.ids.length > 0 && event.clientX === 0) openMenu(chosen(), elementOf(current) ?? root);
      else {
        selection.clear();
        openMenu([], { x: event.clientX, y: event.clientY });
      }
      return;
    }
    const kept = selection.has(one);
    if (!kept) selection.press(one);
    const entry = byId.get(one);
    const targets = kept ? chosen() : entry ? [entry] : [];
    /* 用菜单键打开时没有鼠标位置，就挂在这一项上。 */
    const frame = element.getBoundingClientRect();
    const inside = event.clientX >= frame.left && event.clientX <= frame.right && event.clientY >= frame.top && event.clientY <= frame.bottom;
    openMenu(targets, inside && event.clientX !== 0 ? { x: event.clientX, y: event.clientY } : element);
  };

  const openColumnMenu = (anchor: { x: number; y: number } | HTMLElement) => {
    const on = new Set(allColumns.map((column) => column.id));
    const choices = resolveColumns(columnChoices ?? []);
    setPopup({
      at: anchor,
      label: "显示哪些列",
      entries: [{ type: "label", label: "显示哪些列" }, ...choices.map(({ id, label }) => ({
        id, label, checked: on.has(id), disabled: id === "name",
        onSelect: () => onColumnsChange?.(choices.filter((column) => (column.id === id) !== on.has(column.id)).map((column) => column.id)),
      }))],
    });
  };

  /* ----- 键盘 ----- */

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (composing(event)) return;
    const target = event.target as Element;
    if (target.closest("input, textarea, button, [data-chrome]")) return;
    const command = commandKey(event);
    const all = items();
    const at = all.findIndex((item) => item.dataset.entry === current);
    const from = all[at];

    const go = (element: HTMLElement | null | undefined) => {
      event.preventDefault();
      const one = element?.dataset.entry;
      if (!element || one === undefined) return;
      element.focus({ preventScroll: true });
      element.scrollIntoView({ block: "nearest", inline: "nearest" });
      if (event.shiftKey && many) selection.extendTo(one, command);
      else if (!command) selection.press(one);
    };

    const page = (scroller.current?.clientHeight ?? 0) - 40;
    switch (event.key) {
      case "ArrowDown":
      case "ArrowUp": {
        const down = event.key === "ArrowDown";
        if (event.altKey) {
          if (down && current !== null) {
            event.preventDefault();
            open(selection.has(current) ? chosen() : pick([current]), false);
          }
          return;
        }
        /* 第一下只落到当前项，不跳过它。 */
        go(from && document.activeElement === from ? vertical(all, from, down, 0) : (from ?? all[0]));
        return;
      }
      case "ArrowLeft":
      case "ArrowRight":
        if (event.altKey || layout === "details") return;
        go(all[at + (event.key === "ArrowRight" ? 1 : -1)]);
        return;
      case "PageDown":
      case "PageUp":
        if (from) go(vertical(all, from, event.key === "PageDown", page));
        return;
      case "Home":
        go(all[0]);
        return;
      case "End":
        go(all.at(-1));
        return;
      case "Enter":
        if (current === null) return;
        event.preventDefault();
        open(selection.has(current) ? chosen() : pick([current]), command);
        return;
      case " ": {
        if (current === null) return;
        event.preventDefault();
        const entry = byId.get(current);
        if (command || !onPreview) selection.press(current, { toggle: true, extend: event.shiftKey });
        else if (entry) onPreview(entry);
        return;
      }
      case "Escape":
        if (selection.ids.length > 0) {
          event.preventDefault();
          event.stopPropagation();
          selection.clear();
        }
        return;
      case "F2":
        if (current !== null && onRename) {
          event.preventDefault();
          startRename(current);
        }
        return;
      case "Delete":
      case "Backspace": {
        if (!onDelete || (event.key === "Backspace" && !event.metaKey)) return;
        const targets = selection.ids.length > 0 ? chosen() : current === null ? [] : pick([current]);
        const locked = targets.find((entry) => entry.locked);
        if (targets.length === 0) return;
        event.preventDefault();
        if (locked) refuse(locked.lockedReason ?? `“${locked.name}”锁住了，不能删除`);
        else onDelete(targets, { permanent: event.shiftKey });
        return;
      }
      default:
    }
    if (command && !event.altKey) {
      const letter = event.key.toLowerCase();
      if (letter === "a" && many) {
        event.preventDefault();
        if (event.shiftKey) selection.clear();
        else {
          selection.selectAll();
          say(`已选全部 ${order.length} 项`);
        }
      } else if (letter === "i" && event.shiftKey && many) {
        event.preventDefault();
        selection.invert();
      } else if ((letter === "c" || letter === "x") && !event.shiftKey && onClipboard && selection.ids.length > 0) {
        const targets = chosen();
        const locked = letter === "x" ? targets.find((entry) => entry.locked) : undefined;
        event.preventDefault();
        if (locked) refuse(locked.lockedReason ?? `“${locked.name}”锁住了，不能移走`);
        else {
          onClipboard({ action: letter === "c" ? "copy" : "cut", ids: selection.ids, entries: targets });
          say(`${letter === "c" ? "复制" : "剪切"}了 ${targets.length} 项`);
        }
      }
      return;
    }
    if (event.key.length === 1 && !event.altKey && !event.metaKey && !event.ctrlKey) {
      const found = findByPrefix(visible, at, typed(event.key), (entry) => [entry.name, entry.searchText ?? ""]);
      if (found !== -1) {
        const one = visible[found]?.id ?? null;
        event.preventDefault();
        if (one !== null) selection.press(one);
        focusItem(one);
      }
    }
  };

  const onPaste = (event: ClipboardEvent<HTMLDivElement>) => {
    if ((event.target as Element).closest("input, textarea")) return;
    const outside = readOutsideFiles(event.clipboardData);
    if (outside.files.length + outside.folders.length > 0 && onReceive) {
      event.preventDefault();
      onReceive(outside, null);
    } else if (onClipboard) {
      event.preventDefault();
      onClipboard({ action: "paste", ids: [], entries: [] });
    }
  };

  /* ----- 拖放 ----- */

  const sortable = Boolean(onReorder) && (!sort || sort.key === "manual") && groupBy === "none";
  const movable = Boolean(onMove) || sortable;
  const hovering = useRef<{ id: string; timer: ReturnType<typeof setTimeout> } | null>(null);

  const calmHover = () => {
    if (hovering.current) clearTimeout(hovering.current.timer);
    hovering.current = null;
  };
  useEffect(() => calmHover, []);

  /* 拖动在别处结束时，这里的落点也要收掉。 */
  const [wasDragging, setWasDragging] = useState(false);
  if (wasDragging !== (drag !== null)) {
    setWasDragging(drag !== null);
    if (drag === null) setDrop(null);
  }

  const onDragStart = (event: DragEvent<HTMLDivElement>) => {
    const one = entryOf(event.target)?.dataset.entry;
    const root = scroller.current;
    if (!one || !root || banding.current || renamingId === one) {
      event.preventDefault();
      return;
    }
    pending.current = null;
    const ids = selection.has(one) ? selection.ids : [one];
    if (!selection.has(one)) selection.press(one);
    const list = pick(ids);
    const locked = list.find((entry) => entry.locked);
    if (locked) {
      event.preventDefault();
      refuse(locked.lockedReason ?? `“${locked.name}”锁住了，不能移动`);
      return;
    }
    setFileDragImage(event.dataTransfer, root, list);
    beginFileDrag(event.dataTransfer, { ids, entries: list, origin: id });
  };

  /** 指针现在的位置对应哪个落点。null 表示这里不接。 */
  const locate = (event: DragEvent): Drop | null => {
    const outside = isOutsideDrag(event.dataTransfer);
    const held = readFileDrag();
    if (outside ? !onReceive : !held) return null;
    const element = entryOf(event.target);
    const one = element?.dataset.entry;
    const entry = one === undefined ? undefined : byId.get(one);
    const copy = !outside && wantsCopy(event);
    const mine = held !== null && held.origin === id;

    if (entry && element && !outside && mine && sortable && !held.ids.includes(entry.id)) {
      const frame = element.getBoundingClientRect();
      const along = layout === "details" ? (event.clientY - frame.top) / frame.height : (event.clientX - frame.left) / frame.width;
      const folder = kindOf(entry) === "folder" && onMove;
      const edge = folder ? 0.28 : 0.5;
      if (along <= edge) return { id: entry.id, place: "before", copy: false, outside: false, refusal: null };
      if (along >= 1 - edge) return { id: entry.id, place: "after", copy: false, outside: false, refusal: null };
    }
    if (entry && kindOf(entry) === "folder" && (outside || onMove)) {
      let refused: string | null = null;
      if (!outside && held?.ids.includes(entry.id)) refused = "不能放进自己里面";
      else if (entry.locked) refused = entry.lockedReason ?? "这个文件夹锁住了";
      else if (held && !outside && canDrop) {
        const answer = canDrop(held, entry.id);
        if (answer !== true) refused = answer || "不能放在这里";
      }
      /* 拖着自己经过自己不用提醒。 */
      if (mine && held.ids.includes(entry.id)) return null;
      return { id: entry.id, place: "into", copy, outside, refusal: refused };
    }
    if (outside) return { id: null, place: "into", copy: true, outside, refusal: null };
    if (!onMove || (mine && !copy)) return null;
    const answer = held && canDrop ? canDrop(held, null) : true;
    return { id: null, place: "into", copy, outside, refusal: answer === true ? null : answer || "不能放在这里" };
  };

  const onDragOver = (event: DragEvent<HTMLDivElement>) => {
    const next = locate(event);
    if (next) {
      event.preventDefault();
      event.stopPropagation();
      event.dataTransfer.dropEffect = next.refusal ? "none" : next.copy ? "copy" : "move";
    }
    setDrop((before) =>
      before && next && before.id === next.id && before.place === next.place && before.copy === next.copy && before.refusal === next.refusal && before.outside === next.outside ? before : next,
    );
    const folder = next && next.place === "into" && next.id !== null && !next.refusal ? byId.get(next.id) : undefined;
    if (!folder || !onHoverOpen) calmHover();
    else if (hovering.current?.id !== folder.id) {
      calmHover();
      hovering.current = { id: folder.id, timer: setTimeout(() => onHoverOpen(folder), 900) };
    }
  };

  const onDragLeave = (event: DragEvent<HTMLDivElement>) => {
    if (event.currentTarget.contains(event.relatedTarget as Node | null)) return;
    calmHover();
    setDrop(null);
  };

  const onDrop = (event: DragEvent<HTMLDivElement>) => {
    const next = locate(event);
    calmHover();
    setDrop(null);
    if (!next) return;
    event.preventDefault();
    event.stopPropagation();
    if (next.refusal) return;
    if (next.outside) {
      onReceive?.(readOutsideFiles(event.dataTransfer), next.id);
      return;
    }
    const held = readFileDrag();
    if (!held) return;
    if (next.place === "into") {
      onMove?.({ ids: held.ids, entries: held.entries, targetId: next.id, copy: next.copy });
      const where = next.id === null ? label : byId.get(next.id)?.name;
      say(`${next.copy ? "复制" : "移动"}了 ${held.ids.length} 项到“${where}”`);
      return;
    }
    const before = next.place === "before" ? next.id : after(order, next.id ?? "");
    const moved = moveIds(order, held.ids, before);
    if (!sameOrder(moved, order)) onReorder?.({ ids: held.ids, beforeId: before, order: moved });
  };

  const hint = (() => {
    if (refusal) return { text: refusal, tone: "danger" as const };
    if (!drop) return null;
    if (drop.refusal) return { text: drop.refusal, tone: "danger" as const };
    if (drop.place !== "into") return null;
    const where = drop.id === null ? label : (byId.get(drop.id)?.name ?? "");
    return { text: `${drop.outside ? "添加到" : drop.copy ? "复制到" : "移到"}“${where}”`, tone: "neutral" as const };
  })();

  /* ----- 滚到底再取 ----- */

  const tail = useRef<HTMLDivElement>(null);
  const loadMore = useEvent(onLoadMore);
  useEffect(() => {
    const element = tail.current;
    if (!element || !hasMore || loading) return;
    const observer = new IntersectionObserver((seen) => seen.some((one) => one.isIntersecting) && loadMore(), { root: scroller.current, rootMargin: "480px" });
    observer.observe(element);
    return () => observer.disconnect();
  }, [hasMore, loading, loadMore, entries.length]);

  /* ----- 画 ----- */

  const taken = renamingId === null ? null : entries.filter((entry) => entry.id !== renamingId).map((entry) => entry.name);
  const bare = entries.length === 0;
  const body = error ? (
    <ErrorState title="没有取到这里的内容" actions={onRetry && <Button icon="refresh" onClick={onRetry} busy={loading}>再试一次</Button>} description={error} />
  ) : bare && loading ? (
    <Bones layout={layout} />
  ) : bare ? (
    (empty ?? (query ? (
      <Empty art="search" title={`没有找到“${query}”`} actions={onClearQuery && <Button onClick={onClearQuery}>清除筛选</Button>} description="换一个词，或者少写几个字。" />
    ) : (
      <Empty art="folder" title="这里还没有文件" description={onReceive ? "把文件拖进来，或者直接粘贴。" : undefined} />
    )))
  ) : null;

  return (
    <div
      className={cx("du-files-root du-files-view", className)}
      style={style}
      data-layout={layout}
      data-size={size}
      data-picking={(many && selection.ids.length > 1) || undefined}
      data-dragging={drag !== null || undefined}
      data-over={(drop && drop.id === null && !drop.refusal) || undefined}
    >
      {loading && !bare && <div className="du-files-view-busy"><ProgressBar size="sm" label={`正在更新${label}`} /></div>}
      <div
        ref={scroller}
        role="grid"
        aria-label={label}
        aria-multiselectable={many || undefined}
        aria-busy={loading || undefined}
        aria-rowcount={hasMore ? -1 : order.length}
        tabIndex={current === null || body ? 0 : -1}
        className="du-files-view-scroll"
        style={layout === "details" ? ({ "--du-files-columns": template } as CSSProperties) : undefined}
        onPointerDown={onPointerDown}
        onClick={onClick}
        onDoubleClick={onDoubleClick}
        onAuxClick={onAuxClick}
        onContextMenu={onContextMenu}
        onKeyDown={onKeyDown}
        onPaste={onPaste}
        onFocus={(event: FocusEvent<HTMLDivElement>) => {
          within.current = true;
          const one = entryOf(event.target)?.dataset.entry;
          if (one !== undefined) setFocusId(one);
        }}
        onBlur={(event: FocusEvent<HTMLDivElement>) => {
          if (!event.currentTarget.contains(event.relatedTarget)) within.current = false;
        }}
        onDragStart={onDragStart}
        onDragOver={onDragOver}
        onDragLeave={onDragLeave}
        onDrop={onDrop}
      >
        {layout === "details" && !body && (
          <Head
            columns={shownColumns}
            sort={sort}
            widths={widths}
            onSortChange={onSortChange}
            onWidths={setWidths}
            all={many ? (selection.ids.length === 0 ? false : selection.ids.length === order.length ? true : "mixed") : null}
            onAll={() => (selection.ids.length === order.length ? selection.clear() : selection.selectAll())}
          />
        )}
        {body ??
          groups.map((group) => {
            const shut = folded.has(group.id);
            const picked = group.entries.filter((entry) => selection.has(entry.id)).length;
            return (
              <div key={group.id} role="rowgroup" aria-label={group.label || undefined} className="du-files-view-group">
                {groupBy !== "none" && (
                  <div role="row" className="du-files-group-head" data-chrome="group">
                    <div role="rowheader" className="du-files-group-title">
                      <button
                        type="button"
                        aria-expanded={!shut}
                        className="du-files-group-fold"
                        onClick={() =>
                          setFolded((before) => {
                            const next = new Set(before);
                            if (!next.delete(group.id)) next.add(group.id);
                            return next;
                          })
                        }
                      >
                        <Icon name="chevronRight" size="xs" />
                        <span>{group.label}</span>
                        <span className="du-files-group-count">{group.entries.length}</span>
                      </button>
                      {many && !shut && (
                        <button
                          type="button"
                          className="du-files-group-all"
                          onClick={() => {
                            const mine = new Set(group.entries.map((entry) => entry.id));
                            const rest = selection.ids.filter((one) => !mine.has(one));
                            selection.replace(picked === group.entries.length ? rest : [...rest, ...mine]);
                          }}
                        >
                          {picked === group.entries.length ? "取消全选" : "全选"}
                        </button>
                      )}
                    </div>
                  </div>
                )}
                {!shut && (
                  <div role="presentation" className="du-files-view-items">
                    {group.entries.map((entry) => (
                      <Row
                        key={entry.id}
                        entry={entry}
                        layout={layout}
                        size={size}
                        fit={fit}
                        columns={shownColumns}
                        query={query}
                        now={now}
                        selectable={selectionMode !== "none"}
                        checkable={many}
                        selected={selection.has(entry.id)}
                        current={entry.id === current}
                        cut={cut.has(entry.id) || (drag?.origin === id && drag.ids.includes(entry.id))}
                        movable={movable}
                        hasMenu={menu !== undefined}
                        canFavorite={onFavorite !== undefined}
                        drop={drop && drop.id === entry.id && !drop.refusal ? drop.place : null}
                        renaming={renamingId === entry.id ? taken : null}
                        validateName={validateName}
                        checksName={props.validateName !== undefined}
                        onRenamed={onRenamed}
                        onRenameCancelled={onRenameCancelled}
                      />
                    ))}
                  </div>
                )}
              </div>
            );
          })}
        {hasMore && !body && (
          <div ref={tail} className="du-files-view-more" role="presentation">
            <Spinner size="sm" />
            <span>正在取更多</span>
          </div>
        )}
        <div ref={band} className="du-files-view-band" hidden />
      </div>
      {hint && (
        <div className="du-files-view-hint" data-tone={hint.tone}>
          {hint.text}
        </div>
      )}
      <MenuAt at={popup?.at ?? null} label={popup?.label} entries={popup?.entries} onClose={() => setPopup(undefined)} />
      <VisuallyHidden role="status">{spoken}</VisuallyHidden>
    </div>
  );
}

/* ---------- 表头 ---------- */

function Head({ columns, sort, widths, onSortChange, onWidths, all, onAll }: {
  columns: readonly FileColumn[];
  sort?: FileSort;
  widths: Readonly<Record<string, number>>;
  onSortChange?: (sort: FileSort) => void;
  onWidths: (widths: Readonly<Record<string, number>>) => void;
  all: boolean | "mixed" | null;
  onAll: () => void;
}) {
  const resize = (column: FileColumn, to: number) => onWidths({ ...widths, [column.id]: Math.round(Math.max(64, Math.min(480, to))) });
  const widthOf = (column: FileColumn) => widths[column.id] ?? column.width ?? 120;
  return (
    <div role="row" className="du-files-head" data-chrome="head">
      {columns.map((column, index) => {
        const active = sort !== undefined && column.sortKey === sort.key;
        const text = (
          <>
            <span className="du-files-head-label">{column.label}</span>
            {active && <Icon name={sort.direction === "asc" ? "arrowUp" : "arrowDown"} size="xs" />}
          </>
        );
        /* 分隔线在两列之间，拖它改右边那一列；名字列占剩下的。 */
        const next = columns[index + 1];
        return (
          <div key={column.id} role="columnheader" aria-sort={active ? (sort.direction === "asc" ? "ascending" : "descending") : undefined} className="du-files-head-cell" data-align={column.align}>
            {index === 0 && all !== null && (
              <button type="button" role="checkbox" aria-checked={all} aria-label="全选" className="du-files-head-check" onClick={onAll}>
                <CheckMark checked={all} />
              </button>
            )}
            {column.sortKey && onSortChange ? (
              <button
                type="button"
                className="du-files-head-sort"
                data-active={active || undefined}
                onClick={() => {
                  const key = column.sortKey ?? "name";
                  /* 时间和大小第一次点先看最近的、最大的。 */
                  const first = key === "modified" || key === "created" || key === "size" ? "desc" : "asc";
                  onSortChange({ key, direction: active ? (sort.direction === "asc" ? "desc" : "asc") : first });
                }}
              >
                {text}
              </button>
            ) : (
              <span className="du-files-head-sort">{text}</span>
            )}
            {next && (
              <span
                role="separator"
                aria-orientation="vertical"
                aria-label={`${next.label}的列宽`}
                aria-valuenow={widthOf(next)}
                aria-valuemin={64}
                aria-valuemax={480}
                tabIndex={0}
                className="du-files-head-grip"
                onDoubleClick={() => {
                  const { [next.id]: _, ...rest } = widths;
                  onWidths(rest);
                }}
                onKeyDown={(event) => {
                  const step = event.key === "ArrowLeft" ? 12 : event.key === "ArrowRight" ? -12 : 0;
                  if (step === 0) return;
                  event.preventDefault();
                  event.stopPropagation();
                  resize(next, widthOf(next) + step);
                }}
                onPointerDown={(event) => {
                  if (event.button !== 0) return;
                  event.preventDefault();
                  const grip = event.currentTarget;
                  const start = event.clientX;
                  const from = widthOf(next);
                  grip.setPointerCapture(event.pointerId);
                  grip.dataset.active = "true";
                  const move = (moved: PointerEvent) => resize(next, from - (moved.clientX - start));
                  const end = () => {
                    delete grip.dataset.active;
                    grip.removeEventListener("pointermove", move);
                    grip.removeEventListener("pointerup", end);
                    grip.removeEventListener("pointercancel", end);
                  };
                  grip.addEventListener("pointermove", move);
                  grip.addEventListener("pointerup", end);
                  grip.addEventListener("pointercancel", end);
                }}
              />
            )}
          </div>
        );
      })}
    </div>
  );
}

/* ---------- 取的时候先占好位置 ---------- */

function Bones({ layout }: { layout: FileLayout }) {
  const count = layout === "grid" ? 12 : 10;
  return (
    <div className="du-files-view-group" role="presentation">
      <div className="du-files-view-items" role="presentation">
        {Array.from({ length: count }, (_, index) => (
          <div key={index} className={cx("du-files-row", `du-files-row-${layout}`, "du-files-row-bone")} aria-hidden="true">
            {layout === "grid" ? (
              <div className="du-files-tile">
                <span className="du-files-bone du-files-tile-thumb" />
                <span className="du-files-tile-text">
                  <span className="du-files-bone" style={{ width: `${58 + ((index * 17) % 34)}%`, height: 11 }} />
                  <span className="du-files-bone" style={{ width: "34%", height: 9 }} />
                </span>
              </div>
            ) : (
              <span className="du-files-cell du-files-cell-name">
                <span className="du-files-bone" style={{ width: 20, height: 20 }} />
                <span className="du-files-bone" style={{ width: `${28 + ((index * 23) % 36)}%`, height: 11 }} />
              </span>
            )}
          </div>
        ))}
      </div>
    </div>
  );
}
