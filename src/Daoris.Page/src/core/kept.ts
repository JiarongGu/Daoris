type Held = { of: readonly unknown[]; value: unknown };
const shelves = new WeakMap<object, Map<string, Held>>();

const alike = (a: readonly unknown[], b: readonly unknown[]) => a.length === b.length && a.every((item, i) => Object.is(item, b[i]));

/// What was made of a row, for as long as the row and everything else it was made of stay the same. A line that did not change keeps its object, so a
/// long conversation is not drawn again while one answer is being written.
export function kept<T>(on: object, name: string, of: readonly unknown[], make: () => T): T {
  let shelf = shelves.get(on);
  if (!shelf) shelves.set(on, shelf = new Map());
  const held = shelf.get(name);
  if (held && alike(held.of, of)) return held.value as T;
  const value = make();
  shelf.set(name, { of, value });
  return value;
}

/// The list as it was when it still holds the same things.
export const steady = <T>(before: T[] | undefined, next: T[]): T[] => before && alike(before, next) ? before : next;
