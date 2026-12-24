import type { Left, Store } from "./store.ts";

const name = "daoris.lately";

type Kept = { visited: string[]; places: Map<string, Left> };

/// Where the person was, as it was kept. Anything unreadable is as if they had never been there, and one bad place does not take the others along.
function recall(text: string | null): Kept {
  let kept: { visited?: unknown; places?: unknown } = {};
  try { kept = JSON.parse(text || "{}") ?? {}; } catch { /* nothing to go back to */ }
  const visited = Array.isArray(kept.visited) && kept.visited.every(place => typeof place === "string") ? kept.visited as string[] : [];
  const places = Object.entries((kept.places ?? {}) as Record<string, Partial<Left> | null>).flatMap(([place, left]): [string, Left][] => {
    const { row, entry, offset, shut, folds } = left ?? {};
    return typeof row === "string" && typeof entry === "string" && Number.isFinite(offset)
      ? [[place, { row, entry, offset: offset!, ...shut === true && { shut }, ...!!folds && typeof folds === "object" && { folds } }]] : [];
  });
  return { visited, places: new Map(places) };
}

/// Keeps on this computer where the person has been lately and the line each of those places was left at, so a window that opens again goes on where the last one
/// stopped. A place that is no longer among the last ones is let go with its line.
export function keepLately(store: Store, storage: Pick<Storage, "getItem" | "setItem">) {
  const { visited, places } = recall(storage.getItem(name));
  store.recall(visited, places);
  store.goes(() => {
    const kept = store.visited.flatMap(place => { const left = store.left(place); return left ? [[place, left]] : []; });
    try { storage.setItem(name, JSON.stringify({ visited: store.visited, places: Object.fromEntries(kept) })); } catch { /* it lasts as long as the window */ }
  });
}
