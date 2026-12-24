import type { FoundAt, FoundIn, Row } from "../gen/views.ts";
import { controls, startControls } from "./press.ts";
import type { Line, Screen } from "./store.ts";
import { family, taskControls, taskLabel } from "./tasks.ts";
import { cast, label, listed, pressLabel, short, ui } from "./translate.ts";
import { groupTitle, matching, settingsRows } from "./settings.ts";

type Destination = { place: string; target?: string; title: string };
type Group = { key: string; title: string; entries: Row[] };

/// Goes to a place: to what a command there acts on, or to the line a search found.
export type Visit = (place: string, target?: string, line?: Line) => void;

/// The lines of a conversation that are here, oldest first.
export const linesOf = (rows: Screen["rows"], session: Row) => rows.get("place/" + session.id)?.children.flatMap(id => rows.get(id) ?? []) ?? [];

/// The line a conversation asked its open question on, once that is here.
export const askedIn = (rows: Screen["rows"], session: Row) => session.question === undefined ? undefined
  : linesOf(rows, session).findLast(({ voice, text }) => voice === "agent" && text === session.question);

/// Where a list entry stands, in one line. A task's sentence already names who has it. A conversation's state follows the names of whoever is in it, a companion's
/// own before the maker's.
export const standing = (row: Row) => [row.kind === "session" && (row.seats ? listed([...new Set(row.seats.map(({ named, role }) => named ?? role))]) : row.named ?? row.who), label(row.detail), untilOf(row)].filter(Boolean).join(" · ");

/// Work says when it scheduled the retry. It may already be under way or have been picked up after a restart.
export const untilOf = ({ until, retryAt }: Row, written = short) => retryAt ? ui("tasks.retryAt") + " " + written(retryAt)
  : until && ui("team.until") + " " + written(until);

/// Whether an entry of the list holds the place on screen: itself, a part of it, or a conversation that works on either.
export const holds = ({ rows, place }: Pick<Screen, "rows" | "place">, entry: string) => family(rows, entry).has(place);

/// The project a task or a conversation belongs to, by the name the host searches it under: its repository, or its workspace where it has none. A conversation
/// on a task belongs where the task does.
function projectOf(row: Row, rows: Screen["rows"]) {
  const { repository, workspace } = (row.within && rows.get(row.within) || row).groups ?? {};
  return repository || workspace;
}

/// A project by the last part of its name or folder, the part a person says.
export const projectName = (name: string) => name.split(/[\\/]/).filter(Boolean).at(-1) ?? name;

/// A task or conversation by its title. One that works on a task is told by the task and who it was.
export function titled(row: Row, rows: Screen["rows"]) {
  const own = label(row.title, row.text) ?? row.id, task = row.within && rows.get(row.within)?.text;
  return task && row.who ? task + " · " + row.who : own;
}

/// The name of the place on screen for the window's accessible name. A conversation inside a task is known by the task, then by who is speaking.
export function here({ rows, place, section }: Pick<Screen, "rows" | "place" | "section">) {
  if (section) return { title: ui(section === "compose" ? "press.branch" : section === "team" ? "nav.members" : "nav.inbox") };
  if (place === "home" || place === "settings") return { title: ui(place === "home" ? "views.home" : "views.settings") };
  const row = rows.get(place), task = row?.within ? rows.get(row.within) : undefined;
  return { title: label(row?.title, task?.text ?? row?.text) ?? ui("views.shell"), who: task && row?.who, signal: row?.signal };
}

/// What the way out of Settings says: the page or the work it leads to, by the name it has there.
export function wayBack(rows: Screen["rows"], stop: Pick<Screen, "place" | "section">) {
  const { title } = here({ ...stop, rows });
  return stop.place === "home" ? ui("settings.back", { place: title }) : ui("settings.backTo", { title });
}

/// Where the person can go in one move: the places they were at last, then whatever is under way or waits for them, then the rest of the list.
export function nearby({ rows, place }: Pick<Screen, "rows" | "place">, visited: readonly string[], room = 8): Row[] {
  const list = rows.get("sessions")?.children ?? [];
  const moving = list.filter(id => rows.get(id)?.section !== "earlier");
  return [...new Set([...visited, ...moving, ...list])].flatMap(id => {
    const row = rows.get(id);
    return row && !row.navigation?.archived && id !== place && (row.kind === "task" || row.kind === "session") ? [row] : [];
  }).slice(0, room);
}

