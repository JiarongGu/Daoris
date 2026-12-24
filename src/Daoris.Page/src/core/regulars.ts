import type { Companion, Regular, Row, SettingsView } from "../gen/views.ts";
import type { Ground } from "./handing.ts";
import type { Rows } from "./store.ts";
import type { Site } from "./where.ts";

/// Whom the person usually works with at a project (note 156). They are offered first there, in the role they usually have. Nobody else is left out, and what
/// is allowed stays with the roles.

export type Named = Pick<SettingsView, "companions"> & Partial<Pick<SettingsView, "regulars">> | undefined;
/// Someone the person can turn to, and what they usually do where the work is.
export type Mate = Companion & { regular?: Regular };

/// Whoever is usual at a place. A room or a project nothing was said of goes by its workspace.
export function regularsAt(settings: Named, { workspace, repository, room }: Ground): Regular[] {
  const all = settings?.regulars ?? [];
  const own = repository ? all.find(at => at.repository === repository) : room ? all.find(at => at.room === room && (at.workspace || undefined) === (workspace || undefined)) : undefined;
  return (own ?? (workspace ? all.find(at => at.workspace === workspace && !at.repository && !at.room) : undefined))?.people ?? [];
}

export const regularAt = (settings: Named, at: Ground, companion?: string) => companion ? regularsAt(settings, at).find(one => one.companion === companion) : undefined;

/// Everyone the person has named, whoever is usual at the place first. One taken out of the settings can be called no more.
export function matesAt(settings: Named, at: Ground): Mate[] {
  const named = settings?.companions ?? [], usual = regularsAt(settings, at);
  return [...usual.flatMap(regular => named.filter(({ id }) => id === regular.companion).map(one => ({ ...one, regular }))),
    ...named.filter(({ id }) => !usual.some(({ companion }) => companion === id))];
}

/// Everyone in the order a person looks for them where the work is: whoever is usual there, then whoever they spoke to last, wherever that was.
export function seatedAt(rows: Rows, settings: Named, at: Ground): Mate[] {
  const last = new Map<string, string>();
  for (const { kind, at, evidence } of rows.values()) {
    const who = kind === "session" ? evidence.request?.companion : undefined;
    if (who && at > (last.get(who) ?? "")) last.set(who, at);
  }
  const all = matesAt(settings, at), usual = all.filter(({ regular }) => regular), rest = all.filter(({ regular }) => !regular);
  return [...usual, ...rest.sort((a, b) => (last.get(b.id) ?? "").localeCompare(last.get(a.id) ?? ""))];
}

/// Where a companion is usual, each place by its own name. A workspace stands for the projects and rooms in it.
export function usualIn(settings: Named, companion: string): string[] {
  const at = settings?.regulars?.filter(({ people }) => people.some(one => one.companion === companion)) ?? [], wide = new Set(at.flatMap(({ workspace, repository, room }) => repository || room ? [] : workspace ?? []));
  return at.flatMap(({ workspace, repository, room }) => repository || room ? workspace !== undefined && wide.has(workspace) ? [] : repository ?? room! : workspace ?? []);
}

/// What a companion usually does at a place, as its file says it.
export type Usual = Omit<Regular, "companion">;

/// What the workspace of a room or a repository says of someone, which holds there until something else is said.
export const usualAbove = (settings: Named, { repository, room, workspace }: Ground, companion: string): Usual | undefined =>
  (repository || room) && workspace ? regularAt(settings, { workspace }, companion) : undefined;

export const alike = (one?: Usual, other?: Usual) => !!one === !!other && one?.role === other?.role && one?.for === other?.for;

/// What the file of a place has to say of someone for `next` to hold there. Nothing, where its workspace says the same or names nobody to leave out.
export const said = (above?: Usual, next?: Usual): string | undefined => alike(above, next) ? undefined : next ? JSON.stringify(next, ["role", "for"]) : "false";

/// What the work of a new conversation or task stands in, as a place that can have regulars.
export const groundAt = (site: Site): Ground => site.kind === "project" ? { repository: site.repo.name, workspace: site.repo.workspace } : site.kind === "none" ? { workspace: site.workspace, room: site.room } : {};

/// Where the settings of a place are, as Settings opens them. None for what is no project.
export function scopeFor({ workspace, repository, room }: Ground): { scope: string; workspace?: string } | undefined {
  return repository ? { scope: "repositories/" + repository, workspace } : room ? { scope: ["rooms", workspace, room].filter(Boolean).join("/"), workspace } : workspace ? { scope: "workspaces/" + workspace } : undefined;
}

/// The place a scope is of.
export function groundIn(scope: string, workspace?: string): Ground {
  const [kind, ...names] = scope.split("/"), name = names.at(-1);
  return kind === "repositories" ? { repository: name, workspace } : kind === "rooms" ? { room: name, workspace: names.length > 1 ? names[0] : undefined } : kind === "workspaces" ? { workspace: name } : {};
}

/// The conversation this companion was last in at a place.
export const lastWith = (rows: Rows, companion: string, at: Ground): Row | undefined => [...rows.values()].filter(({ kind, evidence, groups }) => kind === "session" && evidence.request?.companion === companion
  && (at.repository ? groups?.repository === at.repository : (groups?.workspace || undefined) === (at.workspace || undefined) && (groups?.room || undefined) === (at.room || undefined)))
  .sort((a, b) => Date.parse(b.at) - Date.parse(a.at))[0];
