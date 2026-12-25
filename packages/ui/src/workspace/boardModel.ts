import type { Hue } from "./types.ts";

export interface BoardColumn<T extends { id: string }> {
  id: string;
  title: string;
  /** 这一列收什么，列为空时显示。 */
  hint?: string;
  hue?: Hue;
  cards: readonly T[];
  /** 建议上限。超过只提醒，不阻拦；要阻拦用 Board 的 canMove。 */
  limit?: number;
  /** 锁定原因；写了之后不能放入、拿出，也不能重排。 */
  locked?: string;
  loading?: boolean;
}

export interface BoardMove {
  cardId: string;
  fromColumn: string;
  fromIndex: number;
  toColumn: string;
  /** 拿走这张卡之后，在目标列里的下标。 */
  toIndex: number;
}

/** 把一次移动作用到列上。重复作用同一次移动结果不变，因此可以放心叠在已更新的数据上。 */
export function moveCard<T extends { id: string }>(
  columns: readonly BoardColumn<T>[],
  move: Pick<BoardMove, "cardId" | "toColumn" | "toIndex">,
): readonly BoardColumn<T>[] {
  const card = columns.flatMap((column) => column.cards).find((item) => item.id === move.cardId);
  if (!card || !columns.some((column) => column.id === move.toColumn)) return columns;
  return columns.map((column) => {
    const had = column.cards.some((item) => item.id === card.id);
    if (!had && column.id !== move.toColumn) return column;
    const cards = column.cards.filter((item) => item.id !== card.id);
    if (column.id === move.toColumn) cards.splice(Math.max(0, Math.min(move.toIndex, cards.length)), 0, card);
    return { ...column, cards };
  });
}

export function findCard<T extends { id: string }>(
  columns: readonly BoardColumn<T>[],
  cardId: string,
): { column: BoardColumn<T>; index: number; card: T } | null {
  for (const column of columns) {
    const index = column.cards.findIndex((card) => card.id === cardId);
    const card = column.cards[index];
    if (card) return { column, index, card };
  }
  return null;
}

/**
 * 看板正显示筛选后的列时，把用户在可见卡片之间的移动换算成完整列里的位置：
 * 落在后一张可见卡之前；后面没有可见卡，就落在前一张之后。
 */
export function translateMove<T extends { id: string }>(all: readonly BoardColumn<T>[], visible: readonly BoardColumn<T>[], move: BoardMove): BoardMove {
  const rest = (columns: readonly BoardColumn<T>[]) => columns.find((column) => column.id === move.toColumn)?.cards.filter((card) => card.id !== move.cardId) ?? [];
  const seen = rest(visible);
  const full = rest(all);
  const after = seen[move.toIndex];
  const before = seen[move.toIndex - 1];
  const origin = findCard(all, move.cardId);
  const toIndex = after ? full.findIndex((card) => card.id === after.id) : before ? full.findIndex((card) => card.id === before.id) + 1 : full.length;
  return { ...move, fromIndex: origin?.index ?? move.fromIndex, toIndex };
}
