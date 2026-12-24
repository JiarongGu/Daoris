import type { Row } from "../gen/views.ts";
import { companionAt } from "./circle.ts";
import { untilOf } from "./navigation.ts";
import { newRooms, registered } from "./opening.ts";
import type { Part } from "./press.ts";
import { regularAt, type Named } from "./regulars.ts";
import { companionName } from "./settings.ts";
import type { Line, Rows, Store } from "./store.ts";
import { formOf } from "./tasks.ts";
import { bearerOf, nameOf, progress, standOf } from "./team.ts";
import { label, ui } from "./translate.ts";
import { isPath } from "./where.ts";

/// Where a request, a part of one or a conversation works, by the names the host gives it on every page. A folder of the person's own is no project.
export type Ground = { repository?: string; workspace?: string; room?: string };
export const groundOf = ({ groups: { repository, workspace, room } = {} }: Row): Ground => ({ repository: repository && !isPath(repository) ? repository : undefined, workspace, room });

/// The project a room opened from here is in. A repository without a workspace is one of its own.
export const homeOf = (row: Row) => { const { workspace, repository } = groundOf(row); return workspace || repository; };

/// What a name nobody has yet is opened as: a room of the project the work comes from, or a project of its own, with a repository or without.
export type Fresh = "room" | "workspace" | "repository";
/// Where a part is worked on: beside what hands it on, in a registered project, in a room or a workspace, or in one that is opened for it. The names of
/// these can be the same, and a room's name says nothing without its workspace, so none is ever told by its name alone.
export type Spot = { kind: "here" } | { kind: "project"; name: string; folder?: string; workspace?: string } | { kind: "room"; name: string; workspace?: string }
  | { kind: "workspace"; name: string } | { kind: "new"; name: string; as: Fresh; /** The project a new room is opened in, where that is not the one the work comes from. */ workspace?: string };

/// What a place is known by. No name on record holds a slash.
export const spotKey = (spot: Spot) => spot.kind === "here" ? "here" : spot.kind === "room" ? ["room", spot.workspace, spot.name].join("/")
  : spot.kind === "new" ? [spot.kind, spot.as, spot.workspace, spot.name].join("/") : spot.kind + "/" + spot.name;

/// Whether a new project can bear this name. Work has the last word.
export const canName = (name: string) => !!name.trim() && !/[/\\:\p{Cc}]/u.test(name) && !/^\.{1,2}$/.test(name) && !name.endsWith(".grants");

/// Every room there is something in, a setting for, or that was opened in this window.
export function rooms(store: Store): { name: string; workspace?: string }[] {
  const set = store.read().settings?.scopes.find(({ kind }) => kind === "room")?.choices.map(({ name, workspace }) => ({ room: name, workspace })) ?? [];
  const begun = newRooms(store).flatMap(site => site.kind === "none" ? [site] : []);
  const all = [...set, ...begun, ...[...store.list("task"), ...store.list("session")].map(groundOf)].flatMap(({ room, workspace }) => room ? [{ name: room, workspace: workspace || undefined }] : []);
  return [...new Map(all.map(room => [spotKey({ kind: "room", ...room }), room])).values()].sort((a, b) => a.name.localeCompare(b.name) || (a.workspace ?? "").localeCompare(b.workspace ?? ""));
}

// Everything on record that work can go to. A page that is sent no registrations goes by the names in the settings.
function known(store: Store, row?: Row) {
  const { settings, rows } = store.read(), repos = registered(store);
  const named = (kind: string) => settings?.scopes.find(group => group.kind === kind)?.choices.flatMap(({ name }) => name || []) ?? [];
  const near = (row ? [row, ...row.children.flatMap(id => rows.get(id) ?? [])] : [...store.list("task"), ...store.list("session")]).flatMap(one => groundOf(one).workspace || []);
  return { projects: repos.length ? repos : named("repository").map((name): { name: string; folder?: string; workspace?: string } => ({ name })), rooms: rooms(store),
    workspaces: [...new Set([...named("workspace"), ...repos.flatMap(({ workspace }) => workspace || []), ...near])].sort() };
}

