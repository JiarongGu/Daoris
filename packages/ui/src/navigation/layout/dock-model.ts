/** The arrangement of a window's groups as plain data: every act takes one and gives the next. It can be kept as JSON and read back. */

export type DockEdge = "left" | "right" | "top" | "bottom";
export interface DockGroup { readonly kind: "group"; readonly id: string; readonly tabs: readonly string[]; readonly active: string | null }
export interface DockBranch {
  readonly kind: "branch"; readonly id: string; readonly orientation: "horizontal" | "vertical"; readonly children: readonly DockNode[];
  /** Each child's part, by its id. Parts, not pixels, so an arrangement fits any window. */
  readonly weights: Readonly<Record<string, number>>;
}
export type DockNode = DockGroup | DockBranch;
export interface DockState {
  readonly root: DockNode;
  /** The group new tabs open in and keys go to. */
  readonly focused: string;
  /** The group that fills the window for now, if one does. */
  readonly zoomed: string | null;
  readonly made: number;
}
export type DockTarget = { group: string; at?: number } | { group: string; edge: DockEdge };

export function createDock(tabs: readonly string[] = [], active: string | null = tabs[0] ?? null): DockState {
  return { root: { kind: "group", id: "g1", tabs: [...new Set(tabs)], active }, focused: "g1", zoomed: null, made: 1 };
}

/** Every group, in reading order. */
export const dockGroups = (node: DockNode): DockGroup[] => node.kind === "group" ? [node] : node.children.flatMap(dockGroups);
export const dockGroup = (state: DockState, id: string) => dockGroups(state.root).find(group => group.id === id);
export const groupOfTab = (state: DockState, tab: string) => dockGroups(state.root).find(group => group.tabs.includes(tab));
export const activeTab = (state: DockState) => dockGroup(state, state.focused)?.active ?? null;

const change = (node: DockNode, id: string, fn: (node: DockNode) => DockNode): DockNode => {
  if (node.id === id) return fn(node);
  if (node.kind === "group") return node;
  const children = node.children.map(child => change(child, id, fn));
  return children.some((child, at) => child !== node.children[at]) ? { ...node, children } : node;
};
const inGroup = (state: DockState, id: string, fn: (group: DockGroup) => DockGroup): DockState =>
  ({ ...state, root: change(state.root, id, node => node.kind === "group" ? fn(node) : node) });

/** Takes out empty groups, branches with one child, and a row inside a row. */
function tidy(node: DockNode): DockNode | null {
  if (node.kind === "group") return node.tabs.length ? node : null;
  const children: DockNode[] = [], weights: Record<string, number> = {};
  const whole = node.children.reduce((sum, child) => sum + (node.weights[child.id] ?? 1), 0) || 1;
  for (const child of node.children) {
    const kept = tidy(child), part = (node.weights[child.id] ?? 1) / whole;
    if (!kept) continue;
    if (kept.kind === "branch" && kept.orientation === node.orientation) {
      const inner = kept.children.reduce((sum, next) => sum + (kept.weights[next.id] ?? 1), 0) || 1;
      for (const next of kept.children) { children.push(next); weights[next.id] = part * (kept.weights[next.id] ?? 1) / inner; }
    } else { children.push(kept); weights[kept.id] = part; }
  }
  return children.length > 1 ? { ...node, children, weights } : children[0] ?? null;
}

function settle(state: DockState, before: DockState = state): DockState {
  const root = tidy(state.root) ?? { kind: "group", id: dockGroups(state.root)[0]?.id ?? "g1", tabs: [], active: null } as DockGroup;
  const groups = dockGroups(root), has = (id: string | null) => groups.some(group => group.id === id);
  let { focused, zoomed } = state;
  if (!has(focused)) {
    // The focus goes to the group that stood next to the one that has gone.
    const old = dockGroups(before.root), at = old.findIndex(group => group.id === focused);
    focused = [...old.slice(at + 1), ...old.slice(0, Math.max(at, 0)).reverse()].find(group => has(group.id))?.id ?? groups[0]!.id;
  }
  if (!has(zoomed) || groups.length < 2) zoomed = null;
  return { ...state, root, focused, zoomed };
}

const without = (group: DockGroup, tab: string): DockGroup => {
  const at = group.tabs.indexOf(tab);
  if (at < 0) return group;
  const tabs = group.tabs.filter(other => other !== tab);
  return { ...group, tabs, active: group.active === tab ? tabs[at] ?? tabs[at - 1] ?? null : group.active };
};

