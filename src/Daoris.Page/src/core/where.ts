import type { Repository, Row } from "../gen/views.ts";
import type { Draft } from "./press.ts";
import type { Rows } from "./store.ts";
import { typedRepository } from "./tasks.ts";

/// Where work goes and where it belongs: a registered project, a folder on its own, or nowhere in particular, which can still be a workspace. A project that
/// no registration here names is `gone`: its name is all that is left, and the folder it had says nothing about where the work belongs now. A room is a part
/// of a workspace with a name of its own. It needs no folder, and `folder` is there only where the person named one for work in it.
export type Site = { kind: "none"; workspace?: string; room?: string; folder?: string } | { kind: "project"; repo: Repository } | { kind: "folder"; folder: string } | { kind: "gone"; name: string };

/// Whether the words are a whole path, the only kind of folder a person can type.
export const isPath = (text: string) => /^(?:[a-z]:[\\/]|[\\/])/i.test(text.trim());

// One folder has several spellings on a system with drive letters. Anywhere else its letters are its own.
const spelled = (folder: string) => {
  const path = folder.trim().replaceAll("\\", "/").replace(/(?<=[^/:])\/+$/, "");
  return /^[a-z]:/i.test(path) ? path.toLowerCase() : path;
};
export const sameFolder = (one: string, other: string) => spelled(one) === spelled(other);

/// The project registered at exactly this folder. A folder inside one, or one of the same name, is a folder on its own.
export const projectAt = (repos: readonly Repository[], folder: string) => repos.find(repo => sameFolder(repo.folder, folder));

/// What a place is called by itself: a project, a workspace and a room by name, a folder by its whole path. Nowhere in particular has no name.
export const placeName = (site: Site) => site.kind === "project" ? site.repo.name : site.kind === "gone" ? site.name : site.kind === "folder" ? site.folder : site.room ?? site.workspace ?? "";

/// What a place is known by, only ever compared as a whole. A project, a folder and a workspace that share a name are three places, one folder spelled twice
/// is one, and a room is known by its workspace and its name together.
export const keyOf = (site: Site) => site.kind === "project" ? "project/" + site.repo.name : site.kind === "gone" ? "project/" + site.name
  : site.kind === "folder" ? "folder/" + spelled(site.folder) : site.room ? "room/" + (site.workspace ?? "") + "/" + site.room : site.workspace ? "workspace/" + site.workspace : "";

// The workspace a place is in. A project that was given none is one of its own.
const workspaceOf = (site: Site) => site.kind === "project" ? site.repo.workspace || site.repo.name : site.kind === "none" ? site.workspace : undefined;

/// Whether rooms can be opened in a place: a project, or a workspace that has none. A folder on its own is in no workspace, and a room holds no other.
export const holdsRooms = (site: Site) => !!workspaceOf(site) && !(site.kind === "none" && site.room);

/// The room of this name in a project or a workspace.
export const roomIn = (holder: Site, name: string): Site => ({ kind: "none", workspace: workspaceOf(holder), room: name.trim() });

/// Where a room stands: in the one project registered in its workspace, or in the workspace itself where there are several or none. A room without one is the
/// assistant's. Only registrations say so, never how the names look. Any other place stands by itself.
export function aboveOf(repos: readonly Repository[], site: Site): Site {
  if (site.kind !== "none" || !site.room) return site;
  const { workspace } = site, near = workspace ? repos.filter(repo => (repo.workspace || repo.name) === workspace) : [];
  return near.length === 1 ? { kind: "project", repo: near[0]! } : workspace ? { kind: "none", workspace } : { kind: "none" };
}

/// What a draft, or a row, says about where the work is, read against the registrations as they stand now.
export function siteOf(repos: readonly Repository[], { repository, folder, workspace, room }: Partial<Draft>): Site {
  const name = repository?.trim(), path = folder?.trim(), scope = workspace?.trim(), own = room?.trim();
  if (own) return { kind: "none", ...scope && { workspace: scope }, room: own, ...path && { folder: path } };
  if (name) {
    const repo = repos.find(repo => repo.name === name);
    return repo ? { kind: "project", repo } : { kind: "gone", name };
  }
  const repo = path ? projectAt(repos, path) : undefined;
  return repo ? { kind: "project", repo } : path ? { kind: "folder", folder: path } : scope ? { kind: "none", workspace: scope } : { kind: "none" };
}

/// Where a task or a conversation belongs, as the host tells it on every page. What works on a task belongs where the task does. A repository's name holds
/// no slash, so a path is the person's own folder.
export function homeOf(repos: readonly Repository[], rows: Rows, row: Row): Site {
  const { repository, workspace, room } = ((row.within && rows.get(row.within)) || row).groups ?? {};
  return siteOf(repos, room ? { workspace, room } : repository && isPath(repository) ? { folder: repository } : { repository, workspace });
}

/// The draft's fields for a place, all of them, so nothing of the last one stays behind. The folder of a registered project takes the project along. An
/// empty folder is the person's word that there is none, and with nothing given the question is open again.
export function placed(repos: readonly Repository[], folder?: string): Partial<Draft> {
  const project = folder ? projectAt(repos, folder) : undefined;
  return { room: undefined, guessed: undefined, ...project ? typedRepository(repos, project.name) : { repository: undefined, workspace: undefined, branch: undefined, folder } };
}
