import type { ConversationArrangement, ConversationGrouping, ConversationListItem, ConversationProject, ConversationSection, RunState } from "@daoris/ui/conversation";
import type { Repository, Row, Signal } from "../gen/views.ts";
import { holds, titled, waitsIn } from "../core/navigation.ts";
import { answersTo } from "../core/handing.ts";
import { gistOf } from "../core/outputs.ts";
import { newRooms, registered, siteAt, sites as everywhere, staffed } from "../core/opening.ts";
import { stands } from "../core/running.ts";
import type { Rows, Store } from "../core/store.ts";
import { team } from "../core/team.ts";
import { unsentAt } from "../core/unsent.ts";
import { aboveOf, holdsRooms, homeOf, keyOf, placeName, sameFolder, type Site } from "../core/where.ts";
import { label, lang, ui } from "../core/translate.ts";
import { kept } from "../core/kept.ts";
import { partner, seated } from "../molecules/people.ts";
import { edit } from "../core/pressing.ts";

// The row's own mark. A conversation at rest waits for something other than the person while it is still under way.
const marks: Record<Signal, RunState> = { you: "needs-you", live: "running", rest: "waiting", ok: "done", fail: "failed", person: "idle", move: "waiting" };
export const runOf = ({ signal, section }: Pick<Row, "signal" | "section">): RunState => signal === "rest" && section === "earlier" ? "idle" : marks[signal ?? "person"];

/// What each project is called in the list: the last part of its name or folder. Where another one ends in the same word, the folders above tell them apart.
export function namesOf(projects: readonly string[]): Map<string, string> {
  const tail = (project: string, parts: number) => project.split(/[\\/]/).filter(Boolean).slice(-parts).join("/") || project;
  return new Map(projects.map(project => {
    const others = projects.filter(other => !sameFolder(other, project)), most = project.split(/[\\/]/).length;
    let parts = 1;
    while (parts < most && others.some(other => tail(other, parts).toLowerCase() === tail(project, parts).toLowerCase())) parts++;
    return [project, tail(project, parts)];
  }));
}

/// The places work can stand under, each by its own key: every registered project, whether anyone has worked in it or not, the folders and workspaces that
/// work is in, and the rooms within them. A workspace that shares its name with one of the others says that it is one. A room goes by its own name under the
/// place that holds it. What belongs to no project is the assistant's.
function projectsOf(repos: readonly Repository[], homes: ReadonlyMap<string, Site>): ConversationProject[] {
  const inside = (site: Site) => site.kind === "none" && !!site.room, tops = [...homes].filter(([, site]) => !inside(site));
  const names = namesOf([...new Set(tops.map(([, site]) => placeName(site)))]), titles = tops.map(([id, site]) => ({ id, site, title: names.get(placeName(site))! }));
  return [{ id: "", title: ui("nav.assistant") }, ...titles.map(({ id, site, title }): ConversationProject => {
    const place = { id, title, rooms: holdsRooms(site) };
    if (site.kind === "none") return { ...place, title: titles.some(other => other.id !== id && other.title.toLowerCase() === title.toLowerCase()) ? title + " · " + ui("workspace") : title, detail: ui("where.workspace"), icon: "layers" };
    return { ...place, detail: site.kind === "project" ? site.repo.folder : site.kind === "folder" ? site.folder : ui("where.gone.short") };
  }), ...[...homes].flatMap(([id, site]): ConversationProject[] => inside(site) ? [{ id, title: placeName(site), within: keyOf(aboveOf(repos, site)), detail: ui("room"), icon: "hash" }] : [])];
}

// What each place is called away from its own line in the list: a room after the one that holds it.
function calledOf(places: readonly ConversationProject[]): Map<string, string> {
  const titles = new Map(places.map(({ id, title }) => [id, title]));
  return new Map(places.map(({ id, title, within }) => [id, within === undefined ? title : titles.get(within) + " / " + title]));
}

// Each place once, with the one that holds it.
const mapped = (repos: readonly Repository[], sites: Iterable<Site>) =>
  new Map([...sites].flatMap(site => [aboveOf(repos, site), site]).flatMap((site): [string, Site][] => keyOf(site) ? [[keyOf(site), site]] : []));

/// What the place new work begins in is called, told apart as it is in the list, a room after its project. Nowhere in particular has no name.
export function placeAt(store: Store): string | undefined {
  const now = siteAt(store), id = keyOf(now), repos = registered(store);
  return id ? calledOf(projectsOf(repos, mapped(repos, [...everywhere(store), now]))).get(id) : undefined;
}

