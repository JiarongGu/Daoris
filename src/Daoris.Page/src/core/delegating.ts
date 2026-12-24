import type { SettingsView } from "../gen/views.ts";
import { grounds } from "./handing.ts";
import type { Draft } from "./press.ts";
import { change, delegatePlace, groupTitle, reading, scopeName, type Delegate, type DelegatePlace } from "./settings.ts";
import type { Store } from "./store.ts";
import { saidOf } from "./team.ts";
import { listed, ui } from "./translate.ts";

/// Whom a role can give work to, and whether it may (note 224). They are two keys of its block, and a person reads and saves them as one thing.

/// `allow` gives it out at once, `ask` once the person agrees and `false` not at all.
export type May = "allow" | "ask" | "false";
/// The permission as a draft writes it. Without one the file goes on saying of it what it says, and `null` takes out what it says.
export type Split = "allow" | "ask" | false | null;
/// What one save writes.
export type Handing = { delegates: Delegate[]; split?: Split };

// A role no file holds yet starts from what every role starts from.
const settingOf = (view: SettingsView, role: string | undefined, leaf: string) => view.settings.find(({ key }) => key === (role ? "roles." + role : "defaults") + "." + leaf);
const permission = (view: SettingsView, role?: string) => settingOf(view, role, "doors.split");
export const mayAssign = (view: SettingsView, role?: string) => (permission(view, role)?.effective.value ?? "false") as May;
export const mayAsk = (view: SettingsView, role?: string) => settingOf(view, role, "doors.ask")?.effective.value !== "false";
export const delegatesOf = (view: SettingsView, role?: string) => JSON.parse(role && saidOf(view, role, "delegates") || "[]") as Delegate[];

/// Whether the file that is open says it of this very role.
function ownHere(view: SettingsView, role?: string) {
  const { file, path } = permission(view, role)?.effective ?? {};
  return !!role && file === view.selected.file && path === `roles.${role}.doors.split`;
}
/// What holds of the permission once the file that is open says nothing of this role.
const beneath = (view: SettingsView, role?: string) => (!ownHere(view, role) ? mayAssign(view, role)
  : permission(view, role)!.declarations.findLast(({ effect }) => effect === "overridden")?.source.value ?? "false") as May;
/// The permission as it would be with this in the draft.
export const mayWith = (view: SettingsView, role?: string, split?: Split) => split === undefined ? mayAssign(view, role) : split === null ? beneath(view, role) : String(split) as May;
/// The words of this role's own that allow it, taken out. Nothing changes where they are not there or what stands beneath allows it too.
const takenBack = (view: SettingsView, role?: string): Split | undefined => ownHere(view, role) && mayAssign(view, role) === "allow" && beneath(view, role) !== "allow" ? null : undefined;

/// The permission that goes with the colleagues of a draft, one rule for a role there is and for one being drafted. Allowing it is suggested with the first of
/// them, where the role had none, and only where no file, wherever it holds, says anything of it: a refusal or a question somebody wrote stands until the person
/// changes it here, and so does what colleagues there are already go by when one of them moves, joins or leaves. What was allowed goes with the last of them, so
/// nobody added and taken out again leaves it behind. A refusal or a question chosen in the draft stays through all of it.
export function splitWith(view: SettingsView, role: string | undefined, delegates: readonly unknown[], split?: Split): Split | undefined {
  const had = delegatesOf(view, role).length > 0, unsaid = !permission(view, role)?.effective.file && mayAssign(view, role) === "false";
  if (delegates.length) return split ?? (unsaid && !had ? "allow" : undefined);
  return split === "ask" || split === false ? split : had ? takenBack(view, role) : undefined;
}

export function handingDraft(view: SettingsView, role: string): Draft {
  const path = ["roles", role, "delegates"], delegates = delegatesOf(view, role);
  const draft = { ...change(view, { key: path.join("."), path, effective: { file: "", path: "" }, modified: false }, JSON.stringify({ delegates })), kind: "handing" };
  return { ...draft, seen: reading(view, draft) };
}

/// Takes out the colleagues the open file names, with the permission it gave for them.
export const resetDraft = (view: SettingsView, role: string): Draft =>
  ({ ...handingDraft(view, role), text: JSON.stringify({ delegates: [], split: takenBack(view, role) }), reset: true });

/// The draft with other colleagues. The page shows what that makes of the permission before anything is saved.
export const withDelegates = (view: SettingsView, role: string, text: string, delegates: Delegate[]) =>
  JSON.stringify({ delegates, split: splitWith(view, role, delegates, (JSON.parse(text) as Handing).split) });

export const splitOf = (may: May): Split => may === "false" ? false : may;
export const withSplit = (text: string, split: Split) => JSON.stringify({ ...JSON.parse(text) as Handing, split });

/// Why the permission of a draft is what it is: who said it before, or that nobody did.
export function whySplit(view: SettingsView, role: string | undefined, split?: Split) {
  if (split === null) return ui("roles.may.leaves");
  const { file, path } = permission(view, role)?.effective ?? {};
  if (!file) return split === "allow" ? ui("roles.may.suggested") : undefined;
  if (ownHere(view, role)) return;
  const scope = view.scopes.flatMap(({ choices }) => choices).find(choice => choice.file === file);
  const from = [path!.startsWith("defaults.") ? groupTitle("defaults") : role, scope ? scopeName(scope) : file].join(" · ");
  return ui(split === undefined ? "roles.may.stands" : "roles.may.instead", { from });
}

/// What a role can do with its colleagues, as things stand or as a draft would have it.
export function handingWords(view: SettingsView, role?: string, may = mayAssign(view, role), delegates: readonly unknown[] = delegatesOf(view, role)) {
  return ui(!delegates.length ? "roles.handing.nobody" : may !== "false" ? `roles.handing.${may}` : mayAsk(view, role) ? "roles.handing.refused" : "roles.handing.neither");
}

/// Whom it can give work to, for the one line a closed card has.
export function handsTo(view: SettingsView, role: string) {
  const who = mayAssign(view, role) === "false" ? [] : [...new Set(delegatesOf(view, role).map(each => each.role))];
  return who.length ? ui("roles.handsTo", { who: listed(who) }) : undefined;
}

/// Every role that can give this one work, with where and whether it asks the person first.
export const givers = (view: SettingsView, role: string) => view.casts.flatMap(({ role: from }) => !from || mayAssign(view, from) === "false" ? []
  : delegatesOf(view, from).filter(each => each.role === role).map(place => [from, delegatePlace(place), mayAssign(view, from) === "ask" && ui("roles.asksFirst")].filter(Boolean).join(" · ")));

/// Where a colleague can be given work: beside whoever gives it, at every place there is something in, and anywhere.
export function delegatePlaces(store: Store): DelegatePlace[] {
  return [{}, ...grounds(store).flatMap(({ workspace, repository, room }): DelegatePlace[] => repository ? [{ repository }]
    : room ? workspace ? [{ workspace, room }] : [] : [{ workspace }, { workspace, projects: true }]), { projects: "any" }];
}

/// A place as the list knows it, however its file spells it.
export const placeId = ({ workspace, room, repository, projects }: DelegatePlace) => JSON.stringify({ workspace, room, repository, projects: projects || undefined });
