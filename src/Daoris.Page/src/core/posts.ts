import type { Row } from "../gen/views.ts";
import { grounds, groundOf, type Ground } from "./handing.ts";
import { alike, groundIn, regularAt, scopeFor, usualAbove, type Usual } from "./regulars.ts";
import { regularOf } from "./settings.ts";
import type { Store } from "./store.ts";

/// Where one companion is usual, seen from them (note 166). It is said in the settings of each place, as a project says whom it usually works with, so both
/// ends read and write the same entries.

export type Kind = "workspace" | "repository" | "room";
export const kindOf = ({ repository, room }: Ground): Kind => repository ? "repository" : room ? "room" : "workspace";

/// What holds of them at one place, and what its workspace says of them. A press on its way counts already. Without `usual` they are not usual there.
export type Standing = { at: Ground; scope: string; usual?: Usual; above?: Usual };
export function standing({ read, editor }: Store, companion: string, at: Ground): Standing {
  const { settings } = read(), { scope } = scopeFor(at)!, above = usualAbove(settings, at, companion), sent = editor.pending("regulars." + companion, scope);
  return { at, scope, above, usual: !sent ? regularAt(settings, at, companion) : sent.reset ? above : regularOf(sent.text) };
}

export type Post = Standing & {
  /** The places in a workspace that say nothing of their own. What the workspace says holds there. */
  within: Standing[];
  /** What they were at here, the latest first. */
  work: Row[];
};
export type Posts = {
  /** Every place that says something of its own, each workspace with its rooms and repositories after it. One that leaves them out is among them. */
  posts: Post[];
  /** Where they can still be given something to do, those they have worked in before first. */
  free: (Standing & { work: Row[] })[];
  /** What they are at now where they are not usual, the assistant included. */
  loose: Row[];
};

/// Everything the settings and the record say of where a companion is.
export function postsOf(store: Store, companion: string): Posts {
  const { rows, settings } = store.read(), named = settings?.regulars ?? [];
  const known = [...named.map(({ workspace, repository, room }): Ground => ({ workspace, repository, room })), ...grounds(store)];
  const all = [...new Map(known.map(at => [scopeFor(at)?.scope ?? "", at])).values()].filter(scopeFor).map(at => standing(store, companion, at));
  // A room stands under its workspace, and a repository under the one it is registered in.
  const order = ({ at, scope }: Standing) => [at.workspace || at.repository || "", kindOf(at) === "workspace" ? "" : scope].join("\n");
  all.sort((a, b) => order(a).localeCompare(order(b)));
  const own = all.filter(({ usual, above }) => usual ? !above || !alike(usual, above) : above), within = all.filter(one => one.usual && !own.includes(one)), free = all.filter(({ usual, above }) => !usual && !above);
  const talks = [...rows.values()].filter(({ kind, evidence }) => kind === "session" && evidence.request?.companion === companion).sort((a, b) => Date.parse(b.at) - Date.parse(a.at));
  const at = new Map(talks.map(row => [row, scopeFor(groundOf(row))?.scope]));
  const work = (...places: Standing[]) => talks.filter(row => places.some(({ scope }) => scope === at.get(row)));
  const posts = own.map((post): Post => {
    const inside = kindOf(post.at) === "workspace" ? within.filter(({ at }) => at.workspace === post.at.workspace) : [];
    return { ...post, within: inside, work: work(post, ...inside) };
  });
  const placed = new Set(posts.flatMap(({ usual, work }) => usual ? work : [])), open = free.map(one => ({ ...one, work: work(one) }));
  return { posts, free: [...open.filter(({ work }) => work.length), ...open.filter(({ work }) => !work.length)], loose: talks.filter(row => row.section !== "earlier" && !placed.has(row)) };
}

/// Gives them something to do at a place, in the role they last had there.
export const assignTo = ({ editor }: Store, companion: string, { at, work }: Posts["free"][number]) => editor.post(companion, at, { role: work[0]?.groups?.role || undefined });

/// Takes them out of every place that names them, so they are in the assistant alone. What a place said like its workspace is found once the workspace says no
/// more, so this goes on until nothing is left or a place refuses.
export async function retire(store: Store, companion: string) {
  for (let { posts } = postsOf(store, companion); posts.length;) {
    await Promise.all(posts.map(({ at }) => store.editor.unpost(companion, at)));
    const left = postsOf(store, companion).posts;
    if (left.length >= posts.length && left.every(({ scope }) => posts.some(post => post.scope === scope))) return;
    posts = left;
  }
}

/// Where the last thing saved of someone was to hold, by the names of the place. None where the last save was of something else.
export function lastPlace({ actions }: Store, companion: string): Ground | undefined {
  const sent = actions.operation("settings", "write")?.request.payload as { key?: string; scope?: string; workspace?: string } | undefined;
  return sent?.key === "regulars." + companion && sent.scope ? groundIn(sent.scope, sent.workspace) : undefined;
}
