import { clamp } from "../foundation/utils.ts";
import type {
  CanvasEdge, CanvasNode, CanvasPort, EdgeShape, Point, Rect, ResizeDirection, Side, Size, Viewport,
} from "./types.ts";

export { clamp };

export const distance = (a: Point, b: Point): number => Math.hypot(a.x - b.x, a.y - b.y);

export const centerOf = (rect: Rect): Point => ({ x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 });

export const rectFromPoints = (a: Point, b: Point): Rect => ({
  x: Math.min(a.x, b.x),
  y: Math.min(a.y, b.y),
  width: Math.abs(a.x - b.x),
  height: Math.abs(a.y - b.y),
});

export const inflate = (rect: Rect, by: number): Rect => ({
  x: rect.x - by,
  y: rect.y - by,
  width: rect.width + by * 2,
  height: rect.height + by * 2,
});

export const sameRect = (a: Rect, b: Rect): boolean =>
  a.x === b.x && a.y === b.y && a.width === b.width && a.height === b.height;

export const intersects = (a: Rect, b: Rect): boolean =>
  a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;

export const containsRect = (outer: Rect, inner: Rect): boolean =>
  inner.x >= outer.x && inner.y >= outer.y
  && inner.x + inner.width <= outer.x + outer.width
  && inner.y + inner.height <= outer.y + outer.height;

export const containsPoint = (rect: Rect, point: Point, pad = 0): boolean =>
  point.x >= rect.x - pad && point.x <= rect.x + rect.width + pad
  && point.y >= rect.y - pad && point.y <= rect.y + rect.height + pad;

export function unionRects(rects: Iterable<Rect>): Rect | null {
  let left = Infinity;
  let top = Infinity;
  let right = -Infinity;
  let bottom = -Infinity;
  for (const rect of rects) {
    left = Math.min(left, rect.x);
    top = Math.min(top, rect.y);
    right = Math.max(right, rect.x + rect.width);
    bottom = Math.max(bottom, rect.y + rect.height);
  }
  return left === Infinity ? null : { x: left, y: top, width: right - left, height: bottom - top };
}

// ---- viewport ----

export const toScreen = (point: Point, viewport: Viewport): Point => ({
  x: point.x * viewport.zoom + viewport.x,
  y: point.y * viewport.zoom + viewport.y,
});

export const toWorld = (point: Point, viewport: Viewport): Point => ({
  x: (point.x - viewport.x) / viewport.zoom,
  y: (point.y - viewport.y) / viewport.zoom,
});

export const visibleRect = (viewport: Viewport, size: Size): Rect => ({
  x: -viewport.x / viewport.zoom,
  y: -viewport.y / viewport.zoom,
  width: size.width / viewport.zoom,
  height: size.height / viewport.zoom,
});

/** 缩放时让 around（画布内像素）底下的内容保持不动。 */
export function zoomAround(viewport: Viewport, zoom: number, around: Point): Viewport {
  const ratio = zoom / viewport.zoom;
  return { zoom, x: around.x - (around.x - viewport.x) * ratio, y: around.y - (around.y - viewport.y) * ratio };
}

export function fitRect(
  rect: Rect, size: Size, { padding = 56, min = 0.1, max = 1.25 }: { padding?: number; min?: number; max?: number } = {},
): Viewport {
  // A small canvas gives up its padding before its content.
  const inset = Math.min(padding, size.width / 6, size.height / 6);
  const zoom = clamp(
    Math.min((size.width - inset * 2) / Math.max(rect.width, 1), (size.height - inset * 2) / Math.max(rect.height, 1)),
    min, max,
  );
  const center = centerOf(rect);
  return { zoom, x: size.width / 2 - center.x * zoom, y: size.height / 2 - center.y * zoom };
}

/** 移动最少的距离，让 rect 完整露出来；已经看得见就原样返回。 */
export function panInto(rect: Rect, viewport: Viewport, size: Size, margin = 32): Viewport {
  const at = toScreen(rect, viewport);
  const width = rect.width * viewport.zoom;
  const height = rect.height * viewport.zoom;
  const shift = (start: number, length: number, room: number): number => {
    if (length + margin * 2 > room) return start > margin || start + length < room - margin ? margin - start : 0;
    if (start < margin) return margin - start;
    if (start + length > room - margin) return room - margin - start - length;
    return 0;
  };
  const dx = shift(at.x, width, size.width);
  const dy = shift(at.y, height, size.height);
  return dx || dy ? { ...viewport, x: viewport.x + dx, y: viewport.y + dy } : viewport;
}

// ---- resize ----

