/** 图表的几何：比例尺、刻度、曲线。全是纯函数，不碰页面。 */

export interface LinearScale {
  domain: readonly [number, number];
  range: readonly [number, number];
  to: (value: number) => number;
  from: (pixel: number) => number;
}

export function linear(domain: readonly [number, number], range: readonly [number, number]): LinearScale {
  const [low, high] = domain, [start, end] = range;
  const wide = high - low || 1, long = end - start || 1;
  return {
    domain, range,
    to: (value) => start + ((value - low) / wide) * (end - start),
    from: (pixel) => low + ((pixel - start) / long) * (high - low),
  };
}

function niceStep(span: number, count: number): number {
  const raw = span / Math.max(1, count);
  const power = 10 ** Math.floor(Math.log10(raw));
  const lead = raw / power;
  return power * (lead <= 1 ? 1 : lead <= 2 ? 2 : lead <= 2.5 ? 2.5 : lead <= 5 ? 5 : 10);
}

export interface NiceAxis { domain: [number, number]; ticks: number[] }

/** 把数值范围撑到整齐的刻度上。全部相等或为空时也给出能画的轴。 */
export function niceAxis(low: number, high: number, count = 4): NiceAxis {
  if (!Number.isFinite(low) || !Number.isFinite(high)) return { domain: [0, 1], ticks: [0, 1] };
  if (low === high) {
    if (low === 0) return { domain: [0, 1], ticks: [0, 1] };
    low = Math.min(0, low); high = Math.max(0, high);
  }
  const step = niceStep(high - low, count);
  const first = Math.floor(low / step + 1e-9), last = Math.ceil(high / step - 1e-9);
  const ticks: number[] = [];
  for (let at = first; at <= last; at++) ticks.push(Number((at * step).toPrecision(12)));
  return { domain: [ticks[0] ?? low, ticks[ticks.length - 1] ?? high], ticks };
}

const minute = 60_000, hour = 60 * minute, day = 24 * hour;
const timeSteps = [1000, 5000, 15_000, 30_000, minute, 5 * minute, 10 * minute, 15 * minute, 30 * minute, hour, 2 * hour, 3 * hour, 6 * hour, 12 * hour,
  day, 2 * day, 7 * day, 14 * day];

export interface TimeTicks { ticks: number[]; step: number }

/** 时间刻度落在本地的整点、整日、每月一日。 */
export function timeTicks(low: number, high: number, count = 6): TimeTicks {
  const span = high - low;
  if (!(span > 0)) return { ticks: [low], step: day };
  let step = timeSteps.find((size) => span / size <= count);
  const ticks: number[] = [];
  if (!step) {
    const months = Math.ceil(span / (30.4 * day) / count);
    const at = new Date(low);
    at.setHours(0, 0, 0, 0); at.setDate(1);
    while (at.getTime() < low) at.setMonth(at.getMonth() + 1);
    for (; at.getTime() <= high; at.setMonth(at.getMonth() + months)) ticks.push(at.getTime());
    if (ticks.length > 1) return { ticks, step: months * 30 * day };
    // 一个月上下的范围里只落得下一个月初，改为按天均分，至少看得出两头。
    step = Math.ceil(span / day / count) * day;
    ticks.length = 0;
  }
  const at = new Date(low);
  at.setHours(0, 0, 0, 0);
  if (step >= day) {
    while (at.getTime() < low) at.setDate(at.getDate() + 1);
    for (; at.getTime() <= high; at.setDate(at.getDate() + step / day)) ticks.push(at.getTime());
  } else {
    let time = at.getTime() + Math.ceil((low - at.getTime()) / step) * step;
    for (; time <= high; time += step) ticks.push(time);
  }
  return { ticks, step };
}

export interface Band { step: number; width: number; at: (index: number) => number; indexAt: (pixel: number) => number }

export function band(count: number, range: readonly [number, number], gap = 0.32): Band {
  const step = count ? (range[1] - range[0]) / count : 0;
  const width = step * (1 - gap);
  return {
    step, width,
    at: (index) => range[0] + index * step + (step - width) / 2,
    indexAt: (pixel) => step ? Math.min(count - 1, Math.max(0, Math.floor((pixel - range[0]) / step))) : -1,
  };
}

export type Point = readonly [x: number, y: number];
export type Curve = "smooth" | "linear" | "step";

const r = (value: number) => Math.round(value * 100) / 100;

/** 单调三次曲线：平滑，但不会画出数据里没有的高低。 */
function smooth(points: readonly Point[]): string {
  const count = points.length;
  const slopes: number[] = [], tangents: number[] = [];
  for (let i = 0; i < count - 1; i++) {
    const [x0, y0] = points[i]!, [x1, y1] = points[i + 1]!;
    slopes.push((y1 - y0) / (x1 - x0 || 1));
  }
  for (let i = 0; i < count; i++) {
    const before = slopes[i - 1], after = slopes[i];
    if (before === undefined) tangents.push(after ?? 0);
    else if (after === undefined) tangents.push(before);
    else tangents.push(before * after <= 0 ? 0 : (2 * before * after) / (before + after));
  }
  let path = "";
  for (let i = 0; i < count - 1; i++) {
    const [x0, y0] = points[i]!, [x1, y1] = points[i + 1]!;
    const third = (x1 - x0) / 3;
    path += `C${r(x0 + third)},${r(y0 + tangents[i]! * third)} ${r(x1 - third)},${r(y1 - tangents[i + 1]! * third)} ${r(x1)},${r(y1)}`;
  }
  return path;
}

