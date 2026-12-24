import type { PressReply, Repository, SettingsView } from "../gen/views.ts";
import { folderOf } from "./branches.ts";
import { roleOf } from "./circle.ts";
import { rooms, type Ground } from "./handing.ts";
import { placeOf, union, type Draft } from "./press.ts";
import { regularAt } from "./regulars.ts";
import type { Rows, Store } from "./store.ts";
import { aboveOf, homeOf, keyOf, placed, placeName, projectAt, roomIn, sameFolder, siteOf, type Site } from "./where.ts";

/// A few requests to begin from. Picking one puts its words in the box, where they can still be changed.
export const tries = ["home.try.notes", "home.try.invite", "home.try.compare"] as const;

export const registered = (store: Store): Repository[] => store.list("repository").flatMap(row => row.repository ?? []);

/// Where the opening's work goes, as the registrations stand now.
export const siteAt = (store: Store) => siteOf(registered(store), store.actions.draft("home"));

/// What the chosen place is, or stands in: the project or the workspace of a room, and the folder that was named beside one.
export const holderAt = (store: Store): Site => {
  const site = siteAt(store), repos = registered(store);
  return site.kind === "none" && site.folder ? siteOf(repos, { folder: site.folder }) : aboveOf(repos, site);
};

// A project may have moved since it was chosen. Its registration says where it is.
const moved = ({ repository, folder, branch }: Draft, repo: Repository) => repository !== repo.name || folder !== repo.folder || branch !== repo.line;

/// The place whose settings the opening's work goes by, as its press names it. What the person wrote beside a project or a folder counts. None for a project
/// that is registered no more.
export function startsAt(store: Store, draft: Draft = store.actions.draft("home")): Ground | undefined {
  const site = siteOf(registered(store), draft), workspace = draft.workspace?.trim() || undefined;
  if (site.kind === "gone") return;
  if (site.kind !== "project") return { workspace, room: site.kind === "none" ? site.room : undefined };
  // Work gives a request the workspace of the registration where none is named. A conversation is told none.
  return { repository: site.repo.name, workspace: workspace ?? (draft.direct && !moved(draft, site.repo) ? undefined : site.repo.workspace) };
}

/// Hands over what the opening holds: to one agent, or to the team as a request. The person goes along once it is on record, unless they have gone
/// elsewhere by then. What they wrote leaves the box only when it has arrived. Nothing goes out for a project that is registered no more.
export function hand(store: Store, version: number, direct: boolean, staff = true) {
  const { actions, tasks } = store, draft = actions.draft("home"), { group, workspace } = draft, site = siteAt(store);
  if (site.kind === "gone") return;
  if (site.kind === "project" && moved(draft, site.repo))
    actions.edit("home", { repository: site.repo.name, folder: site.repo.folder, branch: site.repo.line, workspace: workspace || site.repo.workspace });
  const settled = (reply: PressReply) => {
    const place = placeOf(reply);
    if (!place || !group) return;
    if (actions.draft("home").group === group) actions.edit("home", { group: undefined });
    file(store, place, group);
  };
  return direct ? actions.run("home", version, "start", undefined, settled) : tasks.open(version, staff, settled);
}

// New work is listed a moment after the reply that names it. It goes under its heading then.
function file(store: Store, place: string, group: string) {
  const look = () => {
    const row = store.read().rows.get(place);
    if (!row?.navigation) return;
    stop();
    void store.actions.run(place, row.version, "group", { text: group });
  };
  const stop = store.subscribe(look);
  look();
}

// Whoever is spoken to directly works where the person was last at work, unless they have said where. Work that is checked goes only where the person chose, so
// a place that was only guessed is not carried over to it.
function placing(store: Store, direct: boolean): Partial<Draft> {
  const { folder, repository, workspace, room, guessed } = store.actions.draft("home");
  if (!direct) return { direct: undefined, ...guessed ? placed([]) : undefined };
  const last = folder === undefined && ![repository, workspace, room].some(name => name?.trim()) ? folders(store.read().rows)[0] : undefined;
  return { direct: true, ...last ? { ...placed(registered(store), last), guessed: true } : undefined };
}

/// Names one agent for the opening by its role, and nobody in particular.
export const address = (store: Store, role?: string) =>
  store.actions.edit("home", { ...placing(store, true), role, companion: undefined, others: undefined, fixedRoles: undefined, met: undefined });

/// Gives the opening to the team. Where the work goes stays as the person chose it.
export const everyone = (store: Store, role?: string) =>
  store.actions.edit("home", { ...placing(store, false), role, companion: undefined, others: undefined, fixedRoles: undefined, met: undefined });

/// The roles named for the opening, each once: the one agent's or the task's, and those of everybody who was chosen.
export function chosenRoles(store: Store): string[] {
  const { role, others = [] } = store.actions.draft("home");
  return union([role, ...others.map(one => one.role)].flatMap(role => role?.trim() || [])) ?? [];
}

