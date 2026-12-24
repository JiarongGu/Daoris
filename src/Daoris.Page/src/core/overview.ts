import type { Cast, ProviderView, Row, Words } from "../gen/views.ts";
import { directions, inCopy, over } from "./branches.ts";
import { setupOf } from "./context.ts";
import { askedOf } from "./exchange.ts";
import { projectName } from "./navigation.ts";
import type { Rows } from "./store.ts";
import { handedBy, successor } from "./team.ts";
import { ui } from "./translate.ts";
import { ownLines, readingOf } from "./usage.ts";
import { isPath } from "./where.ts";

/// Where a conversation or a task works, the same for the dock and the environment, including after a handoff. A folder that Daoris made is called by what it
/// is for, since its own name is only a number. `repository` is a registered project; a folder of the person's own is no project. For a `copy` of one the
/// path is the copy's.
export function locationOf(row: Row, task = row.task ? row : undefined) {
  const { request } = row.evidence, folder = placed(row.folder ?? request?.folder ?? row.task?.folder), copy = inCopy(row);
  const { repository: known = request?.place.repository, workspace = request?.place.workspace, room = request?.place.room } = (task ?? row).groups ?? {};
  const repository = known && !isPath(known) ? known : undefined, project = known ? projectName(known) : workspace;
  const at = !folder ? undefined : request?.own || request?.parent && !known || copy && !repository ? { path: folder.path, name: ui("rail.sessionFolder"), within: undefined }
    : !repository ? folder : { path: folder.path, name: repository, within: copy ? ui("rail.copy") : folder.name === repository ? folder.within : folder.path };
  const name = room ? [workspace, room].filter(Boolean).join(" / ") : project || at?.name;
  return { request, at, copy, repository, workspace, room, project, name, branch: task?.task?.branch || undefined };
}

/// A system of this computer by name. One that is gone keeps the id the settings hold, and the one Daoris runs on has a name only beside another.
export const systemName = (providers: readonly ProviderView[], id: string) =>
  providers.flatMap(({ sites }) => sites).find(site => site.id === id)?.name ?? (id || ui("accounts.here"));

/// Where a cast would run: its account lives in one system. An account nobody named is told only where all that could be meant agree.
function systemOf(providers: readonly ProviderView[], { provider, account }: Cast): { site?: string; problem?: Words } {
  const all = providers.find(item => item.provider === provider)?.accounts.filter(item => account ? item.name === account : item.enabled) ?? [];
  const [site, ...others] = new Set(all.map(({ site = "" }) => site));
  return others.length ? {} : { site, problem: all.length === 1 ? all[0]!.problem : undefined };
}

/// The name of the system a cast would run on, when that is not the one Daoris runs on.
export function awaySystem(rows: Rows, cast: Cast): string | undefined {
  const providers = rows.get("accounts")?.providers ?? [], { site } = systemOf(providers, cast);
  return site ? systemName(providers, site) : undefined;
}

/// The run a conversation was opened with last, where the page has it. One opened only to write a summary did none of the work.
const openingOf = (rows: Rows, session: Row) => ownLines(rows, session.id, session.circle)
  .flatMap(id => rows.get(id)?.evidence.opening ?? []).concat(session.evidence.opening ?? []).findLast(({ summary }) => !summary);

/// The account the person holds a conversation to, as its last run was opened. One Daoris took by itself is not told, so another may be taken again.
export function pinnedTo(rows: Rows, session: Row): string | undefined {
  const opening = openingOf(rows, session), { resolved } = session.evidence;
  return opening?.pinned && opening.cast.provider === resolved?.provider ? opening.cast.account : undefined;
}

export type Seat = { site: string; system: string; account?: string; /** The record of its last run says so. Without one it is the account's setting. */ ran: boolean;
  /** Where it goes on, when its account has been moved since. */ next?: string; problem?: Words };

/// The system a conversation's agent runs on. What the record says stands. Before it has any, the account says where the next run goes. A conversation that is
/// over has no next run, so nothing is claimed for it.
export function seatOf(rows: Rows, session: Row): Seat | undefined {
  const { resolved = {} } = session.evidence, providers = rows.get("accounts")?.providers ?? [], opening = openingOf(rows, session);
  const { site, problem } = over(session) ? {} : systemOf(providers, resolved);
  const recorded = session.evidence.lastSite ?? (opening ? opening.site ?? "" : undefined), at = recorded ?? site;
  if (at === undefined) return;
  return { site: at, system: systemName(providers, at), account: opening ? opening.cast.account : resolved.account, ran: recorded !== undefined,
    next: site !== undefined && site !== at ? systemName(providers, site) : undefined, problem };
}

/// Where each of several agents runs. Only once one of them is away from this system do the names tell them apart, and then every one has its own.
export function seatsOf(rows: Rows, sessions: readonly Row[]): (session?: Row) => string | undefined {
  const seats = new Map(sessions.map(session => [session.id, seatOf(rows, session)])), apart = [...seats.values()].some(seat => seat?.site);
  return session => apart && session ? seats.get(session.id)?.system : undefined;
}

/// The model at work in a conversation: the one its last reading names, or the one it was given.
export function modelOf(rows: Rows, { id, circle, evidence: { resolved } }: Row) {
  const model = readingOf(rows, id, circle)?.live?.model ?? resolved?.model;
  return { name: model ?? resolved?.provider, provider: model ? resolved?.provider : undefined, effort: resolved?.effort };
}

/// The program lines of a conversation's folder: what ran there last, or that something can.
export function terminalOf(rows: Rows, session: Row) {
  const row = rows.get("terminal/" + session.id.slice(8));
  return row && (row.terminal || row.acts.includes("run")) ? row : undefined;
}

/// A folder as a person says it: its own name, and what it stands in.
export function placed(folder?: string): { name: string; within?: string; path: string } | undefined {
  const path = folder?.replace(/(?<=[^\\/])[\\/]+$/, "");
  if (!path) return;
  const cut = Math.max(path.lastIndexOf("/"), path.lastIndexOf("\\"));
  return { name: path.slice(cut + 1) || path, within: path.slice(0, Math.max(cut, 0)) || undefined, path };
}

/// What the agent's own program found on this computer when it was last opened here. A conversation that never opened one says nothing.
export function broughtTo(rows: Rows, session: Row) {
  const run = openingOf(rows, session);
  return run?.brought && setupOf([{ run: run.run, cast: run.cast, brought: run.brought, entries: 0, sent: 0, whole: false }]);
}

export type Relation = { row: Row; how: "called" | "took" | "gone" | "from" | "branch" | "asked"; /** The line there that this is about. */ line?: string };

/// The conversation the work of this one went on in, those it came from, those that left it and those that asked something here, each once and only where it can be opened.
export function related(rows: Rows, session: Row): Relation[] {
  const given = handedBy(rows, session), origin = given && rows.get(given.id), next = over(session) ? successor(rows, session)?.row : undefined, found: Relation[] = next ? [{ row: next, how: "gone" }] : [];
  // Whoever asked goes back to where they asked last.
  const asked = new Map(askedOf(rows, new Set(session.seats?.map(({ row }) => row) ?? [session.id])).map(({ exchange: { by, line } }) => [by, line]));
  if (origin) found.push({ row: origin, how: given.how, line: asked.get(origin.id) });
  for (const [id, line] of asked) { const row = rows.get(id); if (row && row !== origin && row !== next) found.push({ row, how: "asked", line }); }
  for (const { row } of directions(rows, session.id))
    if (row.id !== session.id && !found.some(other => other.row.id === row.id)) found.push({ row, how: row.id === session.from?.place ? "from" : "branch" });
  return found;
}
