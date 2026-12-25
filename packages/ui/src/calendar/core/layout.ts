/* 日程的排版：时间格里并排，日期行里分道。 */

export type Placed = { column: number; columns: number; span: number };

/**
 * 同一天里重叠的日程并排放。互相牵连的分成一组，组内按需要的列数等分，
 * 右边空着就向右伸展。
 */
export function layoutColumns<T extends { key: string; from: number; to: number }>(items: readonly T[], minimum = 20): Map<string, Placed> {
  const placed = new Map<string, Placed>();
  const sorted = [...items].sort((a, b) => a.from - b.from || b.to - a.to);
  const until = (item: T) => Math.max(item.to, item.from + minimum);
  let group: { item: T; column: number }[] = [];
  let ends: number[] = [];
  let limit = -Infinity;
  const close = () => {
    for (const { item, column } of group) {
      let span = 1;
      while (column + span < ends.length && !group.some((other) =>
        other.column === column + span && other.item.from < until(item) && until(other.item) > item.from)) span += 1;
      placed.set(item.key, { column, columns: ends.length, span });
    }
    group = [];
    ends = [];
  };
  for (const item of sorted) {
    if (item.from >= limit) { close(); limit = -Infinity; }
    let column = ends.findIndex((end) => end <= item.from);
    if (column < 0) column = ends.length;
    ends[column] = until(item);
    group.push({ item, column });
    limit = Math.max(limit, until(item));
  }
  close();
  return placed;
}

/** 横条分道：长的在上，能放进空道就不另起一道。first 和 last 都包含。 */
export function layoutLanes<T extends { key: string; first: number; last: number }>(items: readonly T[]): Map<string, number> {
  const lanes: number[] = [];
  const placed = new Map<string, number>();
  for (const item of [...items].sort((a, b) => a.first - b.first || b.last - a.last)) {
    let lane = lanes.findIndex((end) => end < item.first);
    if (lane < 0) lane = lanes.length;
    lanes[lane] = item.last;
    placed.set(item.key, lane);
  }
  return placed;
}

export const laneCount = (lanes: Map<string, number>): number => Math.max(0, ...[...lanes.values()].map((lane) => lane + 1));