// What someone comes as where the person said nothing else: what they usually do there, what they did last if the place has such a role, or else its first
// one. Nobody gets a role of another place, so until this one was read there may be none.
function suggested(store: Store, at: Ground, id: string, otherwise = "") {
  const { rows, settings } = store.read(), names = store.roles.at(at).roles?.map(({ name }) => name), last = roleOf(rows, id);
  return regularAt(settings, at, id)?.role || (last && (!names?.length || names.includes(last)) ? last : otherwise || names?.[0] || "");
}

/// Resolve the people and their roles together, against the destination of this edit (even a guessed folder). A role the person picked follows its
/// companion through a reorder or a move. A role suggested by a project belongs to that project alone.
function position(store: Store, change: Partial<Draft>, ids?: readonly string[]) {
  const { actions } = store, draft = actions.draft("home"), { companion, others = [], role, fixedRoles } = draft;
  const [first, ...rest] = ids ?? (companion ? [companion, ...others.map(one => one.companion)] : []);
  if (!first) return actions.edit("home", change);
  const place = startsAt(store, { ...draft, ...change }), at = place ?? {};
  if (place) void store.roles.ask(place);
  const as = (id: string) => fixedRoles?.includes(id) ? (id === companion ? role : others.find(one => one.companion === id)?.role) ?? ""
    : suggested(store, at, id, companion ? undefined : role?.trim());
  actions.edit("home", { ...change, companion: first, role: as(first) || undefined, fixedRoles: union(fixedRoles?.filter(id => !ids || ids.includes(id))),
    met: first === companion ? draft.met : undefined, others: rest.length ? rest.map(companion => ({ companion, role: as(companion) })) : undefined });
}

/// Settings may change while the opening is waiting. Only a change to who does what here concerns it.
export function refreshRoles(store: Store, before?: SettingsView) {
  const { companion, others = [], fixedRoles } = store.actions.draft("home");
  if (!companion) return;
  const { settings } = store.read(), at = startsAt(store) ?? {};
  if ([companion, ...others.map(one => one.companion)].some(id => !fixedRoles?.includes(id) && regularAt(before, at, id)?.role !== regularAt(settings, at, id)?.role))
    position(store, {});
}

/// What a place has can arrive after it was chosen. Whoever has no role by then, or one that came along from elsewhere and is not had there, gets theirs. A role
/// the person picked stays, and so does the one of somebody they met in another conversation.
export function settleRoles(store: Store) {
  const { companion, role, others = [], fixedRoles, met } = store.actions.draft("home"), at = startsAt(store), names = at && store.roles.at(at).roles?.map(({ name }) => name);
  if (!companion || !names?.length) return;
  const as = (id: string, role = "") => names.includes(role) || fixedRoles?.includes(id) || met && id === companion ? role : suggested(store, at!, id);
  const first = as(companion, role), rest = others.map(one => ({ ...one, role: as(one.companion, one.role) }));
  if (first !== (role ?? "") || rest.some((one, i) => one.role !== others[i]!.role)) store.actions.edit("home", { role: first || undefined, others: rest.length ? rest : undefined });
}

/// A word to somebody is a direct conversation, unless one person's work was to be checked by another. With nobody left the opening goes to the team.
export function gather(store: Store, ids: readonly string[]) {
  if (!ids.length) return everyone(store);
  const { direct, companion } = store.actions.draft("home");
  position(store, placing(store, !!direct || !companion || ids.length > 1), ids);
}

/// Goes on with somebody the person had in another conversation, alone and in no project (note 167). They come as who they are and in the role they had there. The
/// place, whoever else was chosen and what was said stay behind. Words already waiting here are the person's own and stay.
export function meet(store: Store, companion: string, role: string, from: string) {
  enter(store, { kind: "none" });
  store.actions.edit("home", { direct: true, companion, role: role || undefined, others: undefined, fixedRoles: undefined, met: from });
}

/// Changes what one of those who were chosen comes as. An empty field can be filled from the next project again.
export function assign(store: Store, id: string | undefined, role: string) {
  const { companion, others, fixedRoles } = store.actions.draft("home");
  if (!id) return store.actions.edit("home", { role });
  const chosen = union(fixedRoles?.filter(who => who !== id), role.trim() ? [id] : []);
  store.actions.edit("home", { fixedRoles: chosen, ...id === companion ? { role } : { others: others?.map(one => one.companion === id ? { ...one, role } : one) } });
}

/// Has what the chosen companion does checked by another agent, as a task, or speaks to them directly again.
export const check = (store: Store, on: boolean) => position(store, placing(store, !on));

/// What the person named beside a project or folder makes the folder theirs.
export const scope = (store: Store, key: "room" | "workspace", text: string) => position(store, { [key]: text, guessed: undefined });

/// Puts the work somewhere: a project, a folder, a workspace or a room that needs neither, or nowhere. A project that is registered no more keeps its name, so the
/// opening can say so.
export function choose(store: Store, site: Site) {
  store.actions.forget("home", "folder");
  position(store, site.kind === "gone" ? { ...placed([]), repository: site.name }
    : site.kind === "none" ? { ...placed([], site.folder ?? ""), workspace: site.workspace, room: site.room }
    : placed(registered(store), site.kind === "project" ? site.repo.folder : site.folder));
}