/** Opens a tab after the one in front, or brings it forward when it is open already. */
export function openTab(state: DockState, tab: string, { group, at, focus = true, front = true }: { group?: string; at?: number; focus?: boolean; front?: boolean } = {}): DockState {
  const has = groupOfTab(state, tab);
  if (has && (!group || group === has.id)) return front ? activateTab(state, tab, focus) : state;
  const to = dockGroup(state, group ?? state.focused) ?? dockGroups(state.root)[0]!;
  if (has) return moveTab(state, tab, { group: to.id, at });
  const next = inGroup(state, to.id, own => {
    const where = at ?? (own.active ? own.tabs.indexOf(own.active) + 1 : own.tabs.length);
    return { ...own, tabs: [...own.tabs.slice(0, where), tab, ...own.tabs.slice(where)], active: front || !own.active ? tab : own.active };
  });
  return focus ? { ...next, focused: to.id, zoomed: next.zoomed && next.zoomed !== to.id ? null : next.zoomed } : next;
}

export function activateTab(state: DockState, tab: string, focus = true): DockState {
  const group = groupOfTab(state, tab);
  if (!group) return state;
  const next = group.active === tab ? state : inGroup(state, group.id, own => ({ ...own, active: tab }));
  if (!focus || next.focused === group.id) return next;
  return { ...next, focused: group.id, zoomed: next.zoomed && next.zoomed !== group.id ? null : next.zoomed };
}

export const focusGroup = (state: DockState, group: string): DockState => state.focused === group || !dockGroup(state, group) ? state : { ...state, focused: group };

export function closeTabs(state: DockState, tabs: readonly string[]): DockState {
  const next = tabs.reduce((now, tab) => { const group = groupOfTab(now, tab); return group ? inGroup(now, group.id, own => without(own, tab)) : now; }, state);
  return next === state ? state : settle(next, state);
}

/** Puts a tab in another place: among the tabs of a group, or in a new group along one of a group's edges. */
export function moveTab(state: DockState, tab: string, target: DockTarget): DockState {
  const from = groupOfTab(state, tab), to = dockGroup(state, target.group);
  if (!from || !to) return state;
  if ("edge" in target) {
    // Alone in its group there is nothing to part it from.
    if (from.id === to.id && from.tabs.length < 2) return state;
    const made = state.made + 1, group: DockGroup = { kind: "group", id: "g" + made, tabs: [tab], active: tab };
    const parted = inGroup(state, from.id, own => without(own, tab));
    return settle({ ...beside(parted, to.id, target.edge, group, "b" + made), made, focused: group.id, zoomed: null }, state);
  }
  let at = target.at ?? to.tabs.length;
  if (from.id === to.id) {
    const now = from.tabs.indexOf(tab);
    if (at > now) at--;
    if (at === now) return activateTab(state, tab);
  }
  const taken = inGroup(state, from.id, own => without(own, tab));
  const put = inGroup(taken, to.id, own => ({ ...own, tabs: [...own.tabs.slice(0, at), tab, ...own.tabs.slice(at)], active: tab }));
  return settle({ ...put, focused: to.id }, state);
}

/** Puts a group's tabs in the order given. Tabs it does not name keep their order after the others; strangers are left out. */
export function arrangeTabs(state: DockState, group: string, tabs: readonly string[]): DockState {
  const own = dockGroup(state, group);
  if (!own) return state;
  const named = [...new Set(tabs)].filter(tab => own.tabs.includes(tab)), next = [...named, ...own.tabs.filter(tab => !named.includes(tab))];
  return next.every((tab, at) => tab === own.tabs[at]) ? state : inGroup(state, group, now => ({ ...now, tabs: next }));
}

/** Opens a new group along an edge with a tab that is not in the window yet. */
export function splitWith(state: DockState, group: string, edge: DockEdge, tab: string): DockState {
  if (groupOfTab(state, tab)) return moveTab(state, tab, { group, edge });
  const made = state.made + 1, own: DockGroup = { kind: "group", id: "g" + made, tabs: [tab], active: tab };
  return settle({ ...beside(state, group, edge, own, "b" + made), made, focused: own.id, zoomed: null }, state);
}

function beside(state: DockState, id: string, edge: DockEdge, group: DockGroup, branch: string): DockState {
  const orientation = edge === "left" || edge === "right" ? "horizontal" : "vertical", first = edge === "left" || edge === "top";
  const put = (node: DockNode): DockNode => {
    if (node.id === id) return { kind: "branch", id: branch, orientation, children: first ? [group, node] : [node, group], weights: { [node.id]: 1, [group.id]: 1 } };
    if (node.kind === "group") return node;
    const at = node.children.findIndex(child => child.id === id);
    // Along the branch it stands in already, the two share the one's room and the others keep theirs.
    if (at >= 0 && node.orientation === orientation) {
      const half = (node.weights[id] ?? 1) / 2, children = [...node.children];
      children.splice(first ? at : at + 1, 0, group);
      return { ...node, children, weights: { ...node.weights, [id]: half, [group.id]: half } };
    }
    return { ...node, children: node.children.map(put) };
  };
  return { ...state, root: put(state.root) };
}

