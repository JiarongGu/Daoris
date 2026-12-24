import { clamp, moveCrop } from "../base.ts";
import type { CaptureTarget, Point, Rect, Size } from "../types.ts";

/** 两个角之间的框，收在边界里，取整到像素。 */
export function rectBetween(from: Point, to: Point, bounds: Size): Rect {
  const at = (value: number, most: number) => clamp(Math.round(value), 0, most);
  const [left, right] = [at(Math.min(from.x, to.x), bounds.width), at(Math.max(from.x, to.x), bounds.width)];
  const [top, bottom] = [at(Math.min(from.y, to.y), bounds.height), at(Math.max(from.y, to.y), bounds.height)];
  return { x: left, y: top, width: right - left, height: bottom - top };
}

export const contains = (rect: Rect, point: Point): boolean =>
  point.x >= rect.x && point.y >= rect.y && point.x < rect.x + rect.width && point.y < rect.y + rect.height;

const shared = (a: Rect, b: Rect): number =>
  Math.max(0, Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x)) * Math.max(0, Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y));

/** 指针下面最前面的那一个。targets 从前到后排。 */
export const targetAt = (point: Point, targets: readonly CaptureTarget[]): CaptureTarget | undefined =>
  targets.find((target) => target.rect && !target.minimized && contains(target.rect, point));

/** 框主要落在哪个窗口：前面的先占，后面的只算露出来的机会。不到四成就不算。 */
export function mostlyIn(rect: Rect, targets: readonly CaptureTarget[]): CaptureTarget | undefined {
  const area = rect.width * rect.height;
  if (area <= 0) return undefined;
  return targets.find((target) => target.kind === "window" && target.rect && !target.minimized && shared(rect, target.rect) / area >= 0.4);
}

/** 把窗口的框裁到桌面以内，有的窗口会伸出屏幕。 */
export function within(rect: Rect, bounds: Size): Rect {
  return rectBetween({ x: rect.x, y: rect.y }, { x: rect.x + rect.width, y: rect.y + rect.height }, bounds);
}

/** 用键盘挪动或从右下角改大小，结果不越界，也不小于 least。 */
export function nudge(rect: Rect, dx: number, dy: number, resize: boolean, bounds: Size, least: number): Rect {
  if (!resize) return moveCrop(rect, dx, dy, bounds);
  return {
    ...rect,
    width: clamp(rect.width + dx, Math.min(least, bounds.width - rect.x), bounds.width - rect.x),
    height: clamp(rect.height + dy, Math.min(least, bounds.height - rect.y), bounds.height - rect.y),
  };
}