export function resizeRect(
  rect: Rect, direction: ResizeDirection, dx: number, dy: number,
  { min, ratio = false, center = false }: { min: Size; ratio?: boolean; center?: boolean },
): Rect {
  const west = direction.includes("w");
  const east = direction.includes("e");
  const north = direction.includes("n");
  const south = direction.includes("s");
  const spread = center ? 2 : 1;
  let width = Math.max(min.width, rect.width + (east ? dx : west ? -dx : 0) * spread);
  let height = Math.max(min.height, rect.height + (south ? dy : north ? -dy : 0) * spread);
  if (ratio && rect.width > 0 && rect.height > 0) {
    const scaleX = width / rect.width;
    const scaleY = height / rect.height;
    const corner = (west || east) && (north || south);
    const wanted = corner ? Math.max(scaleX, scaleY) : west || east ? scaleX : scaleY;
    const scale = Math.max(wanted, min.width / rect.width, min.height / rect.height);
    width = rect.width * scale;
    height = rect.height * scale;
  }
  const x = center ? rect.x + (rect.width - width) / 2
    : west ? rect.x + rect.width - width
      : east ? rect.x : rect.x + (rect.width - width) / 2;
  const y = center ? rect.y + (rect.height - height) / 2
    : north ? rect.y + rect.height - height
      : south ? rect.y : rect.y + (rect.height - height) / 2;
  return { x, y, width, height };
}

// ---- ports and edges ----

export const sidePorts: readonly CanvasPort[] = [
  { id: "top", side: "top" },
  { id: "right", side: "right" },
  { id: "bottom", side: "bottom" },
  { id: "left", side: "left" },
];

export const portsOf = (node: CanvasNode): readonly CanvasPort[] => node.ports ?? sidePorts;

const normals: Readonly<Record<Side, Point>> = {
  top: { x: 0, y: -1 },
  right: { x: 1, y: 0 },
  bottom: { x: 0, y: 1 },
  left: { x: -1, y: 0 },
};

const opposite: Readonly<Record<Side, Side>> = { top: "bottom", right: "left", bottom: "top", left: "right" };

export const normalOf = (side: Side): Point => normals[side];

export const oppositeSide = (side: Side): Side => opposite[side];

export function portPoint(rect: Rect, port: CanvasPort): Point {
  const along = port.offset ?? 0.5;
  switch (port.side) {
    case "top": return { x: rect.x + rect.width * along, y: rect.y };
    case "bottom": return { x: rect.x + rect.width * along, y: rect.y + rect.height };
    case "left": return { x: rect.x, y: rect.y + rect.height * along };
    case "right": return { x: rect.x + rect.width, y: rect.y + rect.height * along };
  }
}

export interface Anchor {
  point: Point;
  side: Side;
}

const awayPenalty = 140;

const facing = (point: Point, side: Side, toward: Point): number => {
  const normal = normals[side];
  return normal.x * (toward.x - point.x) + normal.y * (toward.y - point.y);
};

/** 从节点出发、朝着某一点的那个端点。 */
export function anchorToward(node: CanvasNode, rect: Rect, port: string | undefined, toward: Point): Anchor {
  const ports = portsOf(node);
  const named = port === undefined ? undefined : ports.find((item) => item.id === port);
  if (named) return { point: portPoint(rect, named), side: named.side };
  let best: Anchor | null = null;
  let bestCost = Infinity;
  for (const item of ports.length > 0 ? ports : sidePorts) {
    const point = portPoint(rect, item);
    const cost = distance(point, toward) + (facing(point, item.side, toward) < 0 ? awayPenalty : 0);
    if (cost < bestCost) {
      best = { point, side: item.side };
      bestCost = cost;
    }
  }
  return best ?? { point: centerOf(rect), side: "right" };
}

export function nearestPort(node: CanvasNode, rect: Rect, point: Point, reach: number, use: "in" | "out"): CanvasPort | null {
  let best: CanvasPort | null = null;
  let bestDistance = reach;
  for (const port of portsOf(node)) {
    if (port.accepts && port.accepts !== "both" && port.accepts !== use) continue;
    const away = distance(portPoint(rect, port), point);
    if (away <= bestDistance) {
      best = port;
      bestDistance = away;
    }
  }
  return best;
}

const usable = (node: CanvasNode, wanted: string | undefined, use: "in" | "out"): readonly CanvasPort[] => {
  const ports = portsOf(node);
  const named = wanted === undefined ? undefined : ports.find((port) => port.id === wanted);
  if (named) return [named];
  const open = ports.filter((port) => !port.accepts || port.accepts === "both" || port.accepts === use);
  return open.length > 0 ? open : sidePorts;
};