export const resizeDock = (state: DockState, branch: string, weights: Readonly<Record<string, number>>): DockState =>
  ({ ...state, root: change(state.root, branch, node => node.kind === "branch" ? { ...node, weights } : node) });

export const zoomGroup = (state: DockState, group: string | null): DockState =>
  ({ ...state, zoomed: group && dockGroups(state.root).length > 1 && dockGroup(state, group) ? group : null, focused: group ?? state.focused });

/** The tab after, or before, the one in front, in the group that has the focus. */
export function cycleTab(state: DockState, by: 1 | -1): DockState {
  const group = dockGroup(state, state.focused);
  if (!group?.active || group.tabs.length < 2) return state;
  return activateTab(state, group.tabs[(group.tabs.indexOf(group.active) + by + group.tabs.length) % group.tabs.length]!);
}

interface Area { id: string; x: number; y: number; w: number; h: number }
const areas = (node: DockNode, x = 0, y = 0, w = 1, h = 1): Area[] => {
  if (node.kind === "group") return [{ id: node.id, x, y, w, h }];
  const whole = node.children.reduce((sum, child) => sum + (node.weights[child.id] ?? 1), 0) || 1;
  let at = 0;
  return node.children.flatMap(child => {
    const part = (node.weights[child.id] ?? 1) / whole, from = at;
    at += part;
    return node.orientation === "horizontal" ? areas(child, x + w * from, y, w * part, h) : areas(child, x, y + h * from, w, h * part);
  });
};

/** The group on that side of the focused one, the one with the longest edge in common. */
export function groupToward(state: DockState, edge: DockEdge): string | null {
  const all = areas(state.root), own = all.find(area => area.id === state.focused), near = .001;
  if (!own) return null;
  const across = edge === "left" || edge === "right";
  const touching = all.filter(area => edge === "left" ? Math.abs(area.x + area.w - own.x) < near : edge === "right" ? Math.abs(area.x - own.x - own.w) < near
    : edge === "top" ? Math.abs(area.y + area.h - own.y) < near : Math.abs(area.y - own.y - own.h) < near)
    .map(area => ({ area, common: across ? Math.min(area.y + area.h, own.y + own.h) - Math.max(area.y, own.y) : Math.min(area.x + area.w, own.x + own.w) - Math.max(area.x, own.x) }))
    .filter(({ common }) => common > near);
  return touching.sort((a, b) => b.common - a.common)[0]?.area.id ?? null;
}

/** Drops tabs that no longer exist from an arrangement kept from last time, and repairs one that does not hold together. */
export function reviveDock(kept: unknown, exists: (tab: string) => boolean): DockState | null {
  const seen = new Set<string>(), ids = new Set<string>();
  const read = (value: unknown): DockNode | null => {
    const node = value as { kind?: unknown; id?: unknown; tabs?: unknown; active?: unknown; children?: unknown; orientation?: unknown; weights?: Record<string, unknown> } | null;
    if (!node || typeof node !== "object" || typeof node.id !== "string" || ids.has(node.id)) return null;
    ids.add(node.id);
    if (node.kind === "group") {
      const tabs = (Array.isArray(node.tabs) ? node.tabs : []).filter((tab): tab is string => typeof tab === "string" && exists(tab) && !seen.has(tab) && !!seen.add(tab));
      return { kind: "group", id: node.id, tabs, active: tabs.find(tab => tab === node.active) ?? tabs[0] ?? null };
    }
    if (node.kind !== "branch" || !Array.isArray(node.children)) return null;
    const children = node.children.map(read).filter(child => child !== null);
    const weights = Object.fromEntries(children.map(child => { const part = Number(node.weights?.[child.id]); return [child.id, part > 0 && Number.isFinite(part) ? part : 1]; }));
    return children.length ? { kind: "branch", id: node.id, orientation: node.orientation === "vertical" ? "vertical" : "horizontal", children, weights } : null;
  };
  const state = kept as Partial<DockState> | null, root = state && typeof state === "object" ? read(state.root) : null;
  if (!root) return null;
  const numbers = [...ids].map(id => Number(id.slice(1))).filter(Number.isFinite);
  return settle({ root, focused: String(state?.focused), zoomed: typeof state?.zoomed === "string" ? state.zoomed : null, made: Math.max(0, ...numbers) });
}