/** 从第一点画到最后一点，不含开头的移动指令。 */
function follow(points: readonly Point[], curve: Curve): string {
  if (points.length < 2) return "";
  if (curve === "smooth") return smooth(points);
  let path = "";
  for (let i = 1; i < points.length; i++) {
    const [x, y] = points[i]!;
    path += curve === "step" ? `H${r(x)}V${r(y)}` : `L${r(x)},${r(y)}`;
  }
  return path;
}

export function linePath(points: readonly Point[], curve: Curve = "smooth"): string {
  const first = points[0];
  return first ? `M${r(first[0])},${r(first[1])}` + follow(points, curve) : "";
}

export function areaPath(top: readonly Point[], bottom: readonly Point[], curve: Curve = "smooth"): string {
  const last = bottom[bottom.length - 1];
  if (!top.length || !last) return "";
  const back = [...bottom].reverse();
  const under = curve === "step" ? back.slice(1).map(([x, y]) => `V${r(y)}H${r(x)}`).join("") : follow(back, curve);
  return `${linePath(top, curve)}L${r(last[0])},${r(last[1])}${under}Z`;
}

/** 空值处断开，返回一段段连续的下标。 */
export function runs(values: readonly (number | null | undefined)[]): [from: number, to: number][] {
  const found: [number, number][] = [];
  let from = -1;
  values.forEach((value, index) => {
    const real = value !== null && value !== undefined && Number.isFinite(value);
    if (real && from < 0) from = index;
    if (!real && from >= 0) { found.push([from, index - 1]); from = -1; }
  });
  if (from >= 0) found.push([from, values.length - 1]);
  return found;
}

/** 环形的一段。角度从正上方起顺时针，单位弧度。 */
export function arcPath(cx: number, cy: number, outer: number, inner: number, from: number, to: number): string {
  const whole = to - from >= Math.PI * 2 - 1e-6;
  const end = whole ? from + Math.PI * 2 - 1e-4 : to;
  const large = end - from > Math.PI ? 1 : 0;
  const spot = (radius: number, angle: number) => `${r(cx + radius * Math.sin(angle))},${r(cy - radius * Math.cos(angle))}`;
  return `M${spot(outer, from)}A${outer},${outer} 0 ${large} 1 ${spot(outer, end)}L${spot(inner, end)}A${inner},${inner} 0 ${large} 0 ${spot(inner, from)}Z`;
}

/** 只圆一端的柱子。零高度不画。 */
export function barPath(x: number, y: number, width: number, height: number, radius: number, side: "top" | "bottom" | "right" | "left" | "none"): string {
  if (width <= 0 || height <= 0) return "";
  const c = side === "none" ? 0 : Math.min(radius, side === "top" || side === "bottom" ? Math.min(width / 2, height) : Math.min(height / 2, width));
  const X = x + width, Y = y + height;
  switch (side) {
    case "top": return `M${r(x)},${r(Y)}V${r(y + c)}Q${r(x)},${r(y)} ${r(x + c)},${r(y)}H${r(X - c)}Q${r(X)},${r(y)} ${r(X)},${r(y + c)}V${r(Y)}Z`;
    case "bottom": return `M${r(x)},${r(y)}H${r(X)}V${r(Y - c)}Q${r(X)},${r(Y)} ${r(X - c)},${r(Y)}H${r(x + c)}Q${r(x)},${r(Y)} ${r(x)},${r(Y - c)}Z`;
    case "right": return `M${r(x)},${r(y)}H${r(X - c)}Q${r(X)},${r(y)} ${r(X)},${r(y + c)}V${r(Y - c)}Q${r(X)},${r(Y)} ${r(X - c)},${r(Y)}H${r(x)}Z`;
    case "left": return `M${r(X)},${r(y)}H${r(x + c)}Q${r(x)},${r(y)} ${r(x)},${r(y + c)}V${r(Y - c)}Q${r(x)},${r(Y)} ${r(x + c)},${r(Y)}H${r(X)}Z`;
    default: return `M${r(x)},${r(y)}H${r(X)}V${r(Y)}H${r(x)}Z`;
  }
}

const wide = /[\u1100-\u115f\u2e80-\ua4cf\uac00-\ud7a3\uf900-\ufaff\ufe30-\ufe6f\uff00-\uff60\uffe0-\uffe6]/u;

/** 估一段字有多宽，不为它触发排版。汉字按一格，西文按半格多一点。 */
export function textWidth(text: string, size = 12): number {
  let units = 0;
  for (const char of text) units += wide.test(char) ? 1 : /[ilj.,:;|' ]/u.test(char) ? 0.32 : /[A-ZMW@%]/u.test(char) ? 0.7 : 0.57;
  return units * size;
}

export function clipText(text: string, room: number, size = 12): string {
  if (textWidth(text, size) <= room) return text;
  let kept = "";
  for (const char of text) {
    if (textWidth(kept + char, size) + size * 0.8 > room) break;
    kept += char;
  }
  return kept ? kept + "…" : "";
}