const project = ({ name, folder, workspace }: { name: string; folder?: string; workspace?: string }): Spot => ({ kind: "project", name, folder, workspace });

/// Where a part can go without opening anything. The place it comes from is `here`: a task's own line, a conversation's project, or beside either. A room of no
/// workspace is only within reach of what has none itself, since its name alone means the one in the sender's workspace.
export function spots(store: Store, row: Row): Spot[] {
  const at = groundOf(row), home = homeOf(row), { projects, workspaces, rooms } = known(store, row), own = rooms.filter(({ workspace }) => workspace === home);
  return [{ kind: "here" }, ...[...own.filter(({ name }) => name !== at.room), ...rooms.filter(({ workspace }) => workspace && workspace !== home)].map((room): Spot => ({ kind: "room", ...room })),
    ...projects.filter(({ name }) => name !== at.repository).map(project),
    ...workspaces.filter(name => at.repository || at.room || name !== at.workspace).map((name): Spot => ({ kind: "workspace", name }))];
}

/// Everywhere something can be set for: the workspaces, the projects registered and the rooms.
export function grounds(store: Store): Ground[] {
  const { projects, workspaces, rooms } = known(store);
  return [...workspaces.map(workspace => ({ workspace })), ...projects.map(({ name, workspace }) => ({ repository: name, workspace })), ...rooms.map(({ name, workspace }) => ({ room: name, workspace }))];
}

type New = Extract<Spot, { kind: "new" }>;
const holders = (projects: readonly { name: string; workspace?: string }[], workspaces: readonly string[]) =>
  [...new Set([...workspaces, ...projects.map(({ name, workspace }) => workspace || name)])].sort();
/// What a name can still be opened as from here, the usual one first: a room of the project the work is in, a project of its own, or a room of another one.
/// What is on record already is chosen and not opened again.
export function openings(store: Store, row: Row, name: string): New[] {
  const { projects, workspaces, rooms } = known(store, row), at = homeOf(row), fresh = (as: Fresh, workspace?: string): New => ({ kind: "new", name, as, ...workspace && { workspace } });
  const free = (workspace: string) => !rooms.some(room => room.name === name && room.workspace === workspace);
  return [...at && free(at) ? [fresh("room")] : [], ...workspaces.includes(name) ? [] : [fresh("workspace")], ...projects.some(project => project.name === name) ? [] : [fresh("repository")],
    ...holders(projects, workspaces).filter(workspace => workspace !== at && workspace !== name && free(workspace)).map(workspace => fresh("room", workspace))];
}

/// Where a part goes as its fields stand.
export function spotOf(store: Store, row: Row, { workspace, repository, room, create }: Part): Spot {
  if (create && repository) return { kind: "new", name: repository, as: "repository" };
  const { projects, workspaces, rooms } = known(store, row);
  if (repository) return project(projects.find(({ name }) => name === repository) ?? { name: repository });
  if (room) return !workspace || rooms.some(other => other.name === room && other.workspace === workspace) ? { kind: "room", name: room, workspace }
    : { kind: "new", name: room, as: "room", ...workspace !== homeOf(row) && { workspace } };
  if (!workspace) return { kind: "here" };
  return workspaces.includes(workspace) ? { kind: "workspace", name: workspace } : { kind: "new", name: workspace, as: "workspace" };
}

// The place as Work is told it. What stays here is told nothing.
function fieldsOf(row: Row, spot: Spot): Ground & Pick<Part, "create"> {
  const at = groundOf(row);
  switch (spot.kind) {
    case "here": return {};
    case "project": return { repository: spot.name };
    case "room": return { ...spot.workspace ? { workspace: spot.workspace } : undefined, room: spot.name };
    case "workspace": return { workspace: spot.name };
    // A repository belongs to a workspace: the sender's, so it goes by the same settings, or one of its own.
    case "new": return spot.as === "repository" ? { repository: spot.name, workspace: at.workspace || spot.name, create: true }
      : spot.as === "room" ? { workspace: spot.workspace ?? homeOf(row), room: spot.name } : { workspace: spot.name };
  }
}

