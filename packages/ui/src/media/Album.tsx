import { useMergedRef } from "../foundation/hooks.ts";
import type { RootProps } from "../foundation/utils.ts";
import { Badge } from "../foundation/Status.tsx";
import { useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { Icon } from "./core/Icons.tsx";
import { arrange, neighbour, type AlbumLayout } from "./core/geometry.ts";
import { cx, revealIn, useControlled, useSize } from "./core/hooks.ts";
import type { PictureItem } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/album.css";
import { Empty } from "../foundation/Empty.tsx";
import "./styles/picture.css";

export interface AlbumProps {
  items: readonly PictureItem[];
  /** justified：等高成行，不裁图；masonry：等宽成列，不裁图；grid：方格，裁成正方。 */
  layout?: AlbumLayout;
  /** 行高（justified）或最小列宽（其余两种），像素。 */
  size?: number;
  gap?: number;
  /** 相册的名字，读屏先念它。 */
  label: string;
  /** 打开一张：单击或回车。 */
  onOpen?: (item: PictureItem, index: number) => void;
  /** 允许勾选。勾了一张之后，单击就是继续勾选。 */
  selectable?: boolean;
  /** 选中的 id；给了就由外面管。 */
  selected?: readonly string[];
  defaultSelected?: readonly string[];
  onSelectedChange?: (ids: string[]) => void;
  /** 固定高度，自己滚动，只画看得见的部分。几百张以上请给。 */
  height?: number | string;
  /** 还在来的张数，用占位块补在后面。 */
  pending?: number;
  /** 空相册的内容；不给就用一句默认的话。 */
  empty?: ReactNode;
  className?: string;
  style?: CSSProperties;
}

/** 一批图，排得整齐，能点开，能连选。 */
export function Album({
  items, layout = "justified", size = 180, gap = 8, label, onOpen, selectable = false, selected, defaultSelected = [],
  onSelectedChange, height, pending = 0, empty, className, style,
}: AlbumProps) {
  const words = useMediaWords();
  const outer = useSize<HTMLDivElement>();
  const [chosen, setChosen] = useControlled<readonly string[]>(selected, defaultSelected, (ids) => onSelectedChange?.([...ids]));
  const [active, setActive] = useState(0);
  const [scroll, setScroll] = useState(0);
  const anchor = useRef(0);
  const focusNext = useRef(false);

  const { boxes, height: total } = useMemo(() => {
    const ratios = items.map((item) => (item.width > 0 && item.height > 0 ? item.width / item.height : 1));
    // 占位块的宽窄有些变化，看起来才像一批图
    for (let index = 0; index < pending; index += 1) ratios.push([1.5, 1, 0.8, 1.33][index % 4]);
    return arrange(ratios, outer.size.width, layout, size, gap);
  }, [items, pending, outer.size.width, layout, size, gap]);

  const current = Math.min(active, Math.max(0, items.length - 1));
  const picked = useMemo(() => new Set(chosen), [chosen]);

  useEffect(() => {
    if (!focusNext.current) return;
    focusNext.current = false;
    const root = outer.node.current;
    const tile = root?.querySelector<HTMLElement>(`[data-index="${current}"]`);
    if (!root || !tile) return;
    tile.focus({ preventScroll: height !== undefined });
    if (height !== undefined) revealIn(root, tile, "y", false);
  });

  if (!items.length && !pending) {
    return <div className={cx("du-media-album", className)} style={style}>{empty ?? <Empty icon="image" title={words.albumEmpty} />}</div>;
  }

  const commit = (ids: Iterable<string>) => {
    const next = new Set(ids);
    // 按相册里的顺序交出去，和勾选先后无关
    setChosen(items.filter((item) => next.has(item.id)).map((item) => item.id));
  };
  const toggle = (index: number) => {
    const next = new Set(picked);
    const { id } = items[index];
    if (!next.delete(id)) next.add(id);
    anchor.current = index;
    commit(next);
  };
  const extend = (to: number) => {
    const [from, until] = anchor.current < to ? [anchor.current, to] : [to, anchor.current];
    commit([...picked, ...items.slice(from, until + 1).map((item) => item.id)]);
  };

  const press = (event: MouseEvent, index: number) => {
    setActive(index);
    const marked = event.target instanceof Element && event.target.closest("[data-mark]") !== null;
    if (selectable && event.shiftKey) extend(index);
    else if (selectable && (marked || event.ctrlKey || event.metaKey || picked.size > 0 || !onOpen)) toggle(index);
    else onOpen?.(items[index], index);
  };

  const keys = (event: KeyboardEvent, index: number) => {
    const { key } = event;
    if (["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Home", "End"].includes(key)) {
      if (event.altKey || event.ctrlKey || event.metaKey) return;
      event.preventDefault();
      const next = neighbour(boxes.slice(0, items.length), index, key);
      if (next === index) return;
      focusNext.current = true;
      setActive(next);
      if (selectable && event.shiftKey) {
        if (!picked.size) anchor.current = index;
        extend(next);
      }
      return;
    }
    if (key === "Enter" && onOpen) {
      event.preventDefault();
      onOpen(items[index], index);
    } else if (selectable && key === " ") {
      event.preventDefault();
      toggle(index);
    } else if (selectable && key.toLowerCase() === "a" && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      commit(items.map((item) => item.id));
    } else if (selectable && key === "Escape" && picked.size) {
      // 只清掉选择，不让外面的对话框跟着关上
      event.preventDefault();
      event.stopPropagation();
      commit([]);
    }
  };

  const room = height === undefined ? Infinity : outer.size.height;
  const near = (index: number) => {
    const box = boxes[index];
    return box && (index === current || (box.y + box.height > scroll - 400 && box.y < scroll + room + 400));
  };

  return (
    <div ref={outer.ref} className={cx("du-media-album", className)} role={selectable ? "listbox" : "list"} aria-label={label}
      aria-multiselectable={selectable || undefined} aria-busy={pending > 0 || undefined} data-selecting={picked.size > 0 ? "" : undefined}
      data-scrolls={height === undefined ? undefined : ""} style={{ height, ...style }}
      onScroll={height === undefined ? undefined : (event) => {
        // 每滚过一百像素才重算一次，余量够大，不会露白
        const next = Math.round(event.currentTarget.scrollTop / 100) * 100;
        setScroll(next);
      }}>
      <div className="du-media-album-room" role="presentation" style={{ height: total }}>
        {items.map((item, index) => {
          if (!near(index)) return null;
          const box = boxes[index];
          const checked = picked.has(item.id);
          const name = item.title ?? item.alt;
          const shared = {
            className: "du-media-tile",
            "data-index": index,
            tabIndex: index === current ? 0 : -1,
            onClick: (event: MouseEvent) => press(event, index),
            onKeyDown: (event: KeyboardEvent) => keys(event, index),
            onFocus: () => setActive(index),
          };
          const face = (
            <>
              <img src={item.thumb ?? item.src} alt="" loading={height === undefined ? "lazy" : "eager"} decoding="async" draggable={false} />
              {selectable && <span className="du-media-tile-mark" data-mark="" aria-hidden="true"><Icon name="check" size="sm" /></span>}
              {item.badge && <Badge size="sm" variant="media" className="du-media-badge">{item.badge}</Badge>}
              {item.title && <span className="du-media-tile-name" aria-hidden="true">{item.title}</span>}
            </>
          );
          return (
            <div key={item.id} className="du-media-album-cell" role={selectable ? "presentation" : "listitem"}
              style={{ transform: `translate(${box.x}px, ${box.y}px)`, width: box.width, height: box.height, backgroundColor: item.tint }}>
              {selectable
                ? <div {...shared} role="option" aria-selected={checked} aria-label={name}>{face}</div>
                : onOpen
                  ? <button type="button" {...shared} aria-label={words.openPicture(name)}>{face}</button>
                  : <div {...shared} role="img" aria-label={item.alt}>{face}</div>}
            </div>
          );
        })}
        {Array.from({ length: pending }, (_, index) => {
          const box = boxes[items.length + index];
          return box && (
            <div key={`pending-${index}`} className="du-media-album-cell du-media-album-pending" aria-hidden="true"
              style={{ transform: `translate(${box.x}px, ${box.y}px)`, width: box.width, height: box.height }} />
          );
        })}
      </div>
    </div>
  );
}

export interface FilmstripProps extends RootProps {
  items: readonly PictureItem[];
  /** 当前是第几张，从 0 数起。 */
  index: number;
  onIndexChange: (index: number) => void;
  label?: string;
  /** 缩略图的高，像素。默认 56。 */
  size?: number;
}

/** 一条小图，当前那张始终在视野里。 */
export function Filmstrip({ items, index, onIndexChange, label, size = 56, className, style, ref }: FilmstripProps) {
  const words = useMediaWords();
  const strip = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(strip, ref);
  const started = useRef(false);

  useEffect(() => {
    const list = strip.current;
    const item = list?.querySelectorAll<HTMLElement>("button")[index];
    if (list && item) revealIn(list, item, "x", started.current);
    started.current = true;
  }, [index, items.length]);

  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    const next = event.key === "ArrowLeft" ? index - 1 : event.key === "ArrowRight" ? index + 1
      : event.key === "Home" ? 0 : event.key === "End" ? items.length - 1 : -1;
    if (next < 0 || next >= items.length || next === index) return;
    event.preventDefault();
    onIndexChange(next);
    event.currentTarget.querySelectorAll<HTMLElement>("button")[next]?.focus({ preventScroll: true });
  };

  return (
    <div ref={outer} className={cx("du-media-strip", className)} role="group" aria-label={label ?? words.filmstrip} onKeyDown={keys}
      style={{ "--du-media-strip": `${size}px`, ...style } as CSSProperties}>
      {items.map((item, at) => (
        <button key={item.id} type="button" aria-current={at === index ? "true" : undefined} tabIndex={at === index ? 0 : -1}
          aria-label={`${words.position(at + 1, items.length)}：${item.title ?? item.alt}`} title={item.title} onClick={() => onIndexChange(at)}
          style={{ aspectRatio: Math.min(1.9, Math.max(0.6, item.width / item.height || 1)), backgroundColor: item.tint }}>
          <img src={item.thumb ?? item.src} alt="" loading="lazy" decoding="async" draggable={false} />
        </button>
      ))}
    </div>
  );
}
