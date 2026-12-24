import type { Recipient } from "@daoris/ui/prompt";
import type { SettingsView } from "../gen/views.ts";
import { agentName, agents } from "../core/branches.ts";
import { roleOf } from "../core/circle.ts";
import type { Ground } from "../core/handing.ts";
import { awaySystem } from "../core/overview.ts";
import type { Called } from "../core/press.ts";
import { seatedAt, usualIn, type Mate } from "../core/regulars.ts";
import { companionName } from "../core/settings.ts";
import type { Rows, Store } from "../core/store.ts";
import { rolesHere } from "../core/roles.ts";
import { canRun } from "../core/team.ts";
import { listed, ui } from "../core/translate.ts";
import { seated } from "./people.ts";

/// Whoever the person can turn to, as one list tells of them wherever it is opened (note 159): the companions by their face and name, with what they do and
/// where they are usual, and the roles anyone can take.

/// Whether whoever was chosen has been taken out of the settings since.
export const gone = (settings: SettingsView | undefined, id?: string) => !!settings && !!id && companionName(settings, id) === undefined;

/// A role among the people, whose names are ids of their own.
export const roleId = (role: string) => "role/" + role;
/// Keep the name the person chose while the roles of a new place are being read, even if no such role is found there.
export const namedRole = (name: string): Recipient => ({ who: { kind: "agent", id: roleId(name), name }, alone: true });
/// What somebody is there for, or else what they are like, and where they are usual besides.
export function aboutMate(settings: SettingsView | undefined, { id, instructions, regular }: Mate): Pick<Recipient, "duty" | "scope"> {
  const places = usualIn(settings, id);
  return { duty: regular?.for?.trim() || instructions.trim().split("\n", 1)[0] || undefined, scope: places.length ? ui("regulars.at", { places: listed(places) }) : undefined };
}

/// Everyone the person has named, whoever is usual where the work goes first and then whoever they spoke to last. One who was chosen and is no longer in the
/// settings stays in the list, to say so. `as` is the role somebody was given here.
export function matesOf({ rows, settings }: { rows: Rows; settings?: SettingsView }, at: Ground, chosen: readonly Called[] = []): (Recipient & { id: string })[] {
  const all = seatedAt(rows, settings, at), usual = all.some(({ regular }) => regular), as = (id: string) => chosen.find(({ companion }) => companion === id)?.role;
  const lost = chosen.filter(({ companion }) => !all.some(({ id }) => id === companion));
  return [...all.map(mate => ({ id: mate.id, who: seated({ row: mate.id, companion: mate.id, named: mate.name, role: as(mate.id) ?? mate.regular?.role ?? roleOf(rows, mate.id) }), ...aboutMate(settings, mate),
    group: ui(usual ? mate.regular ? "regulars.here" : "regulars.others" : "companion") })),
  ...lost.map(({ companion, role }) => ({ id: companion, who: seated({ row: companion, companion, named: ui(settings ? "companion.gone" : "companion"), role }), unavailable: settings && ui("companion.gone"), group: ui("companion") }))];
}

/// The roles anyone can come in, each with what it is for and the maker and model it runs on. One that no account here can run is still listed, to say why, and
/// one that runs on another system of this computer says on which. The model is in the note alone, so nobody reads it twice.
export function rolesOf(store: Store): Recipient[] {
  const { rows } = store.read(), known = agents(rows), { roles } = rolesHere(store);
  return roles?.map(({ name, cast, next, duty, from }): Recipient => {
    const agent = agentName(cast);
    const scope = from === "repository" ? ui("projects") : from === "room" ? ui("room") : from === "workspace" ? ui("workspace") : undefined;
    return { who: { id: roleId(name), name, kind: "agent", maker: cast.provider, model: cast.model }, duty, scope,
      note: [scope, awaySystem(rows, cast), agent].filter(Boolean).join(" · ") || undefined,
      group: ui("start.roles"), alone: true, unavailable: canRun(known, [cast, ...next]) ? undefined : ui("directory.unready") };
  }) ?? [];
}

/// Whom the opening is for: the companions who were chosen, or one role, or nobody in particular.
export function chosenIn(store: Store): Called[] {
  const { companion, role, others = [] } = store.actions.draft("home");
  return companion ? [{ companion, role: role?.trim() ?? "" }, ...others] : [];
}
