import type { Row, SessionNavigation } from "../gen/views.ts";
import type { Screen } from "./store.ts";
import { label, say, ui } from "./translate.ts";

type Destination = { place: string; target?: string; title: string };
type Group = { key: string; title: string; sessions: Row[] };

export function readPosition(nav: SessionNavigation, view: {
  focused: boolean; visible: boolean; foot: boolean; ready: boolean;
}, visitingMark?: number) {
  if (!view.focused || !view.visible || !view.foot || !view.ready) return;
  if (nav.marked && nav.marked !== visitingMark) return;
  if (nav.seen < nav.position || nav.marked) return nav.position;
}

// Authored names have their own keys. A group called "active" must neither be
// translated nor swallow the attention section. Keep record order inside a group.
export function find(screen: Screen, query: string) {
  const { rows, place, status } = screen;
  const list = rows.get("sessions");
  const by = list?.groupBy ?? "attention";
  const terms = query.trim().toLowerCase().match(/\S+/g);
  function matches(...fields: (string | undefined)[]) {
    const text = fields.join(" ").toLowerCase();
    return !terms || terms.every(term => text.includes(term));
  }
  const sections = new Map<string, Group>();
  function group(key: string, title: string) {
    if (!sections.has(key)) sections.set(key, { key, title, sessions: [] });
    return sections.get(key)!;
  }
  const pinned = group("pinned", ui("pinnedSessions"));
  const asks = new Set(status?.asks.map(card => card.session));
  for (const state of ["needsYou", "active", "earlier"] as const) group(state, ui(state));
  for (const id of list?.children ?? []) {
    const row = rows.get(id);
    if (!row) continue;
    const { navigation: nav, evidence: { request, resolved } } = row;
    const section = request && asks.has(request.session) ? "needsYou" : row.section;
    const repository = request?.place.repository ?? row.folder;
    if (terms && !matches(id, label(row.title, row.text), request?.brief, row.latest, row.folder, repository, request?.place.workspace,
      request?.role, nav?.group, resolved?.provider, resolved?.account, resolved?.model, label(row.detail),
      section && ui(section), nav?.unread ? ui("unread") : undefined, nav?.pinned ? pinned.title : undefined)) continue;
    const name = by === "repository" ? repository : by === "role" ? request?.role : nav?.group;
    const bucket = nav?.pinned ? pinned : by === "attention" && section ? sections.get(section)!
      : name ? group(by + "/" + name, name) : group("ungrouped", ui("ungrouped"));
    bucket.sessions.push(row);
  }
  const groups = [...sections.values()].filter(g => g.sessions.length);
  const links: Destination[] = [];
  function link(title: string, place: string, target?: string) {
    if (matches(title, target)) links.push({ title, place, target });
  }
  if (terms) {
    for (const row of rows.values()) if (row.kind === "task" && row.text) link(row.text, "home", row.id);
    link(ui("views.home"), "home");
    link(ui("newSession"), "home", "brief");
    link(ui("origins") + " · " + ui("press.preview"), "home", "settings");
    link(ui("press.groupBy"), place, "groupBy");
    for (const name of ["folder", "preview", "start"]) link(say({ key: "press." + name }), "home", name);
    const current = rows.get(place);
    for (const name of current?.acts ?? []) {
      if ((name === "send" || name === "interrupt") && asks.has(current?.evidence.request?.session)) continue;
      link(say({ key: "press." + name }), place, name);
    }
  }
  return { groups, links, by };
}
