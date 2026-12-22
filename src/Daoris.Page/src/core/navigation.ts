import type { Row, SessionNavigation } from "../gen/views.ts";
import { controls, startControls } from "./press.ts";
import type { Screen } from "./store.ts";
import { cast, label, pressLabel, ui } from "./translate.ts";
import { matching, settingsRows } from "./settings.ts";

type Destination = { place: string; target?: string; title: string };
export type Listing = { row: Row; display: ReturnType<typeof describe> };
type Group = { key: string; title: string; sessions: Listing[] };

function describe(row: Row) {
  const { request, resolved, missingProvider } = row.evidence;
  const place = request?.place.repository ?? request?.place.workspace ?? (request?.task ? undefined : row.folder);
  return {
    title: label(row.title, row.text), latest: row.latest, folder: place === row.folder ? undefined : row.folder,
    meta: [request?.role, cast(resolved, missingProvider), place].filter(Boolean).join(" · "),
    unread: row.navigation?.unread ? ui("unread") : undefined,
    muted: row.navigation?.muted ? ui("muted") : undefined,
    detail: label(row.detail),
  };
}

export function readPosition(nav: SessionNavigation, view: {
  focused: boolean; visible: boolean; foot: boolean; ready: boolean;
}, visitingMark?: number) {
  if (!view.focused || !view.visible || !view.foot || !view.ready) return;
  if (nav.marked && nav.marked !== visitingMark) return;
  if (nav.seen < nav.position || nav.marked) return nav.position;
}

export function taskFilter(rows: Screen["rows"], query: string) {
  const matches = matching(query);
  return (row: Row) => {
    const task = row.task;
    if (!task) return matches(row.text, row.id);
    const holder = task.holder ? rows.get(task.holder) : undefined;
    return matches(row.text, row.id, task.repository, task.workspace, task.role, task.branch, label(row.state),
      label(row.detail), holder && cast(holder.evidence.resolved), holder?.text, task.brief, task.result?.text,
      ...task.notes.map(n => n.text), ...(task.materials ?? []).flatMap(m => [m.name, m.text]));
  };
}

// Authored names have their own keys. A group called "active" must neither be
// translated nor swallow the attention section. Keep record order inside a group.
export function find(screen: Screen, query: string) {
  const { rows, place, status } = screen;
  const list = rows.get("sessions");
  const by = list?.groupBy ?? "attention";
  const terms = query.trim().toLowerCase().match(/\S+/g);
  const matches = matching(query);
  const sections = new Map<string, Group>();
  function group(key: string, title: string) {
    if (!sections.has(key)) sections.set(key, { key, title, sessions: [] });
    return sections.get(key)!;
  }
  const archived: Group = { key: "archived", title: ui("archived"), sessions: [] };
  const pinned = group("pinned", ui("pinnedSessions"));
  const asks = new Set(status?.asks.map(card => card.session));
  for (const state of ["needsYou", "active", "earlier"] as const) group(state, ui(state));
  for (const id of list?.children ?? []) {
    const row = rows.get(id);
    if (!row) continue;
    const { navigation: nav, evidence: { request } } = row;
    const asking = request && asks.has(request.session);
    const section = asking ? "needsYou" : row.section;
    const repository = request?.place.repository ?? row.folder;
    const display = describe(row);
    const name = by === "repository" ? repository : by === "role" ? request?.role : nav?.group;
    // An idle chat also waits for the person. Only an outstanding decision needs to break through an archive.
    const bucket = nav?.archived ? asking ? sections.get("needsYou")! : archived
      : nav?.pinned ? pinned : by === "attention" && section ? sections.get(section)!
      : name ? group(by + "/" + name, name) : group("ungrouped", ui("ungrouped"));
    if (terms && !matches(...Object.values(display), id, request?.brief, request?.place.workspace,
      nav?.group, section && ui(section), bucket.title)) continue;
    bucket.sessions.push({ row, display });
  }
  const groups = [...sections.values(), archived].filter(g => g.sessions.length);
  const links: Destination[] = [];
  function link(title: string, place: string, target?: string) {
    if (matches(title, target)) links.push({ title, place, target });
  }
  if (terms) {
    const matchesTask = taskFilter(rows, query);
    for (const row of rows.values()) if (row.kind === "task" && row.text && matchesTask(row))
      links.push({ title: [row.text, row.task?.workspace, row.task?.repository].filter(Boolean).join(" · "), place: "home", target: row.id });
    link(ui("views.home"), "home");
    link(ui("newSession"), "home", "brief");
    link(ui("tasks.new"), "home", "newTask");
    link(ui("views.settings"), "settings", "settingsSearch");
    link(ui("accounts.title"), "settings", "accounts");
    link(ui("settings.roles"), "settings", "roles");
    link(ui("settings.permissions"), "settings", "permissions");
    for (const { title, target } of settingsRows(screen.settings, query)) links.push({ title, target, place: "settings" });
    link(ui("origins") + " · " + ui("press.preview"), "home", "origins");
    link(ui("press.groupBy"), place, "groupBy");
    startControls(name => link(pressLabel(name), "home", name));
    const current = rows.get(place);
    if (current?.kind === "session") {
      const { header, composer } = controls(current, status?.asks);
      for (const name of [...header, ...composer]) link(pressLabel(name), place, name);
    }
  }
  return { groups, links, by };
}
