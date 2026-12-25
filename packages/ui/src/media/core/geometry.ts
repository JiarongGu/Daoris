import { clamp } from "../../foundation/utils.ts";
import type { Point, Rect, Size } from "./types.ts";

export { clamp } from "../../foundation/utils.ts";

/** 缩放视图。zoom 为 1 时一个图片像素对一个屏幕像素；x、y 是图心离框心的距离。 */
export interface ZoomView extends Point {
  zoom: number;
}

/** 把内容整个放进框里要缩到多少。默认不放大小图。 */
export function fitZoom(content: Size, frame: Size, enlarge = false): number {
  if (content.width <= 0 || content.height <= 0 || frame.width <= 0 || frame.height <= 0) return 0;
  const zoom = Math.min(frame.width / content.width, frame.height / content.height);
  return enlarge ? zoom : Math.min(zoom, 1);
}

/** 改变缩放，同时让 point 下面的那一点留在原处。point 从框心量起。 */
export function zoomAt(view: ZoomView, zoom: number, point: Point): ZoomView {
  if (view.zoom <= 0) return { zoom, x: 0, y: 0 };
  const change = zoom / view.zoom;
  return { zoom, x: point.x - (point.x - view.x) * change, y: point.y - (point.y - view.y) * change };
}

/** 图比框大时不许拖出空边；比框小的方向始终居中。 */
export function clampView(view: ZoomView, content: Size, frame: Size): ZoomView {
  const roomX = Math.max(0, (content.width * view.zoom - frame.width) / 2);
  const roomY = Math.max(0, (content.height * view.zoom - frame.height) / 2);
  return { zoom: view.zoom, x: clamp(view.x, -roomX, roomX), y: clamp(view.y, -roomY, roomY) };
}

/** 每转一次是顺时针九十度；奇数次时长宽对调。 */
export const turned = (size: Size, turns: number): Size =>
  turns % 2 === 0 ? size : { width: size.height, height: size.width };

/* ---------- 裁剪 ---------- */

export type CropHandle = "n" | "s" | "e" | "w" | "ne" | "nw" | "se" | "sw";

export function moveCrop(rect: Rect, dx: number, dy: number, bounds: Size): Rect {
  return {
    ...rect,
    x: clamp(rect.x + dx, 0, Math.max(0, bounds.width - rect.width)),
    y: clamp(rect.y + dy, 0, Math.max(0, bounds.height - rect.height)),
  };
}

/** 拖一个把手。锁定比例时，对边或对角不动，框不会越出图外。 */
export function resizeCrop(
  start: Rect, handle: CropHandle, dx: number, dy: number, bounds: Size, ratio?: number, least = 16,
): Rect {
  const west = handle.includes("w");
  const east = handle.includes("e");
  const north = handle.includes("n");
  const south = handle.includes("s");
  const right = start.x + start.width;
  const bottom = start.y + start.height;
  const small = Math.min(least, start.width, start.height);

  if (!ratio) {
    const x = west ? clamp(start.x + dx, 0, right - small) : start.x;
    const y = north ? clamp(start.y + dy, 0, bottom - small) : start.y;
    const far = east ? clamp(right + dx, start.x + small, bounds.width) : right;
    const low = south ? clamp(bottom + dy, start.y + small, bounds.height) : bottom;
    return { x, y, width: far - x, height: low - y };
  }

  const middleX = start.x + start.width / 2;
  const middleY = start.y + start.height / 2;
  const roomX = west ? right : east ? bounds.width - start.x : 2 * Math.min(middleX, bounds.width - middleX);
  const roomY = north ? bottom : south ? bounds.height - start.y : 2 * Math.min(middleY, bounds.height - middleY);
  const wantX = start.width + (east ? dx : west ? -dx : 0);
  const wantY = start.height + (south ? dy : north ? -dy : 0);
  const sideways = east || west;
  const upright = north || south;
  const want = sideways && upright ? Math.max(wantX, wantY * ratio) : sideways ? wantX : wantY * ratio;
  const most = Math.min(roomX, roomY * ratio);
  const width = clamp(want, Math.min(most, Math.max(small, small * ratio)), most);
  const height = width / ratio;
  return {
    x: west ? right - width : east ? start.x : middleX - width / 2,
    y: north ? bottom - height : south ? start.y : middleY - height / 2,
    width,
    height,
  };
}

/** 换一个比例：尽量保住面积和中心，再收进图内。 */
export function reshapeCrop(rect: Rect, ratio: number | undefined, bounds: Size): Rect {
  if (!ratio) return rect;
  const area = rect.width * rect.height;
  const width = Math.min(Math.sqrt(area * ratio), bounds.width, bounds.height * ratio);
  const height = width / ratio;
  const next = { x: rect.x + (rect.width - width) / 2, y: rect.y + (rect.height - height) / 2, width, height };
  return moveCrop(next, 0, 0, bounds);
}

