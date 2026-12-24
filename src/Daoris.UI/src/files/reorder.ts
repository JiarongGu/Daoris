/** 把 ids 作为一组挪到 beforeId 前面。beforeId 为 null 是挪到最后。组内先后按原来的顺序。 */
export function moveIds(order: readonly string[], ids: readonly string[], beforeId: string | null): string[] {
  const moving = new Set(ids);
  const group = order.filter((id) => moving.has(id));
  /* 目标自己也在组里时，往后找第一个不动的。 */
  let before = beforeId;
  while (before !== null && moving.has(before)) before = order[order.indexOf(before) + 1] ?? null;
  const rest = order.filter((id) => !moving.has(id));
  const at = before === null ? rest.length : rest.indexOf(before);
  return at === -1 ? [...rest, ...group] : [...rest.slice(0, at), ...group, ...rest.slice(at)];
}

/** id 后面那一个；没有就是 null。 */
export function after(order: readonly string[], id: string): string | null {
  return order[order.indexOf(id) + 1] ?? null;
}

/** 先后有没有真的变。 */
export function sameOrder(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((id, index) => id === b[index]);
}
