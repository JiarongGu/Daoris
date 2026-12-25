// Carrying conversations with the pointer: into the pinned ones, into a section, between two rows, or back to where the days put them.
import { useEffect, useRef, useState, type PointerEvent, type RefObject } from "react";
import { beginDrag, edgeScroll } from "../../navigation/core/drag.ts";
import type { ConversationGroup, ConversationPlacement } from "../core/groups";
import { useLatest } from "../core/hooks";

export type Landing =
  | { on: "place"; group: string; to: ConversationPlacement; /** The row the line is drawn at, and on which side of it. */ row?: string; after?: boolean }
  | { on: "new" }
  | { on: "archive"; group: string };

export interface Carrying { ids: string[]; title: string; x: number; y: number; landing?: Landing }

export interface CarryOptions {
  /** The box that scrolls. */
  room: RefObject<HTMLElement | null>;
  groups: ConversationGroup[];
  /** Whether these can go back to the rest: at least one of them was put somewhere. */
  loose: (ids: string[]) => boolean;
  archive: boolean;
  /** A folded section opens when the pointer rests on it. */
  onRest: (group: string) => void;
  onLand: (ids: string[], landing: Landing) => void;
}

function landingAt(x: number, y: number, ids: string[], { room, groups, loose, archive }: CarryOptions): Landing | undefined {
  const under = document.elementFromPoint(x, y), own = room.current?.parentElement;
  if (!under || !own?.contains(under)) return undefined;
  const zone = under.closest<HTMLElement>("[data-drop]")?.dataset.drop;
  if (zone === "new") return { on: "new" };
  if (zone === "pinned") return { on: "place", group: "pinned", to: { to: "pinned" } };
  const id = under.closest<HTMLElement>("[data-group]")?.dataset.group, group = groups.find(one => one.id === id);
  if (!group) return undefined;
  if (group.kind === "archived") return archive ? { on: "archive", group: group.id } : undefined;
  if (group.kind !== "pinned" && group.kind !== "section") return loose(ids) ? { on: "place", group: "rest", to: { to: "rest" } } : undefined;
  const to: ConversationPlacement = group.kind === "pinned" ? { to: "pinned" } : { to: "section", section: group.of };
  const row = under.closest<HTMLElement>("[data-id]"), still = group.items.filter(item => !ids.includes(item.id));
  // On the heading, or in an empty section, it goes first.
  if (!row || ids.includes(row.dataset.id!)) return { on: "place", group: group.id, to: row ? { ...to, before: next(group, row.dataset.id!, ids) } : { ...to, before: still[0]?.id } };
  const box = row.getBoundingClientRect(), after = y > box.top + box.height / 2;
  return { on: "place", group: group.id, row: row.dataset.id, after, to: { ...to, before: after ? next(group, row.dataset.id!, ids) : row.dataset.id } };
}
/** The first one after a row that is not itself being carried. */
const next = (group: ConversationGroup, id: string, ids: string[]) => group.items.slice(group.items.findIndex(item => item.id === id) + 1).find(item => !ids.includes(item.id))?.id;

export function useCarry(options: CarryOptions): { carrying: Carrying | undefined; grab: (event: PointerEvent, ids: string[], title: string) => void } {
  const [carrying, setCarrying] = useState<Carrying>(), latest = useLatest(options), rest = useRef<{ group: string; timer: ReturnType<typeof setTimeout> }>(undefined);
  const settle = (group?: string) => {
    if (rest.current?.group === group) return;
    clearTimeout(rest.current?.timer);
    rest.current = group === undefined ? undefined : { group, timer: setTimeout(() => latest.current.onRest(group), 550) };
  };
  useEffect(() => () => clearTimeout(rest.current?.timer), []);

  const grab = (event: PointerEvent, ids: string[], title: string) => {
    // A finger scrolls the list; it moves conversations from the menu.
    if (event.pointerType === "touch" || event.ctrlKey || event.metaKey || event.shiftKey) return;
    let scroll: ReturnType<typeof edgeScroll> | undefined, landing: Landing | undefined, at = { x: event.clientX, y: event.clientY };
    const look = () => {
      landing = landingAt(at.x, at.y, ids, latest.current);
      settle(landing && "group" in landing ? landing.group : undefined);
      setCarrying({ ids, title, ...at, landing });
    };
    beginDrag(event, {
      threshold: 5,
      onStart: () => { if (latest.current.room.current) scroll = edgeScroll(latest.current.room.current, look); },
      // Over the place for a new section, which lies at the foot of the list, the list keeps still.
      onMove: ({ x, y }) => { at = { x, y }; look(); scroll?.move(landing?.on === "new" ? -1e6 : x, y); },
      onEnd: kept => {
        scroll?.stop();
        settle();
        setCarrying(undefined);
        if (kept && landing) latest.current.onLand(ids, landing);
      },
    });
  };
  return { carrying, grab };
}
