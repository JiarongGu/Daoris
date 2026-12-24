import { createContext, useEffect, useState, useSyncExternalStore } from "react";
import type { Pane, Screen, Store } from "./store.ts";
import type { Row } from "../gen/views.ts";

/// How the person left the two columns: whether the list is out and how wide each one is. The right one has two widths, because an overview is one
/// narrow column of single lines and a file is read. It belongs to this window, never to the record.
export type Layout = { list: boolean; left: number; right: number; rail: number };
export type Side = "left" | "right";
/// What can stand beside a page: the overview of a conversation or a task, what it was given and made, or what the extensions show here.
export type Beside = "inspect" | "work" | "displays";
export const Column = createContext<{ shown?: Beside; turn: (kind?: Beside) => void } | null>(null);

const usual: Layout = { list: true, left: 260, right: 320, rail: 300 };
const least = { left: 220, right: 300, rail: 260 }, most = { left: 420, right: 960, rail: 440 };
// What the page itself needs: alone beside the list, between two columns, and before a column has to cover it instead.
const page = { alone: 424, between: 520, bare: 360 };

const clamp = (value: number, low: number, high: number) => Math.round(Math.min(Math.max(low, high), Math.max(low, value)));

const widthOf = (beside?: Beside | boolean) => beside === "work" ? "rail" : "right";

/// Where everything goes at this width. The list gives way first and waits in a drawer, then the right column narrows, and only a window too small
/// for both covers the page with it. Neither changes what the person chose, so a wider window brings it back.
export function arrange(width: number, layout: Layout, beside: Beside | boolean, place?: string) {
  const column = widthOf(beside), covered = width < least[column] + page.bare;
  const right = covered ? Math.min(layout[column], width - 48) : clamp(layout[column], least[column], width - page.bare);
  const tucked = place === "settings" || width < layout.left + (beside ? right + page.between : page.alone);
  const left = tucked ? Math.min(layout.left, width - 48) : layout.left;
  return {
    tucked, covered, left, right,
    range: {
      left: { least: least.left, most: clamp(width - (beside ? right + page.between : page.alone), least.left, most.left), usual: usual.left },
      right: { least: least[column], most: clamp(width - page.bare, least[column], most[column]), usual: usual[column] },
    },
  };
}

// One object each, so a column that came out by itself is the same one each time the window draws.
const unasked: Partial<Record<Beside, Pane>> = { displays: { tab: "displays" }, work: { tab: "work" } };

type Shelf = Pick<Storage, "getItem" | "setItem">;
const name = "daoris.desk";
let shelf: Shelf | undefined;
/// Where this window's layout is kept between runs. Without one, as in the gallery, it lasts as long as the page.
export function remember(storage: Shelf) { shelf = storage; }

/// A layout as it was kept. Anything missing or beyond its bounds reads as the usual one.
export function recall(text?: string | null): Layout {
  let kept: Partial<Layout> = {};
  try { kept = JSON.parse(text || "{}") ?? {}; } catch { /* an unreadable layout is no layout */ }
  const width = (side: keyof typeof least) => Number.isFinite(kept[side]) ? clamp(kept[side]!, least[side], most[side]) : usual[side];
  return { list: kept.list !== false, left: width("left"), right: width("right"), rail: width("rail") };
}
function kept() { try { return recall(shelf?.getItem(name)); } catch { return usual; } }

export const besideOf = ({ tab }: Pane): Beside => tab === "team" ? "work" : tab === "work" || tab === "displays" ? tab : "inspect";

/// The task a page belongs to: itself, or the one its conversation works on.
export function taskOf({ rows, place }: Pick<Screen, "rows" | "place">): Row | undefined {
  const row = rows.get(place), task = row?.kind === "task" ? row : row?.within ? rows.get(row.within) : undefined;
  return task?.kind === "task" ? task : undefined;
}

export const displays = ({ rows }: Pick<Screen, "rows">) =>
  rows.get("panels")?.children.flatMap(id => { const row = rows.get(id); return row?.panel ? [row] : []; }) ?? [];

/// What the page on screen can have beside it, the most particular first.
export function offers(screen: Pick<Screen, "rows" | "place">): Beside[] {
  const here = screen.rows.get(screen.place), found: Beside[] = here?.task || here?.kind === "session" ? ["work", "inspect"] : [];
  if (displays(screen).length) found.push("displays");
  return found;
}

function watchSize(changed: () => void) {
  window.addEventListener("resize", changed);
  return () => window.removeEventListener("resize", changed);
}

/// What comes out beside a page that nobody asked for, until the person puts it away: the overview where it takes no room from the list, and what an
/// extension shows where it does not cover the page.
function byItself(width: number, layout: Layout, available: readonly Beside[]): Pane | undefined {
  return available.includes("work") && !arrange(width, layout, "work").tucked ? unasked.work
    : available.includes("displays") && !arrange(width, layout, "displays").covered ? unasked.displays : undefined;
}

/// The window's columns: what is out, how wide, and what a press on either does. The Store keeps what stands on the right, because a conversation
/// brings its own back when the person returns to it.
export function useDesk(store: Store) {
  const width = useSyncExternalStore(watchSize, () => window.innerWidth, () => 1180);
  const [layout, set] = useState(kept);
  const [drawer, setDrawer] = useState(false);
  const available = store.glean("offers", offers);
  const { place } = store.read(), chosen = store.pane();
  const shown = chosen === undefined && place !== "settings" ? byItself(width, layout, available) : chosen;
  const pane = shown && available.includes(besideOf(shown)) ? shown : undefined;
  const plan = arrange(width, layout, pane ? besideOf(pane) : false, place);
  const change = (next: Partial<Layout>) => set(now => {
    const layout = { ...now, ...next };
    try { shelf?.setItem(name, JSON.stringify(layout)); } catch { /* a full or closed store loses the layout alone */ }
    return layout;
  });
  useEffect(() => { if (!plan.tucked) setDrawer(false); }, [plan.tucked]);
  return {
    ...plan, pane, available, compact: width < 760, drawer: plan.tucked && drawer,
    list: plan.tucked ? drawer : layout.list,
    showList: (open: boolean) => plan.tucked ? setDrawer(open) : change({ list: open }),
    closeDrawer: () => setDrawer(false),
    resize: (side: Side, value: number) => change({ [side === "right" ? widthOf(pane && besideOf(pane)) : side]: value }),
    /// Brings out what was asked for: the desk where it was last left, or the overview or the extensions.
    show(kind: Beside) { if (kind === "inspect") store.openPane(); else store.choosePane({ tab: kind }); },
  };
}
export type Desk = ReturnType<typeof useDesk>;