// Everything a person may remember of an entry, in the words they saw: search reads what is drawn, not the ids behind it alone.
export function remembered(row: Row, rows: Screen["rows"]) {
  const { task, navigation: nav, groups, evidence: { request, resolved, missingProvider } } = row;
  return [row.id, label(row.title, row.text), standing(row), row.latest, row.folder, groups?.repository, groups?.role,
    groups?.workspace, groups?.room, nav?.group, nav?.unread ? ui("unread") : undefined, nav?.muted ? ui("muted") : undefined,
    cast(resolved, missingProvider), request?.brief, request?.place.workspace,
    ...row.sessions?.map(id => rows.get(id)?.who) ?? [],
    task?.workspace, task?.branch, task?.brief, task?.result?.text,
    ...task?.notes.map(note => note.text) ?? [], ...task?.materials.flatMap(m => [m.name, m.text]) ?? []];
}

/// Whether something in an entry waits for the person: itself, a part of it, or a conversation that works on either.
export function waitsIn({ rows, status }: Pick<Screen, "rows" | "status">) {
  const needs = new Set(rows.get("attention")?.children);
  for (const card of status?.asks ?? []) if (card.session) needs.add("session/" + card.session);
  return (row: Row) => needs.size > 0 && (needs.has(row.id) || row.children.length + (row.sessions?.length ?? 0) > 0 && [...family(rows, row.id)].some(child => needs.has(child)));
}

// Authored names have their own keys. A group called "active" must neither be
// translated nor swallow the attention section. Keep record order inside a group.
export function find(screen: Screen, query: string) {
  const { rows } = screen;
  const list = rows.get("sessions");
  const by = list?.groupBy ?? "attention";
  const searching = !!query.trim();
  const matches = matching(query);
  const waits = waitsIn(screen);
  const sections = new Map<string, Group>();
  function group(key: string, title: string) {
    if (!sections.has(key)) sections.set(key, { key, title, entries: [] });
    return sections.get(key)!;
  }
  const archived: Group = { key: "archived", title: ui("archived"), entries: [] };
  const pinned = group("pinned", ui("pinnedSessions"));
  for (const state of ["needsYou", "active", "earlier"] as const) group(state, ui(state === "earlier" ? "recent" : state));
  for (const id of list?.children ?? []) {
    const row = rows.get(id);
    if (!row) continue;
    const { navigation: nav, groups, section } = row;
    const name = by === "repository" ? groups?.repository : by === "role" ? groups?.role : nav?.group;
    const asking = waits(row);
    const bucket = nav?.archived ? asking ? sections.get("needsYou")! : archived
      : nav?.pinned ? pinned : by === "attention" && (asking || section) ? sections.get(asking ? "needsYou" : section!)!
      : name ? group(by + "/" + name, by === "repository" ? projectName(name) : name) : group("ungrouped", ui("ungrouped"));
    if (searching && !matches(...remembered(row, rows), section && ui(section), bucket.title)) continue;
    bucket.entries.push(row);
  }
  const groups = [...sections.values(), archived].filter(g => g.entries.length);
  const links: Destination[] = [];
  if (searching) {
    // A part and a task's conversations stand under their task in the list. Search leads straight to each.
    const listed = new Set(list?.children);
    for (const row of rows.values())
      if ((row.kind === "task" || row.kind === "session") && !listed.has(row.id) && matches(...remembered(row, rows)))
        links.push({ title: [label(row.title, row.text), row.who, row.groups?.repository, row.groups?.room].filter(Boolean).join(" · "), place: row.id });
    links.push(...commands(screen, query));
  }
  return { groups, links, by };
}