/** 图里能放下的最大的框，居中。 */
export function largestCrop(bounds: Size, ratio?: number, share = 1): Rect {
  const wide = ratio ? Math.min(bounds.width, bounds.height * ratio) : bounds.width;
  const width = wide * share;
  const height = (ratio ? wide / ratio : bounds.height) * share;
  return { x: (bounds.width - width) / 2, y: (bounds.height - height) / 2, width, height };
}

/** 校正倾斜后要放大多少，四角才不露白。angle 是角度。 */
export function coverScale(size: Size, angle: number): number {
  const turn = Math.abs(angle) * Math.PI / 180;
  if (!turn || !size.width || !size.height) return 1;
  return Math.cos(turn) + Math.sin(turn) * Math.max(size.width / size.height, size.height / size.width);
}

/* ---------- 相册排布 ---------- */

export type AlbumLayout = "justified" | "masonry" | "grid";

/** ratios 是每张图的宽高比；target 是行高（justified）或最小列宽（其余两种）。 */
export function arrange(
  ratios: readonly number[], width: number, layout: AlbumLayout, target: number, gap: number,
): { boxes: Rect[]; height: number } {
  if (width <= 0 || !ratios.length) return { boxes: [], height: 0 };
  return layout === "justified" ? justify(ratios, width, target, gap) : stack(ratios, width, layout, target, gap);
}

function justify(ratios: readonly number[], width: number, target: number, gap: number) {
  const boxes: Rect[] = [];
  let y = 0;
  let from = 0;
  const lay = (to: number, height: number) => {
    let x = 0;
    for (let index = from; index < to; index += 1) {
      const wide = ratios[index] * height;
      boxes.push({ x, y, width: wide, height });
      x += wide + gap;
    }
    y += height + gap;
    from = to;
  };
  const heightOf = (sum: number, count: number) => (width - gap * (count - 1)) / sum;
  let sum = 0;
  for (let index = 0; index < ratios.length; index += 1) {
    const before = sum;
    const count = index - from + 1;
    sum += ratios[index];
    const withIt = heightOf(sum, count);
    if (withIt > target) continue;
    // 多放一张会偏矮，少放一张会偏高，取离目标近的那一种
    const without = count > 1 ? heightOf(before, count - 1) : Infinity;
    if (without - target < target - withIt) {
      lay(index, without);
      sum = ratios[index];
      // 剩下的这张自己就可能占满一行
      if (heightOf(sum, 1) <= target) {
        lay(index + 1, heightOf(sum, 1));
        sum = 0;
      }
    } else {
      lay(index + 1, withIt);
      sum = 0;
    }
  }
  // 末行不拉满，靠左收住
  if (from < ratios.length) lay(ratios.length, Math.min(target, heightOf(sum, ratios.length - from)));
  return { boxes, height: Math.max(0, y - gap) };
}

function stack(ratios: readonly number[], width: number, layout: AlbumLayout, target: number, gap: number) {
  const count = Math.max(1, Math.floor((width + gap) / (target + gap)));
  const wide = (width - gap * (count - 1)) / count;
  const tops = new Array<number>(count).fill(0);
  const boxes = ratios.map((ratio, index) => {
    const column = layout === "grid" ? index % count : tops.indexOf(Math.min(...tops));
    const height = layout === "grid" ? wide : wide / ratio;
    const box = { x: column * (wide + gap), y: tops[column], width: wide, height };
    tops[column] += height + gap;
    return box;
  });
  return { boxes, height: Math.max(0, Math.max(...tops) - gap) };
}

/** 方向键落到哪一张。左右按顺序走，上下找横向最近的那一张。 */
export function neighbour(boxes: readonly Rect[], from: number, key: string): number {
  if (key === "ArrowLeft") return Math.max(0, from - 1);
  if (key === "ArrowRight") return Math.min(boxes.length - 1, from + 1);
  if (key === "Home") return 0;
  if (key === "End") return boxes.length - 1;
  const here = boxes[from];
  if (!here || (key !== "ArrowUp" && key !== "ArrowDown")) return from;
  const middle = here.x + here.width / 2;
  let best = from;
  let least = Infinity;
  boxes.forEach((box, index) => {
    const away = key === "ArrowDown" ? box.y - (here.y + here.height) : here.y - (box.y + box.height);
    if (away < -0.5) return;
    const aside = Math.max(0, box.x - middle, middle - (box.x + box.width));
    const cost = away * 3 + aside;
    if (cost < least) {
      least = cost;
      best = index;
    }
  });
  return best;
}
