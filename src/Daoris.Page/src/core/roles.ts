import { useEffect } from "react";
import type { Cast, Refusal, ScopeChoice, SettingsView } from "../gen/views.ts";
import type { Ground } from "./handing.ts";
import { chosenRoles, startsAt } from "./opening.ts";
import { unavailable, type Actions } from "./press.ts";
import { scopeFor } from "./regulars.ts";
import type { Screen, Store } from "./store.ts";
import { purposeOf } from "./team.ts";

/// The roles there are at a place (note 186), as the host resolves them there: the person's own, then what the workspace, the project or the room says. The
/// settings on the screen are those of the scope Settings was left at, so they never answer for the place new work goes to.

/// A role as one place has it. `from` is the widest place that says something of it, so one that only a project has can be told from everybody's. A role
/// nothing was said of has none.
export type PlacedRole = { name: string; duty?: string; cast: Cast; next: Cast[]; from?: ScopeChoice["kind"] };
/// What is known of a place's roles. `roles` is the last answer for that very place, which stands while it is asked again. There is none before the first.
export type RolesKnown = { roles?: readonly PlacedRole[]; reading: boolean; refusal?: Refusal };
export type Held = RolesKnown & { asked: string };

const unread: RolesKnown = { reading: true }, nowhere: RolesKnown = { reading: false };
const wide: readonly ScopeChoice["kind"][] = ["person", "workspace", "repository", "room"];

export function rolesIn(view: SettingsView): PlacedRole[] {
  const kinds = new Map(view.scopes.flatMap(({ kind, choices }) => choices.map(({ file }) => [file, kind] as const)));
  const rows = new Map<string, SettingsView["settings"]>();
  for (const row of view.settings) {
    const [root, name] = row.path ?? [];
    if (root !== "roles" || !name) continue;
    const group = rows.get(name);
    if (group) group.push(row); else rows.set(name, [row]);
  }
  return view.casts.flatMap(({ role, cast, next }) => {
    const settings = rows.get(role ?? "") ?? [];
    if (!role) return [];
    // What every role starts from is written under the defaults, and says nothing of this one.
    const said = new Set(settings.flatMap(({ effective, declarations }) => [effective, ...declarations.map(({ source }) => source)])
      .filter(({ path }) => path.startsWith(`roles.${role}.`)).map(({ file }) => kinds.get(file)));
    return [{ name: role, duty: purposeOf({ settings }, role), cast, next, from: wide.find(kind => said.has(kind)) }];
  });
}

// A repository read without a workspace gets the one it is registered in, so one that is to count for none is named empty.
export const targetOf = (at: Ground) => {
  const { scope, workspace } = scopeFor(at) ?? { scope: "machine" };
  return { scope, workspace: at.repository ? workspace ?? "" : workspace };
};
const keyOf = (at: Ground) => { const { scope, workspace } = targetOf(at); return JSON.stringify([scope, workspace]); };

// An answer holds until the settings change or the host starts again. While there is no host to ask there is no turn.
const turnOf = ({ rows, status }: Screen) => { const row = rows.get("settings"); return row && status?.ready ? status.stream + "/" + row.version : undefined; };

/// The answers are shared by every part of the page, each under its place, so a late one can only ever be told of the place it was asked for. `told` hears of a
/// new one.
export function placedRoles(actions: Actions, screen: () => Screen, held: Map<string, Held>, told: () => void) {
  const put = (key: string, value: Held) => { held.set(key, value); actions.paint(); };
  return {
    at: (at: Ground): RolesKnown => actions.note("roles/" + keyOf(at), () => held.get(keyOf(at))) ?? unread,
    /// Asks once for each change of the settings, and again after a refusal.
    async ask(at: Ground) {
      const asked = turnOf(screen()), key = keyOf(at), prior = held.get(key);
      if (!asked || prior?.asked === asked && !prior.refusal) return;
      const mine: Held = { roles: prior?.roles, asked, reading: true };
      put(key, mine);
      const { settings, refusal } = await actions.query("settings", screen().rows.get("settings")!.version, "read", targetOf(at));
      // It was asked again meanwhile, and only that answer counts.
      if (held.get(key) !== mine) return;
      put(key, settings ? { roles: rolesIn(settings), asked, reading: false } : { ...mine, reading: false, refusal: refusal ?? unavailable });
      if (settings) told();
    },
  };
}

/// The roles where the opening's work goes as it stands now. Without `at` the project is registered no more, and nothing can go out there.
export function rolesHere(store: Store): RolesKnown & { at?: Ground } {
  const at = startsAt(store);
  return { at, ...at ? store.roles.at(at) : nowhere };
}

/// The roles that were chosen for the opening and that its place does not have. The host accepts such a one and runs it on what every role starts from,
/// or fails after the press where that names no model.
/// Nothing is missing before the place was read, nor where no role was ever set up: the first start there brings the starters.
export function lacking(store: Store): string[] {
  const { roles } = rolesHere(store);
  return roles?.length ? chosenRoles(store).filter(role => !roles.some(({ name }) => name === role)) : [];
}

/// The same for a part of the page, asked for as long as that part is there. `again` asks once more after a refusal.
export function useRolesAt(store: Store, at?: Ground) {
  const turn = turnOf(store.read()), again = () => { if (at) void store.roles.ask(at); };
  useEffect(again, [at && keyOf(at), turn]);
  return { ...at ? store.roles.at(at) : nowhere, again };
}
