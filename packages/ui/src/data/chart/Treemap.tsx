import { use, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { formatNumber, formatPercent } from "../core/format.ts";
import { colorOf, type DataColor } from "../core/palette.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import { ChartTable, ChartViewContext, useChartWidth } from "./Frame.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export interface TreeNode { key: string; name: string; /** 有下级时可以不给，按下级合计。 */ value?: number; note?: string; color?: DataColor; children?: readonly TreeNode[] }

export interface TreemapProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  nodes: readonly TreeNode[];
  height?: number;
  format?: (value: number) => string;
  /** 走进了哪几层，由键组成。 */
  path?: readonly string[];
  onPathChange?: (path: readonly string[]) => void;
  /** 点到没有下级的一块。 */
  onLeafOpen?: (node: TreeNode, path: readonly string[]) => void;
}

export const weigh = (node: TreeNode): number => node.value ?? (node.children ?? []).reduce((sum, child) => sum + weigh(child), 0);

export interface Tile<T> { item: T; x: number; y: number; width: number; height: number }

/** 把面积切成尽量接近正方形的块。 */
export function squarify<T>(items: readonly { item: T; value: number }[], width: number, height: number): Tile<T>[] {
  const list = items.filter((one) => one.value > 0).sort((a, b) => b.value - a.value);
  const total = list.reduce((sum, one) => sum + one.value, 0);
  const tiles: Tile<T>[] = [];
  if (!total || width <= 0 || height <= 0) return tiles;
  const unit = (width * height) / total;
  let x = 0, y = 0, w = width, h = height, at = 0;
  const worst = (sum: number, big: number, small: number, side: number) => Math.max((side * side * big) / (sum * sum), (sum * sum) / (side * side * small));
  while (at < list.length) {
    const side = Math.min(w, h);
    let end = at, sum = 0, ratio = Infinity;
    while (end < list.length) {
      const next = sum + list[end]!.value * unit;
      const grade = worst(next, list[at]!.value * unit, list[end]!.value * unit, side);
      if (grade > ratio) break;
      ratio = grade; sum = next; end++;
    }
    const thick = sum / side;
    let along = 0;
    for (const one of list.slice(at, end)) {
      const long = (one.value * unit) / thick;
      tiles.push(w >= h ? { item: one.item, x, y: y + along, width: thick, height: long } : { item: one.item, x: x + along, y, width: long, height: thick });
      along += long;
    }
    if (w >= h) { x += thick; w -= thick; } else { y += thick; h -= thick; }
    at = end;
  }
  return tiles;
}