// Keep the role here. Elsewhere use the last one there or Work's default for the destination.
function roleAt(store: Store, row: Row, spot: Spot) {
  const { rows } = store.read(), own = row.groups?.role || row.task?.role, here = groundOf(row);
  const usual = spot.kind === "project" || spot.kind === "new" && spot.as === "repository" || spot.kind === "here" && here.repository ? "builder" : "writer";
  if (spot.kind === "here") return own || usual;
  const { repository, workspace, room } = fieldsOf(row, spot);
  const last = spot.kind === "new" ? undefined : [...row.children, ...rows.get("sessions")?.children ?? []].flatMap(id => rows.get(id) ?? []).find(one => {
    const at = groundOf(one);
    return repository ? at.repository === repository : !at.repository && at.workspace === workspace && at.room === room;
  })?.groups?.role;
  return last || usual;
}

/// One thing to hand on, before anything is said about it.
export const blank = (store: Store, row: Row): Part => ({ title: "", brief: "", role: roleAt(store, row, { kind: "here" }) });

/// The part at another place, with nothing left of the last one. A role the person chose stays. One that only came with the place changes with it.
export function movedTo(store: Store, row: Row, part: Part, spot: Spot): Part {
  const { workspace: _, repository: __, room: ___, create: ____, ...rest } = part, own = part.role && part.role !== roleAt(store, row, spotOf(store, row, part));
  return { ...rest, role: own ? part.role : roleAt(store, row, spot), ...fieldsOf(row, spot) };
}

/// Where a part is worked on, by the names of the place.
export function groundFor(store: Store, row: Row, { repository, workspace, room }: Part): Ground {
  if (!repository && !workspace && !room) return groundOf(row);
  // Work inherits the registration when the press names a project without specifying its workspace.
  return { repository, room, workspace: workspace || (repository ? registered(store).find(repo => repo.name === repository)?.workspace : undefined) };
}

/// The part for someone in particular, or for nobody. They take the role they usually have where it goes, unless the person chose one.
export function forCompanion(store: Store, row: Row, part: Part, companion?: string): Part {
  const { settings } = store.read(), usual = (id?: string) => regularAt(settings, groundFor(store, row, part), id)?.role, came = roleAt(store, row, spotOf(store, row, part));
  const own = part.role && part.role !== came && part.role !== usual(part.companion);
  return { ...part, companion, role: own ? part.role : usual(companion) ?? came };
}

/// Opens the form that hands work on, with a part for this companion. A part that already says something stays, and theirs stands beside it.
export function giveTo(store: Store, row: Row, companion: string, open: () => void) {
  open();
  const form = formOf(row.id), { parts = [] } = store.actions.draft(form), at = parts.findIndex(part => part.companion === companion || !part.companion && !part.brief.trim() && !part.title.trim());
  store.actions.edit(form, { parts: at < 0 ? [...parts, forCompanion(store, row, blank(store, row), companion)] : parts.with(at, forCompanion(store, row, parts[at]!, companion)) });
}

/// What a room is called where the reader is not in its project.
export const roomName = ({ workspace, name }: { workspace?: string; name: string }) => [workspace, name].filter(Boolean).join(" / ");

/// The project, the room or the workspace something works in, or nothing where it has none of them.
export const placeName = ({ repository, workspace, room }: Ground) => repository ? ui("handout.project", { name: repository })
  : room ? ui("handout.inRoom", { name: roomName({ workspace, name: room }) }) : workspace ? ui("handout.workspace", { name: workspace }) : undefined;

