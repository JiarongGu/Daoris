/** 按名字分组，组的先后按第一次出现。 */
export function groupBy<T>(items: readonly T[], name: (item: T) => string): [string, T[]][] {
  const out = new Map<string, T[]>();
  for (const item of items) {
    const key = name(item), list = out.get(key);
    if (list) list.push(item); else out.set(key, [item]);
  }
  return [...out];
}
