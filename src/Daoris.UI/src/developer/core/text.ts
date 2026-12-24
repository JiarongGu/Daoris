/** 文本的共用小件：分行、视觉列宽、数字与时长的说法。不依赖 React。 */

export { clamp, escapePattern } from "../../foundation/utils.ts";

export type DeveloperSize = "small" | "medium" | "large";

/** 每一档的行高，与 styles/base.css 里的字号成对。虚拟滚动靠它不用逐行量。 */
export const ROW_HEIGHT: Record<DeveloperSize, number> = { small: 18, medium: 20, large: 24 };

/** 按行拆开；结尾的换行不算多出来的一行。 */
export function splitLines(value: string): string[] {
  const lines = value.split(/\r\n|\n|\r/);
  if (lines.length > 1 && lines[lines.length - 1] === "") lines.pop();
  return lines;
}

/** 一个字占几列：附在前一个字上的记号不占，汉字和表情占两列。 */
export function cells(code: number): 0 | 1 | 2 {
  if (code < 0x300) return 1;
  if (code <= 0x36f || code >= 0x200b && code <= 0x200f || code >= 0xfe00 && code <= 0xfe0f || code === 0xfeff || code >= 0x1f3fb && code <= 0x1f3ff) return 0;
  return code >= 0x1100 && (code <= 0x115f || code >= 0x2e80 && code <= 0xa4cf && code !== 0x303f || code >= 0xac00 && code <= 0xd7a3
    || code >= 0xf900 && code <= 0xfaff || code >= 0xfe30 && code <= 0xfe6f || code >= 0xff00 && code <= 0xff60
    || code >= 0xffe0 && code <= 0xffe6 || code >= 0x1f300 && code <= 0x1faff || code >= 0x20000 && code <= 0x3fffd) ? 2 : 1;
}

/** 一行占多少个等宽列：汉字算两列，制表符补到下一个停靠位。 */
export function columns(text: string, tab = 4): number {
  let width = 0;
  for (let index = 0; index < text.length; index++) {
    const code = text.codePointAt(index)!;
    width += code === 9 ? tab - (width % tab) : cells(code);
    if (code > 0xffff) index++;
  }
  return width;
}

/** 最宽的一行有多少列。只看前面这么多字符，免得一行压缩代码把画面撑到天边。 */
export function widest(lines: readonly string[], tab = 4, cap = 4000): number {
  let most = 0;
  for (const line of lines) {
    // 字符数的两倍仍比不过当前最宽的，就不必细数。
    if (line.length * 2 <= most && !line.includes("\t")) continue;
    const width = columns(line.length > cap ? line.slice(0, cap) : line, tab);
    if (width > most) most = width;
  }
  return most;
}

/** 行首缩进的列数；空白行返回 -1。 */
export function indentOf(line: string, tab = 4): number {
  let width = 0;
  for (let index = 0; index < line.length; index++) {
    const code = line.charCodeAt(index);
    if (code === 32) width += 1;
    else if (code === 9) width += tab - (width % tab);
    else return width;
  }
  return -1;
}

/** 这份代码每一级缩进几列，用来画参考线。只看前几百行，看不出来就按制表宽度。 */
export function indentUnit(lines: readonly string[], tab = 4): number {
  const votes = new Map<number, number>();
  let before = 0;
  for (let index = 0; index < lines.length && index < 500; index++) {
    const indent = indentOf(lines[index], tab);
    if (indent < 0) continue;
    const step = indent - before;
    if (step > 1 && step <= 8) votes.set(step, (votes.get(step) ?? 0) + 1);
    before = indent;
  }
  let best = tab;
  let most = 0;
  for (const [step, count] of votes) if (count > most) { best = step; most = count; }
  return best;
}

export function splitPath(path: string): { folder: string; name: string } {
  const at = Math.max(path.lastIndexOf("/"), path.lastIndexOf("\\"));
  return at < 0 ? { folder: "", name: path } : { folder: path.slice(0, at + 1), name: path.slice(at + 1) };
}

export function clock(time: number, millis = false): string {
  const date = new Date(time);
  const two = (part: number) => String(part).padStart(2, "0");
  const base = `${two(date.getHours())}:${two(date.getMinutes())}:${two(date.getSeconds())}`;
  return millis ? `${base}.${String(date.getMilliseconds()).padStart(3, "0")}` : base;
}
