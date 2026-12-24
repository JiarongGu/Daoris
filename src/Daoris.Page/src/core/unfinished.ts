import type { Cast, Row } from "../gen/views.ts";
import { agents } from "./branches.ts";
import { roleOf } from "./circle.ts";
import { groundOf, type Ground } from "./handing.ts";
import type { Draft } from "./press.ts";
import { regularAt, scopeFor } from "./regulars.ts";
import type { Store } from "./store.ts";
import { formOf } from "./tasks.ts";
import { canRun, turnOf } from "./team.ts";
import { isPath, sameFolder } from "./where.ts";

/// What was left unfinished where somebody new comes in (note 226). The host says which tasks can go on in other hands. Nothing is given to anyone before the
/// person presses, and a press gives the task as it is: with its words, its files and whoever waits for its result.

/// Whom work is given to: a companion, or a role alone. `role` is what they are where the person turns to them.
export type Hands = { companion?: string; role?: string };
/// One way they can go on with a task: the role they would do it in, with what that runs on where the work is. `kept` is the role the task has.
export type Way = { role: string; cast?: Cast; kept: boolean; /** No account here can run it. */ unready: boolean };

/// What a companion is where this work is: what the project has them for, or else what they were last, if the place knows that role.
function dutyAt({ read, roles }: Store, at: Ground, companion?: string): string | undefined {
  const { rows, settings } = read(), last = companion && roleOf(rows, companion);
  return regularAt(settings, at, companion)?.role ?? (last && roles.at(at).roles?.some(({ name }) => name === last) ? last : undefined);
}

/// The ways somebody can go on with this, their own first and then the role the task has. Another maker's model is never taken without its name being on screen.
export function waysOf(store: Store, task: Row, { companion, role }: Hands): Way[] {
  const place = groundOf(task), { roles } = store.roles.at(place), known = agents(store.read().rows), has = task.task!.role;
  return [...new Set([role ?? dutyAt(store, place, companion), companion && has])].flatMap(name => {
    const placed = roles?.find(one => one.name === name);
    return name ? [{ role: name, cast: placed?.cast, kept: name === has, unready: !!placed && !canRun(known, [placed.cast, ...placed.next]) }] : [];
  });
}

/// Who goes on with a task, as its form has it. They come as what they are there, unless the person picked a role.
export function successorFor(store: Store, row: Row, { companion: before, role }: Draft, companion?: string): Pick<Draft, "companion" | "role"> {
  const usual = (id?: string) => dutyAt(store, groundOf(row), id), own = role && role !== row.task!.role && role !== usual(before);
  return { companion, role: own ? role : companion ? usual(companion) ?? row.task!.role : undefined };
}

/// Opens the form of the task for them, for another role or for something they should know. What was begun there stays.
export function chooseFor(store: Store, row: Row, { companion, role }: Hands) {
  store.tasks.begin(row, "reassign");
  store.actions.edit(formOf(row.id), companion ? successorFor(store, row, store.actions.draft(formOf(row.id)), companion) : { companion, role });
}

type Here = (task: Row) => boolean;
// The host tells a folder of the person's own in the place of a repository's name.
const standsIn = ({ groups: { repository, workspace } = {} }: Row) => ({ workspace: workspace || undefined, ...repository && (isPath(repository) ? { folder: repository } : { repository }) }) as { repository?: string; workspace?: string; folder?: string };

/// Whether work belongs where a conversation is, by the rule Work goes by (`WorkService.Here`): the same repository, or without one the same workspace, its rooms with it.
/// Where neither names a workspace the folder decides, and a conversation in no folder of the person's is where all that has no project is.
export function beside(row: Row): Here {
  const talk = standsIn(row);
  return one => {
    const task = standsIn(one);
    return talk.repository || task.repository ? talk.repository === task.repository : talk.workspace || task.workspace ? talk.workspace === task.workspace
      : !talk.folder || !!task.folder && sameFolder(talk.folder, task.folder);
  };
}

/// Whether work is at one of these places, each by its own settings.
export function at(places: readonly Ground[]): Here {
  const scopes = new Set(places.flatMap(place => scopeFor(place)?.scope ?? []));
  return task => scopes.has(scopeFor(groundOf(task))?.scope ?? "");
}

/// The folder a task is in, where that says something the conversation's own place does not.
export const folderBeside = (row: Row, task: Row) => { const { folder } = standsIn(task), own = standsIn(row).folder; return folder && !(own && sameFolder(own, folder)) ? folder : undefined; };

/// The work there that stands still: nobody has it, or whoever has it cannot go on alone. What somebody is at, and what waits for other work, goes on by itself. What
/// this companion has already is no news, except where it was just given to them, so what became of the press is told on its line.
export function leftAt(store: Store, here: Here, companion?: string): Row[] {
  const just = ({ id }: Row) => !!store.actions.operation(id, "reassign");
  return store.list("task").filter(row => row.task && here(row) && turnOf(row) !== "back" && (just(row) || row.acts.includes("reassign") && turnOf(row) !== "busy"
    && !row.task!.blockers.some(({ target }) => target?.startsWith("task/")) && !(companion && row.task!.companion === companion)))
    .sort((a, b) => Number(!!a.task!.holder) - Number(!!b.task!.holder) || Date.parse(b.at) - Date.parse(a.at));
}

/// Whether there is still something to press: it is not theirs yet, and no press for it has gone through that the task on screen does not show so far.
export function givable({ actions }: Store, { id, task }: Row, { companion, role }: Hands): boolean {
  const sent = actions.operation(id, "reassign"), went = sent?.reply && !sent.reply.refusal && sent.request.version === task!.revision;
  return !went && !(companion ? task!.companion === companion : !task!.companion && task!.role === role);
}

/// Has somebody else go on with a task, in the role that was on screen.
export const takeOn = ({ tasks }: Store, { id, task }: Row, { companion, role }: Required<Pick<Hands, "role">> & Hands) => tasks.run(id, task!.revision, "reassign", { companion, role });