// The mark beside a title already says that an agent is at it. These say no more, and come and go with every act.
const plain = new Set(["views.state.Working", "views.state.Acting"]);

/// One task or conversation as an entry of the list. What it says, who is on it and whether something waits come from its row as the host sent it. One that
/// waits for the person is shown as that wherever the wait is inside it, and is never put away while it does.
function itemOf(row: Row, rows: Rows, asking: boolean, unsent?: string, project?: string): ConversationListItem {
  const { id, navigation: nav } = row, members = team(rows, id).map(member => member.row);
  const parent = row.within ? rows.get(row.within) : undefined;
  // The page that is open knows what the change under way is. Of any other there is only what the host says.
  const now = stands(rows, row);
  return kept(row, "item", [lang, unsent, asking, project, parent, now, ...members], () => {
    const { role } = (parent ?? row).groups ?? {};
    return {
      id, title: titled(row, rows), at: row.quiet ?? row.at, state: asking ? "needs-you" : runOf(row), now: (asking || row.signal === "you") && row.question || (plain.has(row.detail?.key ?? "") ? undefined : now),
      preview: row.question ?? row.latest ?? (row.task?.result && gistOf(row.task.result)) ?? row.task?.brief,
      draft: !!unsent, draftText: unsent, unread: nav?.unread ? 1 : 0, pinned: nav?.pinned, archived: nav?.archived && !asking,
      section: nav?.group, project, role: role || undefined, participants: [...new Set(row.seats?.map(seat => seated(seat)) ?? members.map(member => partner(member)))],
    };
  });
}

// A part that was handed out, where it is being done. It says how it stands and whose request it is, also once it is done. The request or the conversation it belongs to has the wait and everything the person can arrange.
function partOf(row: Row, project: string | undefined, from: string, archived: boolean, unsent?: string): ConversationListItem {
  return kept(row, "part", [lang, project, from, archived, unsent], () => ({ draft: !!unsent, draftText: unsent, id: row.id, archived, title: row.text ?? row.id, at: row.quiet ?? row.at, state: row.signal === "you" ? "waiting" : runOf(row),
    now: label(row.detail), origin: ui("branch.from", { title: from }), project, role: row.groups?.role || undefined, fixed: true }));
}

// Whose arranging a part goes by: the request at the very top, or the conversation it began in, which is nobody's part even where it is told what it is
// working for. Two that point at each other end where they meet.
function rootOf(rows: Rows, lead: Row): Row {
  const seen = new Set<string>();
  for (let up: Row | undefined = lead; up && !seen.has(up.id); up = up.kind === "session" ? undefined : answersTo(rows, up)) {
    seen.add(up.id);
    lead = up;
  }
  return lead;
}

// The entry that a place is reached through: its own, or the nearest one that holds it. A task read from elsewhere comes without its parts, so a part goes by what
// it answers to.
function entryOf(rows: Rows, entries: readonly Pick<Row, "id">[], place: string): string | undefined {
  const seen = new Set<string>();
  for (let at = rows.get(place); at && !seen.has(at.id); at = answersTo(rows, at)) {
    const { id } = seen.add(at.id) && at, found = entries.find(entry => entry.id === id) ?? entries.findLast(entry => holds({ rows, place: id }, entry.id));
    if (found) return found.id;
  }
}

