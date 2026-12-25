import { Badge, Counter } from "../foundation/status.tsx";
import { useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { CSSProperties, DragEvent, KeyboardEvent, MouseEvent, PointerEvent as ReactPointerEvent, ReactNode } from "react";
import { VisuallyHidden } from "../foundation/text.tsx";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { IconButton } from "../foundation/button.tsx";
import "./base.css";
import "./assets.css";
import { prefersStill, scrollerOf } from "../foundation/utils.ts";
import { extent } from "./columns.tsx";
import { isOutsideDrag, readOutsideFiles } from "./drag.ts";
import { useDropRegion } from "./drop.ts";
import { FileName, FileThumb } from "./glyph.tsx";
import { commandKey, composing, cx, useAnnouncer, useEvent } from "./hooks.ts";
import { after, moveIds, sameOrder } from "./reorder.ts";
import { useFileSelection } from "./selection.ts";
import { CheckMark } from "../foundation/check.tsx";
import type { FileEntry, FileReorderEvent, OutsideFiles } from "./types.ts";

export interface AssetBoardProps {
  /** 数组的先后就是画面的先后。 */
  entries: readonly FileEntry[];
  label: string;
  onReorder: (event: FileReorderEvent) => void;
  /** 第一项有特别用处时叫什么，例如“封面”。 */
  leadLabel?: string;
  /** 每格最窄多少像素。 */
  tile?: number;
  fit?: "cover" | "contain";

  selectedIds?: readonly string[];
  defaultSelectedIds?: readonly string[];
  onSelectionChange?: (ids: readonly string[]) => void;

  onOpen?: (entry: FileEntry) => void;
  onRemove?: (entries: readonly FileEntry[]) => void;
  /** 写了就在每格下面放一行说明。 */
  captions?: Readonly<Record<string, string>>;
  onCaptionChange?: (entry: FileEntry, caption: string) => void;
  captionPlaceholder?: string;

  onAdd?: () => void;
  addLabel?: string;
  /** 最多几项。满了以后不能再添加。 */
  max?: number;
  /** 从系统拖进来，插在 beforeId 前面。 */
  onReceive?: (files: OutsideFiles, beforeId: string | null) => void;

  disabled?: boolean;
  empty?: ReactNode;
  className?: string;
}

interface Lift {
  ids: readonly string[];
  /** 抓住的那一项。 */
  lead: string;
  by: "pointer" | "keyboard";
}

/**
 * 素材排序板。拖动时其他素材让位，松手落进空格；选了几项就一起走。
 * 键盘：空格拿起，方向键挪，空格放下，Esc 放回原处。
 */
export function AssetBoard(props: AssetBoardProps) {
  const { entries, label, onReorder, leadLabel, tile = 148, fit = "cover", onOpen, onRemove, captions, onCaptionChange, captionPlaceholder = "写一句说明", onAdd, addLabel = "添加素材", max, onReceive, disabled, empty, className } = props;
  const board = useRef<HTMLOListElement>(null);
  const ghost = useRef<HTMLDivElement>(null);
  const [lift, setLift] = useState<Lift | null>(null);
  const [draft, setDraft] = useState<readonly string[] | null>(null);
  const [focusId, setFocusId] = useState<string | null>(null);
  const [spoken, say] = useAnnouncer();
  const help = useId();

  const order = entries.map((entry) => entry.id);
  const byId = new Map(entries.map((entry) => [entry.id, entry]));
  /* 拖动途中外面加减了素材，草稿就作废。 */
  const usable = draft !== null && draft.length === order.length && draft.every((id) => byId.has(id));
  const shown = usable ? draft : order;
  const selection = useFileSelection({ order, selectedIds: props.selectedIds, defaultSelectedIds: props.defaultSelectedIds, onSelectionChange: props.onSelectionChange });
  const current = focusId !== null && byId.has(focusId) ? focusId : (shown[0] ?? null);
  const full = max !== undefined && entries.length >= max;

  const tiles = () => Array.from(board.current?.querySelectorAll<HTMLElement>("[data-asset]") ?? []);
  const elementOf = (id: string) => tiles().find((element) => element.dataset.asset === id);
  const grabOf = (id: string) => elementOf(id)?.querySelector<HTMLElement>("[data-grab]");

  /* ----- 让位的动画：记下原来在哪，画完后从那里滑过来 ----- */

  const places = useRef(new Map<string, { x: number; y: number }>());
  const remember = () => {
    const frame = board.current?.getBoundingClientRect();
    if (!frame) return;
    for (const element of tiles()) {
      const box = element.getBoundingClientRect();
      places.current.set(element.dataset.asset ?? "", { x: box.left - frame.left, y: box.top - frame.top });
    }
  };
  const key = shown.join("\n");
  useLayoutEffect(() => {
    const next = new Map<string, { x: number; y: number }>();
    for (const element of tiles()) {
      const id = element.dataset.asset ?? "";
      const now = { x: element.offsetLeft, y: element.offsetTop };
      const before = places.current.get(id);
      next.set(id, now);
      if (!before || prefersStill()) continue;
      const x = before.x - now.x;
      const y = before.y - now.y;
      if (Math.abs(x) < 1 && Math.abs(y) < 1) continue;
      for (const old of element.getAnimations()) if (old.id === "du-files-slide") old.cancel();
      const slide = element.animate([{ transform: `translate(${x}px, ${y}px)` }, { transform: "none" }], { duration: 220, easing: "cubic-bezier(0.2, 0, 0.1, 1)" });
      slide.id = "du-files-slide";
    }
    places.current = next;
  }, [key]);

  const arrange = (next: readonly string[]) => {
    if (sameOrder(next, shown)) return;
    remember();
    setDraft(next);
  };

  const settle = (final: readonly string[], ids: readonly string[]) => {
    remember();
    setLift(null);
    setDraft(null);
    if (sameOrder(final, order)) return;
    const last = final.findLastIndex((id) => ids.includes(id));
    onReorder({ ids, beforeId: final[last + 1] ?? null, order: final });
  };

  /* ----- 鼠标与触摸 ----- */

  /* 拖动期间的监听要看到最新的顺序。 */
  const latest = useRef({ shown });
  useLayoutEffect(() => {
    latest.current = { shown };
  });
  const arrangeNow = useEvent(arrange);
  const settleNow = useEvent(settle);
  const stop = useRef<(() => void) | null>(null);
  const moved = useRef(false);
  useEffect(() => () => stop.current?.(), []);

  /* 跟手的那张卡一画出来就摆到指针下面，不会先在角上闪一下。 */
  const appear = useRef<(() => void) | null>(null);
  useLayoutEffect(() => {
    if (lift?.by === "pointer") appear.current?.();
  }, [lift]);

  const onPointerDown = (event: ReactPointerEvent<HTMLElement>, id: string) => {
    moved.current = false;
    if (disabled || event.button !== 0 || lift || stop.current) return;
    const grip = elementOf(id);
    const root = board.current;
    if (!grip || !root) return;
    const touch = event.pointerType !== "mouse";
    const start = { x: event.clientX, y: event.clientY };
    let last = start;
    const held = selection.has(id) ? selection.ids : [id];
    const box = grip.getBoundingClientRect();
    const hold = { x: start.x - box.left, y: start.y - box.top };
    const roller = scrollerOf(root);
    let lifted = false;
    let raf = 0;
    let timer: ReturnType<typeof setTimeout> | undefined;

    const paint = () => {
      const card = ghost.current;
      if (card) card.style.transform = `translate(${last.x - hold.x}px, ${last.y - hold.y}px) rotate(1.2deg) scale(1.03)`;
    };

    const hit = () => {
      const frame = root.getBoundingClientRect();
      const x = last.x - frame.left;
      const y = last.y - frame.top;
      const over = tiles().find((element) => x >= element.offsetLeft && x <= element.offsetLeft + element.offsetWidth && y >= element.offsetTop && y <= element.offsetTop + element.offsetHeight);
      const target = over?.dataset.asset;
      const now = latest.current.shown;
      if (target === undefined || held.includes(target)) return;
      const forward = now.indexOf(target) > now.indexOf(id);
      arrangeNow(moveIds(now, held, forward ? after(now, target) : target));
    };

    const roll = () => {
      const frame = roller === document.scrollingElement ? { top: 0, bottom: window.innerHeight } : roller.getBoundingClientRect();
      const pull = last.y < frame.top + 40 ? last.y - frame.top - 40 : last.y > frame.bottom - 40 ? last.y - frame.bottom + 40 : 0;
      if (pull !== 0) {
        roller.scrollTop += Math.max(-16, Math.min(16, pull * 0.3));
        hit();
      }
      raf = requestAnimationFrame(roll);
    };

    const raise = () => {
      lifted = true;
      moved.current = true;
      if (!selection.has(id)) selection.replace([]);
      setLift({ ids: held, lead: id, by: "pointer" });
      say(held.length > 1 ? `拿起了 ${held.length} 项` : `拿起了“${byId.get(id)?.name}”`);
      appear.current = () => {
        const card = ghost.current;
        if (!card) return;
        card.style.width = `${box.width}px`;
        if (!card.matches(":popover-open")) card.showPopover();
        paint();
      };
      raf = requestAnimationFrame(roll);
    };

    const move = (next: PointerEvent) => {
      if (next.pointerId !== event.pointerId) return;
      last = { x: next.clientX, y: next.clientY };
      if (!lifted) {
        const far = Math.hypot(last.x - start.x, last.y - start.y);
        /* 手指先动了就是在滚页面。 */
        if (touch && far > 8) finish(false);
        else if (!touch && far > 4) raise();
        return;
      }
      paint();
      hit();
    };

    const finish = (keep: boolean) => {
      clearTimeout(timer);
      cancelAnimationFrame(raf);
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      window.removeEventListener("pointercancel", cancel);
      window.removeEventListener("keydown", escape, true);
      window.removeEventListener("touchmove", still);
      stop.current = null;
      if (!lifted) return;
      const final = keep ? latest.current.shown : order;
      const card = ghost.current;
      const home = elementOf(id);
      const done = () => settleNow(final, held);
      if (!card || !home || prefersStill()) {
        done();
        return;
      }
      /* 松手后滑进空格，再换成真的那一格。 */
      const frame = root.getBoundingClientRect();
      const to = keep ? { x: frame.left + home.offsetLeft, y: frame.top + home.offsetTop } : { x: box.left, y: box.top };
      const glide = card.animate([{ transform: card.style.transform }, { transform: `translate(${to.x}px, ${to.y}px)` }], { duration: 160, easing: "cubic-bezier(0.2, 0, 0.1, 1)", fill: "forwards" });
      glide.onfinish = done;
      glide.oncancel = done;
    };
    const up = (next: PointerEvent) => {
      if (next.pointerId === event.pointerId) finish(true);
    };
    const cancel = (next: PointerEvent) => {
      if (next.pointerId === event.pointerId) finish(false);
    };
    const escape = (pressed: globalThis.KeyboardEvent) => {
      if (pressed.key !== "Escape" || !lifted) return;
      pressed.preventDefault();
      pressed.stopPropagation();
      say("放回了原处");
      finish(false);
    };
    const still = (touched: TouchEvent) => {
      if (lifted) touched.preventDefault();
    };

    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
    window.addEventListener("pointercancel", cancel);
    window.addEventListener("keydown", escape, true);
    window.addEventListener("touchmove", still, { passive: false });
    stop.current = () => finish(false);
    if (touch) timer = setTimeout(raise, 260);
  };

  const onClick = (event: MouseEvent, id: string) => {
    if (moved.current) {
      moved.current = false;
      return;
    }
    selection.press(id, { toggle: commandKey(event), extend: event.shiftKey });
  };

  /* ----- 键盘 ----- */

  const place = (id: string, list: readonly string[]) => `第 ${list.indexOf(id) + 1} 位，共 ${list.length} 位`;

  const onKeyDown = (event: KeyboardEvent<HTMLElement>, id: string) => {
    if (composing(event)) return;
    const grabbed = lift?.by === "keyboard" ? lift : null;
    const across = tiles().filter((element) => element.offsetTop === tiles()[0]?.offsetTop).length || 1;
    const steps: Record<string, number | undefined> = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -across, ArrowDown: across };
    const step = steps[event.key];

    if (step !== undefined) {
      event.preventDefault();
      event.stopPropagation();
      const direct = event.altKey && !grabbed;
      if (disabled && (grabbed || direct)) return;
      if (grabbed || direct) {
        const ids = grabbed ? grabbed.ids : selection.has(id) ? selection.ids : [id];
        const rest = shown.filter((other) => !ids.includes(other));
        const first = shown.findIndex((other) => ids.includes(other));
        const to = Math.max(0, Math.min(rest.length, first + step));
        const next = moveIds(shown, ids, rest[to] ?? null);
        if (grabbed) arrange(next);
        else settle(next, ids);
        say(place(id, next));
        requestAnimationFrame(() => grabOf(id)?.scrollIntoView({ block: "nearest" }));
        return;
      }
      const target = shown[Math.max(0, Math.min(shown.length - 1, shown.indexOf(id) + step))];
      if (target !== undefined) {
        setFocusId(target);
        grabOf(target)?.focus();
        if (event.shiftKey) selection.extendTo(target);
      }
      return;
    }
    if (event.key === " ") {
      event.preventDefault();
      if (disabled) return;
      if (commandKey(event)) selection.toggle(id);
      else if (grabbed) {
        say(`放下了，${place(id, shown)}`);
        settle(shown, grabbed.ids);
      } else {
        const ids = selection.has(id) ? selection.ids : [id];
        setLift({ ids, lead: id, by: "keyboard" });
        say(`拿起了“${byId.get(id)?.name}”，${place(id, shown)}。方向键挪动，空格放下，Esc 放回。`);
      }
    } else if (event.key === "Escape" && grabbed) {
      event.preventDefault();
      event.stopPropagation();
      say("放回了原处");
      settle(order, grabbed.ids);
    } else if (event.key === "Enter") {
      const entry = byId.get(id);
      event.preventDefault();
      if (grabbed) settle(shown, grabbed.ids);
      else if (entry) onOpen?.(entry);
    } else if (event.key === "Delete" && onRemove && !grabbed && !disabled) {
      event.preventDefault();
      const ids = selection.has(id) ? selection.ids : [id];
      const next = order.slice(order.indexOf(id) + 1).find((other) => !ids.includes(other)) ?? order.filter((other) => !ids.includes(other)).at(-1) ?? null;
      setFocusId(next);
      onRemove(entries.filter((entry) => ids.includes(entry.id)));
      if (next) requestAnimationFrame(() => grabOf(next)?.focus());
    } else if (commandKey(event) && event.key.toLowerCase() === "a") {
      event.preventDefault();
      selection.selectAll();
    }
  };

  /* ----- 从系统拖进来 ----- */

  const aim = (event: DragEvent): string | null => {
    const root = board.current?.getBoundingClientRect();
    if (!root) return null;
    const x = event.clientX - root.left;
    const y = event.clientY - root.top;
    for (const element of tiles()) {
      const id = element.dataset.asset ?? null;
      if (y > element.offsetTop + element.offsetHeight) continue;
      if (y < element.offsetTop || x < element.offsetLeft + element.offsetWidth / 2) return id;
    }
    return null;
  };

  const outside = useDropRegion<{ before: string | null }>({
    glance: (event) => (onReceive && !disabled && !full && isOutsideDrag(event.dataTransfer) ? { before: aim(event) } : null),
    onDrop: (data, { before }) => onReceive?.(readOutsideFiles(data), before),
  });
  /* 会插在谁前面。null 是放到最后，undefined 是没有文件停在上面。 */
  const slot = outside.over?.before;

  const lead = lift ? byId.get(lift.lead) : undefined;
  return (
    <div className={cx("du-files-root du-files-board", className)} data-lifting={lift?.by} data-disabled={disabled || undefined} data-receiving={slot !== undefined || undefined} {...outside.props}>
      <p id={help} className="du-foundation-hidden">
        按空格拿起，用方向键挪动，再按空格放下。按住 Alt 加方向键直接挪一格。
      </p>
      {entries.length === 0 && !onAdd ? (
        (empty ?? (
          <Empty art={<Icon name="grid" size="xl" />} title="还没有素材" description={onReceive ? "把图片或视频拖进来。" : undefined} />
        ))
      ) : (
        <ol ref={board} aria-label={label} className="du-files-board-tiles" style={{ "--du-files-asset": `${tile}px` } as CSSProperties}>
          {shown.map((id, index) => {
            const entry = byId.get(id);
            if (!entry) return null;
            const selected = selection.has(id);
            const lifted = lift?.ids.includes(id) ?? false;
            return (
              <li
                key={id}
                data-asset={id}
                data-selected={selected || undefined}
                data-lifted={lifted ? lift?.by : undefined}
                data-slot={slot === id ? "before" : slot === null && index === shown.length - 1 ? "after" : undefined}
                className="du-files-asset"
              >
                <div
                  data-grab
                  role="button"
                  aria-roledescription="可以排序的素材"
                  aria-label={`${entry.name}，${place(id, shown)}${index === 0 && leadLabel ? `，${leadLabel}` : ""}${selected ? "，已选" : ""}`}
                  aria-describedby={disabled ? undefined : help}
                  aria-pressed={lifted && lift?.by === "keyboard"}
                  tabIndex={id === current ? 0 : -1}
                  className="du-files-asset-grab"
                  onFocus={() => setFocusId(id)}
                  onBlur={() => {
                    if (lift?.by === "keyboard") settle(shown, lift.ids);
                  }}
                  onPointerDown={(event) => onPointerDown(event, id)}
                  onClick={(event) => onClick(event, id)}
                  onDoubleClick={() => onOpen?.(entry)}
                  onKeyDown={(event) => onKeyDown(event, id)}
                  onContextMenu={(event) => {
                    /* 长按拿起时，不要弹出系统的长按菜单。 */
                    if (lift) event.preventDefault();
                  }}
                >
                  <FileThumb entry={entry} glyphSize={64} fit={fit} />
                  <Badge size="sm" variant={index === 0 ? "solid" : "media"} tone={index === 0 ? "accent" : "neutral"} className="du-files-asset-number">{index === 0 && leadLabel ? leadLabel : index + 1}</Badge>
                  {selected && <CheckMark checked className="du-files-asset-check" />}
                </div>
                {onRemove && !disabled && <IconButton icon="close" label={`移除“${entry.name}”`} size="xs" className="du-files-asset-remove" onClick={() => onRemove([entry])} />}
                {captions && onCaptionChange ? (
                  <Caption entry={entry} caption={captions[id] ?? ""} placeholder={captionPlaceholder} disabled={disabled} onChange={onCaptionChange} />
                ) : (
                  <span className="du-files-asset-text">
                    <FileName name={entry.name} />
                    <small>{captions?.[id] || extent(entry)}</small>
                  </span>
                )}
              </li>
            );
          })}
          {onAdd && (
            <li className="du-files-asset du-files-asset-new">
              <button type="button" disabled={disabled || full} onClick={onAdd}>
                <Icon name="plus" size="lg" />
                <span>{full ? "已经放满" : addLabel}</span>
                {max !== undefined && (
                  <small className="du-files-num">
                    {entries.length} / {max}
                  </small>
                )}
              </button>
            </li>
          )}
        </ol>
      )}
      {lift?.by === "pointer" && lead && (
        <div ref={ghost} popover="manual" className="du-files-asset-ghost" aria-hidden="true">
          <FileThumb entry={lead} glyphSize={64} fit={fit} />
          {lift.ids.length > 1 && <Counter strong tone="accent" value={lift.ids.length} className="du-files-dragcard-count" />}
        </div>
      )}
      <VisuallyHidden role="status">{spoken}</VisuallyHidden>
    </div>
  );
}

function Caption({ entry, caption, placeholder, disabled, onChange }: { entry: FileEntry; caption: string; placeholder: string; disabled?: boolean; onChange: (entry: FileEntry, caption: string) => void }) {
  const [draft, setDraft] = useState(caption);
  const [from, setFrom] = useState(caption);
  if (from !== caption) {
    setFrom(caption);
    setDraft(caption);
  }
  return (
    <input
      className="du-files-asset-caption"
      aria-label={`“${entry.name}”的说明`}
      value={draft}
      placeholder={placeholder}
      disabled={disabled}
      onChange={(event) => setDraft(event.target.value)}
      onBlur={() => draft !== caption && onChange(entry, draft)}
      onKeyDown={(event) => {
        if (composing(event)) return;
        if (event.key === "Enter") event.currentTarget.blur();
        else if (event.key === "Escape") {
          event.stopPropagation();
          setDraft(caption);
        }
      }}
    />
  );
}