/// What the person picks among the places offered. One that stands already keeps its room and what was said beside it, and a guess they pick is theirs. A
/// folder is looked at by the host before the work goes there.
export function take(store: Store, site: Site) {
  if (keyOf(site) && keyOf(site) === keyOf(holderAt(store))) store.actions.edit("home", { guessed: undefined });
  else if (site.kind === "folder") void bring(store, site.folder);
  else choose(store, site);
}

/// Goes to the start from a line of the list, or from the assistant's, which is no project's. What was guessed or chosen for other work does not come along.
/// The words, the files and who gets them do.
export function enter(store: Store, site: Site) {
  choose(store, site);
  store.actions.edit("home", { group: undefined });
}

// Where every task and every conversation that works on none belongs, put away or not.
const homes = (store: Store, repos: readonly Repository[]) => {
  const { rows } = store.read();
  return [...store.list("task"), ...store.list("session").filter(row => !row.within)].map(row => homeOf(repos, rows, row));
};

/// The rooms opened in this window that no work is in yet. Once there is some, the record tells of the room.
export function newRooms(store: Store): Site[] {
  const used = new Set(homes(store, registered(store)).map(keyOf));
  return store.look().rooms.map((room): Site => ({ kind: "none", ...room })).filter(site => !used.has(keyOf(site)));
}

/// Opens a room under a project or a workspace and goes to the start in it. A name that is there already leads to that room. Nothing is registered: the work
/// begun there carries the room, and until then this window remembers it.
export function openRoom(store: Store, holder: Site, name: string) {
  const site = roomIn(holder, name), rest = newRooms(store).filter(room => keyOf(room) !== keyOf(site));
  store.arrange({ rooms: [...rest, site].flatMap(site => site.kind === "none" && site.room ? [{ workspace: site.workspace, room: site.room }] : []) });
  enter(store, site);
}

/// Takes a room nobody has worked in off the list. A start that was to go there goes to its project instead.
export function closeRoom(store: Store, site: Site) {
  store.arrange({ rooms: store.look().rooms.filter(room => keyOf({ kind: "none", ...room }) !== keyOf(site)) });
  if (keyOf(siteAt(store)) === keyOf(site)) choose(store, aboveOf(registered(store), site));
}

/// The rooms of the project or the workspace a place is, or is in, by name: those with work or a setting of their own, and those just opened.
export function roomsIn(store: Store, site: Site): string[] {
  const repos = registered(store), above = keyOf(aboveOf(repos, site)), known = rooms(store).map(({ workspace, name }): Site => ({ kind: "none", workspace, room: name }));
  const all = [siteAt(store), ...known, ...newRooms(store)].filter(room => room.kind === "none" && room.room && keyOf(aboveOf(repos, room)) === above);
  return [...new Set(all.map(placeName))].sort((a, b) => a.localeCompare(b));
}

/// Asks the host for a folder: one the person picks in the system's own dialog, or the one at `path`, which is looked at before the work goes there. Until
/// the answer, and after a refusal, the place stays as it was.
export function bring(store: Store, path?: string) {
  const { actions } = store, page = store.read().rows.get("place/home");
  if (page) return actions.run("home", page.version, "folder", path === undefined ? undefined : { path },
    ({ folder }) => { if (folder) position(store, placed(registered(store), folder)); });
}

/// The folders the person's work was in, the latest first. One that Daoris made for a conversation belongs to that conversation alone.
export function folders(rows: Rows): string[] {
  const used = rows.get("sessions")?.children.flatMap(id => {
    const row = rows.get(id);
    return row?.kind === "task" ? row.task?.folder || [] : row?.kind === "session" && (!row.groups || row.groups.repository) ? folderOf(row, { text: "" }) || [] : [];
  }) ?? [];
  return used.filter((folder, at) => used.findIndex(other => sameFolder(other, folder)) === at);
}

/// A workspace with an assignment exists before its first conversation. It needs no folder or separate registration.
export const staffed = (store: Store): Site[] => store.read().settings?.regulars?.flatMap(({ workspace, repository, room, people }): Site[] =>
  workspace && !room && !repository && people.length ? [{ kind: "none", workspace }] : []) ?? [];

/// Everywhere the work can go: nowhere, each registered project, the workspaces work was in that need no folder, then the folders that are no project, with
/// the one chosen now among them. A room is chosen within its project (`roomsIn`).
export function sites(store: Store): Site[] {
  const { rows } = store.read(), repos = registered(store), now = siteAt(store), held = holderAt(store), used = folders(rows).filter(folder => !projectAt(repos, folder));
  const alone = held.kind === "folder" && !used.some(folder => sameFolder(folder, held.folder)) ? [held.folder, ...used] : used;
  const bare = new Map([now, ...homes(store, repos), ...newRooms(store), ...staffed(store)].map(site => aboveOf(repos, site)).flatMap(site => site.kind === "none" && site.workspace ? [[keyOf(site), site]] : []));
  return [{ kind: "none" }, ...repos.map((repo): Site => ({ kind: "project", repo })), ...bare.values(), ...alone.map((folder): Site => ({ kind: "folder", folder }))];
}
