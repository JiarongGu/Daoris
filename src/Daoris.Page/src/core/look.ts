import type { Arrangement, Look, Store } from "./store.ts";

const name = "daoris.list";

/// How the list was left, as it was kept. Anything unreadable is as if the person had never touched it. Which states alone it shows is not kept: a look at what
/// was unread yesterday would hide today's work.
function recall(text: string | null): Partial<Look> {
  let kept: Partial<Record<keyof Look, unknown>> = {};
  try { kept = JSON.parse(text || "{}") ?? {}; } catch { /* an unreadable list is one never arranged */ }
  const { folded, sort, projects, empty, rooms, rails } = kept, words = (list: unknown): list is string[] => Array.isArray(list) && list.every(one => typeof one === "string");
  const named = (room: Partial<Look["rooms"][number]> | null) => typeof room?.room === "string" && ["string", "undefined"].includes(typeof room.workspace);
  const whole = (rail: Partial<Arrangement> | null) => words(rail?.order) && words(rail?.hidden);
  return {
    ...(!!folded && typeof folded === "object") && { folded: folded as Look["folded"] }, ...(sort === "recent" || sort === "title") && { sort },
    ...words(projects) && { projects }, ...words(empty) && { empty }, ...(Array.isArray(rooms) && rooms.every(named)) && { rooms },
    ...(!!rails && typeof rails === "object" && Object.values(rails).every(whole)) && { rails: rails as Look["rails"] },
  };
}

/// Keeps on this computer how the person folds, sorts and divides the list and arranges the overview, so what they put away stays away after a restart.
export function keepLook(store: Store, storage: Pick<Storage, "getItem" | "setItem">) {
  store.arrange(recall(storage.getItem(name)));
  let last = store.look();
  store.subscribe(() => {
    const now = store.look();
    if (now === last) return;
    last = now;
    const { folded, sort, projects, empty, rooms, rails } = now;
    try { storage.setItem(name, JSON.stringify({ folded, sort, projects, empty, rooms, rails })); } catch { /* it lasts as long as the window */ }
  });
}
