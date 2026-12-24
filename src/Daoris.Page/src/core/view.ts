import { memo, useMemo, useSyncExternalStore, type ReactNode } from "react";
import type { Store } from "./store.ts";
import { lang } from "./translate.ts";

/// Reads a value under a name. A part of the page keeps both, to see later whether the value has changed.
export type Note = <T>(name: string, read: () => T) => T;

// A list is made anew on each reading, so compare what it holds.
const same = (a: unknown, b: unknown) => Object.is(a, b) || Array.isArray(a) && Array.isArray(b) &&
  a.length === b.length && a.every((item, i) => Object.is(item, b[i]));

export function reader(store: Store) {
  const noted = new Map<string, { read: () => unknown; value: unknown }>();
  let turn = 0;
  const note: Note = (name, read) => {
    const value = read();
    // The first reading is the one on screen. A press reads again later, and must not hide what changed in between.
    if (!noted.has(name)) noted.set(name, { read, value });
    return value;
  };
  return {
    store: store.through(note),
    begin() {
      noted.clear();
      note("language", () => lang);
    },
    /// Rises when something noted is no longer what it was.
    turn() {
      for (const { read, value } of noted.values()) if (!same(read(), value)) {
        noted.clear();
        return ++turn;
      }
      return turn;
    },
  };
}

/// A part of the page that draws by itself: when its own inputs change, or when something it read in the store does.
/// The components inside it read through the store it hands them, so they need nothing of their own.
export function part<P extends { store: Store }>(draw: (props: P) => ReactNode) {
  function Part(props: P) {
    const { store } = props;
    const own = useMemo(() => reader(store), [store]);
    useSyncExternalStore(store.subscribe, own.turn, own.turn);
    own.begin();
    return draw({ ...props, store: own.store });
  }
  Part.displayName = draw.name;
  return memo(Part);
}