/// Where a part is worked on when that is not where it came from.
export function elsewhere(part: Row, from: Row) {
  const at = groundOf(part), here = groundOf(from);
  return at.repository !== here.repository || (at.workspace || undefined) !== (here.workspace || undefined) || at.room !== here.room ? placeName(at) ?? ui("handout.room") : undefined;
}

/// What whoever gave something away is told of it, the same in the conversation, over its box and beside it: how it stands, who has it and what they are called
/// here, where they are, in words what it waits for, and until when. A companion goes by their name, and whoever answers for a role by that. Where it ended
/// without a result, `last` is what there is on why.
export function accountOf(rows: Rows, part: Row, from: Row | undefined, settings?: Named) {
  const { exchange, detail, task } = part, stand = standOf(rows, part), who = bearerOf(rows, part), companion = companionAt(who, settings) ?? companionName(settings, exchange?.companion ?? task?.companion);
  const role = exchange?.role ?? part.groups?.role ?? task?.role, name = companion ?? (exchange?.role || (who ? nameOf(who) : role));
  // The host's sentence names whoever has it by what they run on.
  const words = label(detail && companion && who && detail.args?.who === who.who ? { ...detail, args: { ...detail.args, who: companion } } : detail);
  // Somebody who was asked has no folder of their own to speak of, only a project.
  const at = exchange ? who : part, here = from?.exchange ? bearerOf(rows, from) : from, place = at && here && (!exchange || placeName(groundOf(at))) ? elsewhere(at, here) : undefined;
  return { stand, who, name, companion, role, place, words, until: untilOf(part), last: stand !== "lost" ? undefined : exchange ? part.latest : who?.latest };
}

/// How much of what was given away is back, how much of it ended without a result, and how much of what was asked is still open.
export function tally(rows: Rows, lead: Row) {
  const { back, total, lost, asked, answered, waits } = progress(rows, lead), some = (number: number) => ({ number: String(number) });
  return [total > 0 && ui("parts.back", { back: String(back), total: String(total) }), lost > 0 && ui("parts.lost", some(lost)),
    waits > 0 ? ui("asked.open", some(waits)) : !total && asked > 0 && answered > 0 && ui("asked.answered", some(answered))].filter(Boolean).join(" · ");
}

/// What a part answers to, wherever either of them works: the request it was handed out from, or the conversation.
export const answersTo = (rows: Rows, { task, answers = task?.answers }: Row) => answers ? rows.get(answers) : undefined;

/// The line there that tells of this part: the one that brought its result back, or while it is out the one it went out by. Where it is told by a card alone, `part`
/// says whose.
export function toldAt(part: Row): Line | undefined {
  const { given, back } = part.handedAt ?? {};
  return back ? { row: back } : given ? { row: given, part: part.id } : undefined;
}

export const resultFile = (task: Row, name: string) => task.id + "/result/" + task.task!.result!.writer + "/" + name;

/// The replies a task or a conversation has in hand, in the order it handed the work out.
export function returnedParts(rows: Rows, lead: Row) {
  return lead.children.flatMap(id => {
    const part = rows.get(id), result = part?.task?.result;
    return part && (result?.text || result?.files?.length) ? [part] : [];
  });
}

/// Where a reply came from, as it is told beside its name: the other project, or what was asked where that is the same place. Two parts of one place are told
/// apart by what each was asked.
export function originOf(parts: readonly Row[], part: Row, lead: Row): string {
  const asked = part.text ?? part.id, place = elsewhere(part, lead);
  return !place ? asked : parts.some(other => other !== part && elsewhere(other, lead) === place) ? place + " · " + asked : place;
}

/// The line of a conversation or a request that brought the result a part has now. The host says on each such line whose result it was. A part that was sent on
/// again has a line for each, and none yet for a result that is still on its way.
export const returnedIn = (rows: Rows, lead: Row, part: Row): Row | undefined => rows.get("place/" + lead.id)?.children.flatMap(id => rows.get(id) ?? [])
  .find(({ returned }) => returned?.task === part.id && returned.writer === part.task?.result?.writer);