export function edgeAnchors(
  edge: CanvasEdge, source: CanvasNode, sourceRect: Rect, target: CanvasNode, targetRect: Rect,
): [Anchor, Anchor] {
  if (source.id === target.id && edge.sourcePort === undefined && edge.targetPort === undefined) {
    return [
      { point: portPoint(sourceRect, sidePorts[1]), side: "right" },
      { point: portPoint(sourceRect, sidePorts[0]), side: "top" },
    ];
  }
  let best: [Anchor, Anchor] | null = null;
  let bestCost = Infinity;
  for (const from of usable(source, edge.sourcePort, "out")) {
    const a = portPoint(sourceRect, from);
    for (const to of usable(target, edge.targetPort, "in")) {
      const b = portPoint(targetRect, to);
      const cost = distance(a, b)
        + (facing(a, from.side, b) < 0 ? awayPenalty : 0)
        + (facing(b, to.side, a) < 0 ? awayPenalty : 0);
      if (cost < bestCost) {
        best = [{ point: a, side: from.side }, { point: b, side: to.side }];
        bestCost = cost;
      }
    }
  }
  return best ?? [{ point: centerOf(sourceRect), side: "right" }, { point: centerOf(targetRect), side: "left" }];
}

const round = (value: number): number => Math.round(value * 100) / 100;

const at = (point: Point): string => `${round(point.x)} ${round(point.y)}`;

const push = (point: Point, side: Side, by: number): Point => ({
  x: point.x + normals[side].x * by,
  y: point.y + normals[side].y * by,
});

const flip = (point: Point): Point => ({ x: point.y, y: point.x });

const flipSide: Readonly<Record<Side, Side>> = { top: "left", left: "top", bottom: "right", right: "bottom" };

const horizontal = (side: Side): boolean => side === "left" || side === "right";

/** 直角折线经过的点，首尾就是两个端点。 */
export function stepPoints(source: Anchor, target: Anchor, gap = 22): Point[] {
  if (!horizontal(source.side)) {
    return stepPoints(
      { point: flip(source.point), side: flipSide[source.side] },
      { point: flip(target.point), side: flipSide[target.side] },
      gap,
    ).map(flip);
  }
  const s = source.point;
  const t = target.point;
  const out = normals[source.side].x;
  const s1 = push(s, source.side, gap);
  const t1 = push(t, target.side, gap);
  if (horizontal(target.side)) {
    if (normals[target.side].x === out) {
      const x = out > 0 ? Math.max(s1.x, t1.x) : Math.min(s1.x, t1.x);
      return [s, { x, y: s.y }, { x, y: t.y }, t];
    }
    if ((t1.x - s1.x) * out >= 0) {
      if (Math.abs(s.y - t.y) < 0.5) return [s, t];
      const x = (s1.x + t1.x) / 2;
      return [s, { x, y: s.y }, { x, y: t.y }, t];
    }
    const y = (s.y + t.y) / 2;
    return [s, s1, { x: s1.x, y }, { x: t1.x, y }, t1, t];
  }
  if ((t.x - s.x) * out > 0 && (s.y - t.y) * normals[target.side].y > 0) return [s, { x: t.x, y: s.y }, t];
  return [s, s1, { x: s1.x, y: t1.y }, t1, t];
}

function roundedPath(points: readonly Point[], radius: number): string {
  let path = `M ${at(points[0])}`;
  for (let i = 1; i < points.length - 1; i += 1) {
    const before = points[i - 1];
    const corner = points[i];
    const after = points[i + 1];
    const r = Math.min(radius, distance(before, corner) / 2, distance(corner, after) / 2);
    const toward = (from: Point, to: Point): Point => {
      const length = distance(from, to) || 1;
      return { x: from.x + ((to.x - from.x) / length) * r, y: from.y + ((to.y - from.y) / length) * r };
    };
    path += ` L ${at(toward(corner, before))} Q ${at(corner)} ${at(toward(corner, after))}`;
  }
  return `${path} L ${at(points[points.length - 1])}`;
}

function halfway(points: readonly Point[]): Point {
  let total = 0;
  for (let i = 1; i < points.length; i += 1) total += distance(points[i - 1], points[i]);
  let left = total / 2;
  for (let i = 1; i < points.length; i += 1) {
    const length = distance(points[i - 1], points[i]);
    if (left <= length && length > 0) {
      const t = left / length;
      return {
        x: points[i - 1].x + (points[i].x - points[i - 1].x) * t,
        y: points[i - 1].y + (points[i].y - points[i - 1].y) * t,
      };
    }
    left -= length;
  }
  return points[0];
}

export interface EdgeGeometry {
  path: string;
  arrows: string;
  source: Point;
  target: Point;
  middle: Point;
}

function chevron(tip: Point, into: Point, size: number): string {
  const back = { x: tip.x - into.x * size, y: tip.y - into.y * size };
  const wing = size * 0.58;
  return `M ${at({ x: back.x - into.y * wing, y: back.y + into.x * wing })} L ${at(tip)} L ${at({ x: back.x + into.y * wing, y: back.y - into.x * wing })}`;
}

