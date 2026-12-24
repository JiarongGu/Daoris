/** 选中的几段行。各段按先后排好，互不相连，也不重叠。 */

/** 一段行，含首尾；行号的含义由用它的部件决定。 */
export interface LineRange { start: number; end: number }

export const NO_RANGES: readonly LineRange[] = [];

export const holdsLine = (ranges: readonly LineRange[], line: number): boolean => ranges.some(({ start, end }) => line >= start && line <= end);
export const countRanges = (ranges: readonly LineRange[]): number => ranges.reduce((sum, { start, end }) => sum + end - start + 1, 0);

export function joinRange(ranges: readonly LineRange[], range: LineRange): readonly LineRange[] {
  let { start, end } = range;
  const apart = ranges.filter((other) => {
    if (other.end < start - 1 || other.start > end + 1) return true;
    start = Math.min(start, other.start);
    end = Math.max(end, other.end);
    return false;
  });
  return [...apart, { start, end }].sort((a, b) => a.start - b.start);
}

export function withoutRange(ranges: readonly LineRange[], { start, end }: LineRange): readonly LineRange[] {
  const left = ranges.flatMap((range) => range.end < start || range.start > end ? [range]
    : [{ start: range.start, end: start - 1 }, { start: end + 1, end: range.end }].filter((part) => part.end >= part.start));
  return left.length ? left : NO_RANGES;
}

/** 写成 `3-5,9`，接在路径后面用。 */
export const formatRanges = (ranges: readonly LineRange[]): string =>
  ranges.map(({ start, end }) => start === end ? String(start) : `${start}-${end}`).join(",");
