import type { Axis, Rect, ResizeDirection } from "./types.ts";

/** 对齐参考线。axis 为 x 时是一条竖线，position 是它的横坐标。 */
export interface SnapGuide {
  axis: Axis;
  position: number;
  from: number;
  to: number;
}

/** 等距标记：一段间隔，画在 at 这条线上。 */
export interface SnapGap {
  axis: Axis;
  from: number;
  to: number;
  at: number;
}

export interface SnapResult {
  dx: number;
  dy: number;
  guides: SnapGuide[];
  gaps: SnapGap[];
}

interface Span {
  start: number;
  end: number;
  crossStart: number;
  crossEnd: number;
}

const spanOf = (rect: Rect, axis: Axis): Span => axis === "x"
  ? { start: rect.x, end: rect.x + rect.width, crossStart: rect.y, crossEnd: rect.y + rect.height }
  : { start: rect.y, end: rect.y + rect.height, crossStart: rect.x, crossEnd: rect.x + rect.width };

const lines = (span: Span): number[] => [span.start, (span.start + span.end) / 2, span.end];

function closest(own: readonly number[], others: readonly Span[], threshold: number): number | null {
  let best: number | null = null;
  for (const other of others) {
    for (const line of lines(other)) {
      for (const mine of own) {
        const delta = line - mine;
        if (Math.abs(delta) <= threshold && (best === null || Math.abs(delta) < Math.abs(best))) best = delta;
      }
    }
  }
  return best;
}

function guidesAt(axis: Axis, own: readonly number[], moving: Span, others: readonly Span[]): SnapGuide[] {
  const found = new Map<number, SnapGuide>();
  for (const other of others) {
    for (const line of lines(other)) {
      if (!own.some((mine) => Math.abs(mine - line) < 0.5)) continue;
      const key = Math.round(line * 2);
      const guide = found.get(key) ?? { axis, position: line, from: moving.crossStart, to: moving.crossEnd };
      guide.from = Math.min(guide.from, other.crossStart);
      guide.to = Math.max(guide.to, other.crossEnd);
      found.set(key, guide);
    }
  }
  return [...found.values()];
}

interface Spacing {
  delta: number;
  gaps: [number, number][];
}

/** 与左右（或上下）邻居间隔相等的位置。 */
function spacing(moving: Span, others: readonly Span[], threshold: number): Spacing | null {
  const row = others.filter((other) => other.crossStart < moving.crossEnd && moving.crossStart < other.crossEnd);
  const length = moving.end - moving.start;
  const middle = (moving.start + moving.end) / 2;
  const before = row.filter((span) => (span.start + span.end) / 2 < middle).sort((a, b) => b.end - a.end);
  const after = row.filter((span) => (span.start + span.end) / 2 >= middle).sort((a, b) => a.start - b.start);
  const options: Spacing[] = [];
  const offer = (start: number, gaps: [number, number][]) => {
    const delta = start - moving.start;
    if (Math.abs(delta) <= threshold && gaps.every(([from, to]) => to - from > 1)) options.push({ delta, gaps });
  };
  if (before.length > 0 && after.length > 0) {
    const start = (before[0].end + after[0].start - length) / 2;
    offer(start, [[before[0].end, start], [start + length, after[0].start]]);
  }
  if (before.length > 1) {
    const gap = before[0].start - before[1].end;
    const start = before[0].end + gap;
    offer(start, [[before[1].end, before[0].start], [before[0].end, start]]);
  }
  if (after.length > 1) {
    const gap = after[1].start - after[0].end;
    const start = after[0].start - gap - length;
    offer(start, [[start + length, after[0].start], [after[0].end, after[1].start]]);
  }
  options.sort((a, b) => Math.abs(a.delta) - Math.abs(b.delta));
  return options[0] ?? null;
}

export function snapMove(moving: Rect, others: readonly Rect[], threshold: number, grid: number | null = null): SnapResult {
  const result: SnapResult = { dx: 0, dy: 0, guides: [], gaps: [] };
  for (const axis of ["x", "y"] as const) {
    const own = spanOf(moving, axis);
    const spans = others.map((other) => spanOf(other, axis));
    const aligned = closest(lines(own), spans, threshold);
    const even = spacing(own, spans, threshold);
    let delta = 0;
    if (aligned !== null && (even === null || Math.abs(aligned) <= Math.abs(even.delta))) {
      delta = aligned;
    } else if (even !== null) {
      delta = even.delta;
      const cross = (own.crossStart + own.crossEnd) / 2;
      result.gaps.push(...even.gaps.map(([from, to]) => ({ axis, from, to, at: cross })));
    } else if (grid) {
      delta = Math.round(own.start / grid) * grid - own.start;
    }
    if (axis === "x") result.dx = delta;
    else result.dy = delta;
  }
  const placed: Rect = { ...moving, x: moving.x + result.dx, y: moving.y + result.dy };
  for (const axis of ["x", "y"] as const) {
    const own = spanOf(placed, axis);
    result.guides.push(...guidesAt(axis, lines(own), own, others.map((other) => spanOf(other, axis))));
  }
  return result;
}

/** 只吸附正在拖的那条边；返回要补上的位移。 */
export function snapResize(
  rect: Rect, direction: ResizeDirection, others: readonly Rect[], threshold: number, grid: number | null = null,
): SnapResult {
  const result: SnapResult = { dx: 0, dy: 0, guides: [], gaps: [] };
  for (const axis of ["x", "y"] as const) {
    const low = axis === "x" ? "w" : "n";
    const high = axis === "x" ? "e" : "s";
    if (!direction.includes(low) && !direction.includes(high)) continue;
    const own = spanOf(rect, axis);
    const edge = direction.includes(low) ? own.start : own.end;
    const spans = others.map((other) => spanOf(other, axis));
    const delta = closest([edge], spans, threshold) ?? (grid ? Math.round(edge / grid) * grid - edge : 0);
    if (axis === "x") result.dx = delta;
    else result.dy = delta;
    result.guides.push(...guidesAt(axis, [edge + delta], own, spans));
  }
  return result;
}