export function edgeGeometry(
  source: Anchor, target: Anchor, shape: EdgeShape, arrow: NonNullable<CanvasEdge["arrow"]>, weight = 1.5,
): EdgeGeometry {
  const atStart = arrow === "start" || arrow === "both";
  const atEnd = arrow === "end" || arrow === "both";
  // The tip stands a hair outside the node so it is not swallowed by the border.
  const s: Anchor = { side: source.side, point: atStart ? push(source.point, source.side, 3) : source.point };
  const t: Anchor = { side: target.side, point: atEnd ? push(target.point, target.side, 3) : target.point };
  let path: string;
  let middle: Point;
  let intoTarget: Point = { x: -normals[t.side].x, y: -normals[t.side].y };
  let intoSource: Point = { x: -normals[s.side].x, y: -normals[s.side].y };
  if (shape === "straight") {
    const length = distance(s.point, t.point) || 1;
    intoTarget = { x: (t.point.x - s.point.x) / length, y: (t.point.y - s.point.y) / length };
    intoSource = { x: -intoTarget.x, y: -intoTarget.y };
    path = `M ${at(s.point)} L ${at(t.point)}`;
    middle = { x: (s.point.x + t.point.x) / 2, y: (s.point.y + t.point.y) / 2 };
  } else if (shape === "step") {
    const points = stepPoints(s, t);
    path = roundedPath(points, 9);
    middle = halfway(points);
  } else {
    const reach = clamp(distance(s.point, t.point) * 0.42, 26, 190);
    const c1 = push(s.point, s.side, reach);
    const c2 = push(t.point, t.side, reach);
    path = `M ${at(s.point)} C ${at(c1)} ${at(c2)} ${at(t.point)}`;
    middle = {
      x: (s.point.x + 3 * c1.x + 3 * c2.x + t.point.x) / 8,
      y: (s.point.y + 3 * c1.y + 3 * c2.y + t.point.y) / 8,
    };
  }
  const size = 6 + weight * 1.2;
  const arrows = [
    atEnd ? chevron(t.point, intoTarget, size) : "",
    atStart ? chevron(s.point, intoSource, size) : "",
  ].filter(Boolean).join(" ");
  return { path, arrows, source: s.point, target: t.point, middle };
}

// ---- keyboard travel ----

export type Direction = "up" | "right" | "down" | "left";

/** 朝一个方向走，最近的那一个；斜得太远的让位给正前方的。 */
export function nearestInDirection(
  from: Rect, candidates: Iterable<readonly [string, Rect]>, direction: Direction,
): string | null {
  const start = centerOf(from);
  let best: string | null = null;
  let bestCost = Infinity;
  for (const [id, rect] of candidates) {
    const end = centerOf(rect);
    const dx = end.x - start.x;
    const dy = end.y - start.y;
    const ahead = direction === "right" ? dx : direction === "left" ? -dx : direction === "down" ? dy : -dy;
    const aside = Math.abs(direction === "left" || direction === "right" ? dy : dx);
    if (ahead <= 1) continue;
    const cost = ahead + aside * 2.2;
    if (cost < bestCost) {
      best = id;
      bestCost = cost;
    }
  }
  return best;
}

// ---- ink ----

/** 去掉几乎在一条直线上的点（Ramer–Douglas–Peucker）。 */
export function simplify(points: readonly Point[], tolerance: number): Point[] {
  if (points.length < 3) return [...points];
  const keep = new Set<number>([0, points.length - 1]);
  const spans: [number, number][] = [[0, points.length - 1]];
  while (spans.length > 0) {
    const [first, last] = spans.pop()!;
    const a = points[first];
    const b = points[last];
    const length = distance(a, b);
    let far = -1;
    let farthest = tolerance;
    for (let i = first + 1; i < last; i += 1) {
      const p = points[i];
      const away = length === 0
        ? distance(a, p)
        : Math.abs((b.x - a.x) * (a.y - p.y) - (a.x - p.x) * (b.y - a.y)) / length;
      if (away > farthest) {
        far = i;
        farthest = away;
      }
    }
    if (far > 0) {
      keep.add(far);
      spans.push([first, far], [far, last]);
    }
  }
  return points.filter((_, index) => keep.has(index));
}

/** 过各点中段的平滑笔迹。 */
export function smoothPath(points: readonly Point[]): string {
  if (points.length === 0) return "";
  if (points.length === 1) return `M ${at(points[0])} l 0.01 0`;
  let path = `M ${at(points[0])}`;
  for (let i = 1; i < points.length - 1; i += 1) {
    const middle = { x: (points[i].x + points[i + 1].x) / 2, y: (points[i].y + points[i + 1].y) / 2 };
    path += ` Q ${at(points[i])} ${at(middle)}`;
  }
  return `${path} L ${at(points[points.length - 1])}`;
}