// What can be done from here, by the words on the control that does it.
function commands({ rows, place, status, settings }: Screen, query: string): Destination[] {
  const matches = matching(query), links: Destination[] = [];
  function link(title: string, place: string, target?: string) {
    if (matches(title, target)) links.push({ title, place, target });
  }
  link(ui("views.home"), "home");
  link(ui("nav.assistant"), "home", "assistant");
  link(ui("nav.members"), "home", "team");
  link(ui("nav.inbox"), "home", "attention");
  link(ui("tasks.new"), "home", "brief");
  link(ui("newSession"), "home", "direct");
  link(ui("views.settings"), "settings", "settingsSearch");
  link(ui("accounts.title"), "settings", "accounts");
  link(ui("settings.roles"), "settings", "roles");
  link(ui("settings.permissions"), "settings", "permissions");
  link(ui("settings.extensions"), "settings", "extensions");
  for (const { id, title } of rows.get("plugins")?.plugins ?? []) link(ui("plugins.title") + " · " + title, "settings", "plugin/" + id);
  for (const { group, title, target } of settingsRows(settings, query)) links.push({ title: groupTitle(group) + " · " + title, target, place: "settings" });
  link(ui("origins") + " · " + ui("press.preview"), "home", "origins");
  startControls(name => link(pressLabel(name), "home", name));
  const current = rows.get(place);
  if (current?.kind === "session") {
    const { header, composer } = controls(current, status?.asks);
    for (const name of [...header, ...composer]) link(pressLabel(name), place, name);
  }
  if (current?.task) for (const name of Object.values(taskControls(current)).flat()) link(taskLabel(name), place, name);
  return links;
}

/// One thing the search can go to: a task or conversation, a line in one, a project to look inside, or a command.
export type Result = { key: string; title: string; place: string; target?: string; row?: Row; hit?: FoundAt; project?: string; number?: number };
export type Shelf = { key: "recent" | "works" | "projects" | "commands"; title: string; results: Result[] };

/// How much of a shelf stands before the person asks for all of it.
export const few = { recent: 8, works: 6, projects: 4, commands: 5 };

/// What the words typed so far lead to without asking the host. With no words it is where the person was last. Inside a project it is that
/// project alone. A title that holds the words comes before an entry that holds them anywhere else, and among either what moved last comes first, with what
/// was put away after all the rest. A project nobody has worked in is found as well.
export function seek(screen: Screen, words: string, project?: string): Shelf[] {
  const { rows, place } = screen;
  const searching = !!words.trim(), matches = matching(words);
  const recent = rows.get("sessions")?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const { groups, links } = find(screen, words);
  const matched = new Set(groups.flatMap(group => group.entries));
  const within = (row: Row) => !project || projectOf(row, rows) === project;
  const work = (row: Row): Result => ({ key: row.id, title: titled(row, rows), place: row.id, row });
  const away = (row: Row) => Number(!!row.navigation?.archived), moved = (row: Row) => Date.parse(row.quiet ?? row.at);
  const works = [...recent.filter(row => matched.has(row)), ...links.flatMap(link => link.target ? [] : rows.get(link.place) ?? [])].filter(within);
  if (searching) works.sort((a, b) => away(a) - away(b) || moved(b) - moved(a));
  const titles = searching ? works.filter(row => matches(titled(row, rows))) : [];
  const first = new Set(titles);

  const projects = new Map<string, number>();
  if (!project) {
    for (const row of recent) {
      const name = projectOf(row, rows);
      if (name && matches(name)) projects.set(name, (projects.get(name) ?? 0) + 1);
    }
    if (searching) for (const { repository } of rows.values()) if (repository && !projects.has(repository.name) && matches(repository.name)) projects.set(repository.name, 0);
  }
  const command = ({ title, place, target }: Destination): Result => ({ key: place + "#" + (target ?? ""), title, place, target });
  const start = searching ? links.filter(link => link.target || !rows.has(link.place))
    : [{ title: ui("tasks.new"), place: "home", target: "brief" }, { title: ui("views.home"), place: "home" },
      { title: ui("views.settings"), place: "settings", target: "settingsSearch" }];
  const shelves: Shelf[] = [
    searching ? { key: "works", title: ui("recall.works"), results: [...titles, ...works.filter(row => !first.has(row))].map(work) }
      : { key: "recent", title: ui("recent"), results: works.filter(row => project || !row.navigation?.archived && !holds(screen, row.id)).map(work) },
    { key: "projects", title: ui("projects"), results: [...projects].map(([name, number]) =>
      ({ key: "project/" + name, title: projectName(name), place, project: name, number })) },
    { key: "commands", title: ui("commands"), results: project ? [] : start.map(command) },
  ];
  return shelves.filter(shelf => shelf.results.length);
}

/// The lines a search of the whole record found, as places to go. A place this window no longer lists has nothing to open.
export function recalled(places: FoundIn[], rows: Screen["rows"]) {
  return places.flatMap(({ place, total, lines }) => {
    const row = rows.get(place);
    return row ? [{ row, total, title: titled(row, rows),
      results: lines.map((hit): Result => ({ key: place + "@" + hit.row, title: hit.match, place, row, hit })) }] : [];
  });
}