/// The list in the order the host keeps, with the sections the person named and the places the work is in. The conversations inside a task are reached through
/// the task, and so are its parts. Under projects, one that went to another project or room stands there too and is archived with the request. What one agent
/// handed out from its own conversation has no request around it, so it stands in the list wherever it is done. `sites` is where beginning under each line
/// leads. A room stands while something in it is not put away, and one just opened until then. The place where new work is about to begin, `begins`, stays in sight.
export function listOf(store: Store, begins?: string): { items: ConversationListItem[]; sections: ConversationSection[]; projects: ConversationProject[]; sites: ReadonlyMap<string, Site> } {
  const screen = store.read(), { rows, place } = screen, waits = waitsIn(screen), repos = registered(store);
  const listed = rows.get("sessions")?.children.flatMap(id => rows.get(id) ?? []) ?? [], home = (row: Row) => homeOf(repos, rows, row), known = new Set(listed);
  const parts = groupingOf(rows.get("sessions")?.groupBy) !== "project" ? [] : store.list("task").flatMap(row => {
    const lead = answersTo(rows, row), at = keyOf(home(row));
    if (!lead || known.has(row) || lead.kind !== "session" && (!at || at === keyOf(home(lead)))) return [];
    const root = rootOf(rows, lead);
    return [{ row, lead, archived: !!root.navigation?.archived && !waits(root) }];
  });
  const fresh = newRooms(store), sites = mapped(repos, [...repos.map((repo): Site => ({ kind: "project", repo })), ...[...listed, ...parts.map(({ row }) => row)].map(home), ...fresh, ...staffed(store)]);
  const places = projectsOf(repos, sites), called = calledOf(places), under = (row: Row) => keyOf(home(row)) || undefined;
  const names = new Set([...listed.flatMap(row => row.navigation?.group || []), ...store.look().empty]);
  // Words that wait anywhere in a piece of work are told on the nearest entry that holds them. Those of the page on screen are in sight there.
  const entries = [...listed, ...parts.map(({ row }) => row)], unsent = new Map<string, string>();
  for (const { place: at, text } of unsentAt(store, at => at !== place)) {
    const id = entryOf(rows, entries, at);
    if (id && !unsent.has(id)) unsent.set(id, text);
  }
  const items = [...listed.map(row => itemOf(row, rows, waits(row), unsent.get(row.id), under(row))),
    ...parts.map(({ row, lead, archived }) => partOf(row, under(row), lead.kind === "session" ? titled(lead, rows) : called.get(under(lead) ?? "") ?? placeName(home(lead)), archived, unsent.get(row.id)))];
  const open = new Set(items.flatMap(item => item.archived ? [] : item.project ?? [])), empty = new Set(fresh.map(keyOf));
  const projects = places.map(place => begins && place.id === begins ? { ...place, kept: true } : place).map(place => place.within === undefined || open.has(place.id) ? place : empty.has(place.id) ? { ...place, removable: true } : { ...place, archived: true });
  return { items, sections: [...names].map(name => ({ id: name, title: name })), projects, sites };
}

/// The entry that is on screen, or the nearest one that holds it. A conversation and what it handed out hold each other, so its own entry comes first.
export function currentOf(store: Store, items: readonly ConversationListItem[]): string | undefined {
  const screen = store.read();
  return entryOf(screen.rows, items, screen.place);
}

/// Each window reads the same grouping. Only the default changed, so every explicit choice still has its original meaning.
const groupings = { repository: "project", attention: "time", role: "role", named: "none" } as const satisfies Record<string, ConversationGrouping>;
export const offered: ConversationGrouping[] = Object.values(groupings);
export const groupingOf = (by = "repository"): ConversationGrouping => (groupings as Record<string, ConversationGrouping>)[by] ?? "project";
export const groupedBy = (grouping: ConversationGrouping) => Object.entries(groupings).find(([, name]) => name === grouping)?.[0];

/// What the person did to the list with the pointer or a menu, as the edits the host keeps. A section is the name its entries carry, so one that holds nothing
/// yet is remembered by this window alone. Each edit waits for the one before it, so an entry is never moved on an old picture of itself.
export async function arrange(store: Store, change: ConversationArrangement) {
  const row = (id: string) => store.read().rows.get(id), { empty } = store.look();
  const put = async (id: string, name = "") => { const now = row(id); if (now?.navigation && (now.navigation.group ?? "") !== name) await edit(store, now, "group", name); };
  const turn = async (id: string, mark: "pinned" | "archived", to: boolean, verb: string) => { const now = row(id); if (now?.navigation && now.navigation[mark] !== to) await edit(store, now, verb); };
  const inside = (name: string) => store.read().rows.get("sessions")?.children.filter(id => row(id)?.navigation?.group === name) ?? [];
  switch (change.type) {
    case "place":
      for (const id of change.ids) {
        await turn(id, "archived", false, "unarchive");
        if (change.to.to === "pinned") await turn(id, "pinned", true, "pin");
        else {
          await turn(id, "pinned", false, "unpin");
          await put(id, change.to.section);
        }
      }
      break;
    case "create":
      store.arrange({ empty: [...new Set([...empty, change.title])] });
      for (const id of change.ids) {
        await turn(id, "pinned", false, "unpin");
        await put(id, change.title);
      }
      break;
    case "rename":
      store.arrange({ empty: [...new Set([...empty.filter(name => name !== change.id), change.title])] });
      for (const id of inside(change.id)) await put(id, change.title);
      break;
    case "remove":
      for (const id of inside(change.id)) await put(id);
      store.arrange({ empty: store.look().empty.filter(name => name !== change.id) });
  }
}