/** 占用的构成，能一层层走进去。回车进入，退格返回上一级。 */
export function Treemap({ label, nodes, height = 280, format, path: givenPath, onPathChange, onLeafOpen, className, style }: TreemapProps) {
  const w = useDataWords();
  const view = use(ChartViewContext);
  const [width, measure] = useChartWidth();
  const board = useRef<HTMLDivElement>(null);
  const [path, setPath] = useControlled<readonly string[]>(givenPath, [], onPathChange);
  const [way, setWay] = useState<"in" | "out">("in");
  const trail: TreeNode[] = [];
  let level = nodes;
  for (const key of path) { const node = level.find((item) => item.key === key); if (!node?.children) break; trail.push(node); level = node.children; }
  const total = level.reduce((sum, node) => sum + weigh(node), 0);
  const say = (value: number) => format?.(value) ?? formatNumber(value, {}, w.locale);
  const tiles = useMemo(() => squarify(level.map((item) => ({ item, value: weigh(item) })), width, height), [level, width, height]);
  // 走进去之后沿用上一层的颜色，知道自己还在哪一块里。
  const root = trail[0], tint = (node: TreeNode) => colorOf(root ? root.color : node.color, root ? nodes.indexOf(root) : nodes.indexOf(node));

  const climb = (depth: number) => { setWay("out"); setPath(path.slice(0, depth)); requestAnimationFrame(() => board.current?.querySelector<HTMLElement>("button")?.focus({ preventScroll: true })); };
  const enter = (node: TreeNode) => {
    if (node.children?.length) { setWay("in"); setPath([...path, node.key]); requestAnimationFrame(() => board.current?.querySelector<HTMLElement>("button")?.focus({ preventScroll: true })); }
    else onLeafOpen?.(node, path);
  };
  /* 方向键去那个方向上最近的一块，而不是次序上的下一块。 */
  const keyed = (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event)) return;
    if ((event.key === "Backspace" || event.key === "Escape") && trail.length) { event.preventDefault(); event.stopPropagation(); climb(trail.length - 1); return; }
    const way = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[event.key];
    const now = (event.target as HTMLElement).closest<HTMLElement>("[data-tile]");
    if (!way || !now) return;
    event.preventDefault();
    const from = now.getBoundingClientRect(), [dx, dy] = way as [number, number];
    const middle = (box: DOMRect) => [box.left + box.width / 2, box.top + box.height / 2] as const;
    const [fx, fy] = middle(from);
    let best: HTMLElement | null = null, least = Infinity;
    for (const other of board.current?.querySelectorAll<HTMLElement>("[data-tile]") ?? []) {
      if (other === now) continue;
      const box = other.getBoundingClientRect(), [ox, oy] = middle(box);
      const ahead = dx ? (dx > 0 ? box.left - from.right : from.left - box.right) : dy > 0 ? box.top - from.bottom : from.top - box.bottom;
      if (ahead < -4) continue;
      const cost = Math.max(0, ahead) + Math.abs(dx ? oy - fy : ox - fx);
      if (cost < least) { least = cost; best = other; }
    }
    best?.focus();
  };

  if (!nodes.length) return <DataNotice style={style} kind="empty" small description="" title={w.noData} />;
  return <figure style={style} className={cx("du-data-treemap", className)} aria-label={label}>
    <nav className="du-data-treemap-trail" aria-label={w.trail}>
      {[{ name: label, depth: 0 }, ...trail.map((node, index) => ({ name: node.name, depth: index + 1 }))].map((item, index, all) => <span key={item.depth}>{index > 0 && <Icon name="chevronRight" size="xs" />}
        {index === all.length - 1 ? <strong>{item.name}</strong> : <button type="button" onClick={() => climb(item.depth)}>{item.name}</button>}</span>)}
      <span className="du-data-treemap-total">{say(total)}</span>
    </nav>
    {view === "table" ? <ChartTable label={label} data={{ head: [w.category, w.values, w.share], rows: level.map((node) => [node.name, say(weigh(node)), formatPercent(weigh(node) / (total || 1), {}, w.locale)]) }} />
      : <div ref={measure} className="du-data-treemap-board" style={{ height }}>
        <div ref={board} key={path.join("/")} data-way={way} onKeyDown={keyed}>{tiles.map(({ item, x, y, width: wide, height: tall }, index) => {
          const share = formatPercent(weigh(item) / total, { digits: 0 }, w.locale), roomy = wide > 64 && tall > 40;
          return <button key={item.key} type="button" data-tile="" tabIndex={index === 0 ? 0 : -1} style={{ left: x, top: y, width: wide, height: tall, "--_tint": tint(item), "--_depth": `${Math.round(30 - (index / Math.max(1, tiles.length)) * 16)}%` } as CSSProperties}
            aria-label={`${item.name}，${say(weigh(item))}，${share}`} title={roomy ? undefined : `${item.name} · ${say(weigh(item))}`} onClick={() => enter(item)}>
            {wide > 34 && tall > 22 && <span><strong>{item.name}</strong>{roomy && <small>{say(weigh(item))} · {share}</small>}{roomy && tall > 74 && item.note && <em>{item.note}</em>}</span>}
            {item.children?.length && roomy ? <Icon name="chevronRight" size="sm" /> : null}
          </button>;
        })}</div>
      </div>}
  </figure>;
}
