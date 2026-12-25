import type { AccountView, Cast, Companion, ResolvedSetting, RoleCast, ScopeChoice, SettingValue, SettingsView } from "../gen/views.ts";
import type { Ground } from "./handing.ts";
import { definite, type Actions, type Draft } from "./press.ts";
import { groundIn, regularAt, said, scopeFor, usualAbove, type Usual } from "./regulars.ts";
import type { Screen, Store } from "./store.ts";
import { duration, languageNames, named, say, toldOf, ui } from "./translate.ts";

export const sections = ["general", "accounts", "companions", "roles", "permissions", "extensions", "all"] as const;
export type Section = typeof sections[number];
export const sectionOf = ({ kind }: Pick<Draft, "kind">) => (kind || "general") as Section;
/// The person's own, whatever project they last looked at. The others are read at the scope they were last in.
const personal = (kind: Section) => kind === "general" || kind === "accounts" || kind === "companions";
type Target = { scope?: string; scopeKind?: string; name?: string; workspace?: string };
type Judge = { permissionRole: string; requestKind?: string };
/// What an edit needs of a row. A key no file sets yet has no more than this.
export type Setting = Pick<ResolvedSetting, "key" | "path" | "json" | "effective" | "modified">;

const plain = (scope: string) => scope.replace(/\.grants$/, "");
export const sourceText = (view: SettingsView) => view.hash ? view.text : '{\n  "version": 1\n}';
const base = (view: SettingsView) => ({ replaces: view.hash, revision: view.revision, source: sourceText(view) });

// Whom a role gives work to is saved with whether it may. For a role no file holds yet that goes by what every role starts from.
const beside = ({ path, kind }: Pick<Draft, "path" | "kind">) => kind === "handing" ? [...path!.slice(0, -1), "doors", "split"] : kind === "role" ? ["defaults", "doors", "split"] : undefined;
/// Whether a draft stands on this row: one it changes, or one that what it holds was suggested by.
const holds = (draft: Pick<Draft, "path" | "kind">, row: Pick<ResolvedSetting, "path">) =>
  [draft.path!, beside(draft)].some(own => own?.every((key, i) => row.path?.[i] === key));

/// What a person has in front of them for one setting: its rows, and for an action its declaration and the rules that decide it. A save
/// stands on this alone, so a change elsewhere in the same file neither refuses it nor is lost. Every reading tells who is usual at every place, so that is
/// read alike from whichever scope is open.
export function reading(view: SettingsView, { path, scope, workspace, kind }: Pick<Draft, "path" | "scope" | "workspace" | "kind">) {
  if (!path) return JSON.stringify([view.hash, view.excluded]);
  if (path[0] === "regulars" && scope) return JSON.stringify(regularAt(view, groundIn(scope, workspace), path[1]) ?? null);
  const action = path.length > 2 && path.at(-2) === "doors" ? path.at(-1) : undefined;
  return JSON.stringify([
    view.settings.filter(row => holds({ path, kind }, row) || action !== undefined && row.key === "doors." + action),
    view.permissions?.doors.filter(door => door.name === action),
  ]);
}

export type Editing = { store: Store; view: SettingsView };

/// Why nothing can be saved just now. A control that waits says so as its tip. A refused file can still be edited whole. `scope` is whose file it would be.
export function lockOf({ store, view }: Editing, whole = false, scope = view.selected.id) {
  const { status } = store.read(), operation = store.actions.operation("settings", "write");
  const unsure = !!operation?.reply && !definite(operation.reply), file = view.scopes.flatMap(group => group.choices).find(({ id }) => id === scope)?.file;
  const refused = scope === view.selected.id ? view.hash !== view.activeHash : !!file && file in view.problems;
  return !status?.ready ? ui("views.unavailable") : unsure ? ui("settings.unsure")
    : !whole && refused ? ui("settings.stale") : undefined;
}

/// Why no editor can be opened just now: one is open already with something in it.
export const heldBy = (editing: Editing, scope?: string) => lockOf(editing, false, scope) ?? (editing.store.editor.dirty() ? ui("settings.finish") : undefined);

export function isJson(text: string) {
  try { JSON.parse(text); return true; } catch { return false; }
}

/// What the open draft has to settle before it can be saved, and what its setting holds now when that is no longer what it was opened on.
export function draftState({ store, view }: Editing, blocked?: string) {
  const { actions, editor } = store, draft = actions.draft("settings"), saving = !!editor.pending(draft.key);
  const changed = !saving && reading(view, draft) !== draft.seen;
  const rows = changed && draft.path ? settingsRows(view).filter(i => holds(draft, i.row)) : [];
  const now = !changed ? undefined : !draft.path ? view.hash ? view.text : ui("settings.missing")
    : draft.path[0] === "regulars" ? usually(regularAt(view, groundIn(draft.scope!, draft.workspace), draft.path[1]))
    : rows.map(i => (rows.length > 1 ? i.title + " · " : "") + i.current.value).join("\n") || ui("settings.none");
  const reason = changed ? ui("settings.conflict") : lockOf({ store, view }, !draft.path, draft.scope) ?? (draft.reset ? undefined : blocked)
    ?? (isJson(draft.text) ? undefined : ui("settings.invalidJson"));
  return { draft, saving, now, reason };
}

/// One thing moved to another place of its list. Below the first place it leaves the list.
export function reorder<T>(items: T[], index: number, to: number) {
  const result = [...items];
  result.splice(index, 1);
  if (to >= 0) result.splice(to, 0, items[index]!);
  return result;
}

/// The change of one setting, or of a whole file. `at` is a scope other than the one that is open: a save reads its file first.
export function change(view: SettingsView, row?: Setting, text?: string, at: { scope: string; workspace?: string } = { scope: view.selected.id, workspace: view.workspace }): Draft {
  const { scope, workspace } = at;
  return { ...base(view), scope, workspace, role: view.permissions?.role, key: row?.key, path: row?.path,
    seen: reading(view, { path: row?.path, scope, workspace }), text: text ?? (row ? row.json ?? JSON.stringify(row.effective.value ?? "") : sourceText(view)) };
}

/// The saves on their way, one for each setting, and the reading asked for last. Every part of the page edits through the same ones.
export type Saves = { queue: Map<string, Draft>; latest?: Promise<void> };

export function settingsEditor(actions: Actions, screen: () => Screen, install: (view: SettingsView) => void, saves: Saves,
  /** Told of the section that is about to open, while the one before still stands as it was left. */
  turn: (next: Section) => void) {
  const version = () => screen().rows.get("settings")?.version ?? 0;
  const place = () => actions.draft("settingsSearch");
  const section = () => sectionOf(place());
  const open = () => actions.draft("settings");
  const id = ({ scope, key }: Partial<Draft>) => scope + " " + (key ?? "");
  const { queue } = saves;

  function inspect(scope?: string | Target, workspace?: string, judge?: Judge) {
    const { settings: view } = screen(), current = actions.operation("settings", "read");
    if (!judge && section() === "permissions")
      judge = { permissionRole: place().role ?? "", requestKind: view?.permissions?.request?.kind };
    // A refresh repeats a question still on its way. Otherwise the installed reply says what to ask for, so a refused switch is forgotten.
    const target = typeof scope === "string" ? { scope, workspace } : scope
      ?? (current && !current.reply ? current.request.payload as Target : { scope: view?.selected.id, workspace: view?.workspace });
    return saves.latest = actions.run("settings", version(), "read", { ...target, ...judge }, ({ refusal, settings }) => {
      if (refusal || !settings) return;
      if (!personal(section()))
        actions.edit("settingsSearch", { scope: plain(settings.selected.id), workspace: settings.workspace });
      install(settings);
    }, "independent");
  }

  type At = Pick<Partial<Draft>, "key" | "text" | "role" | "provider" | "scope" | "workspace">;
  function visit(kind: Section, at?: At) {
    turn(kind);
    return show(kind, at);
  }
  /// Opens a page as it was when the person left it.
  const reopen = ({ key, text, role, provider, scope, workspace, ...at }: Draft) => show(sectionOf(at), { key, text, role, provider, scope, workspace });

  function show(kind: Section, at?: At) {
    if (!queue.size && !actions.busy("settings", "write")) actions.edit("settings", {}, "write");
    actions.edit("settingsSearch", { key: "", text: "", provider: undefined, ...at, kind });
    const { scope = "machine", workspace, role, key } = place();
    if (personal(kind)) return inspect("machine");
    if (kind !== "permissions" || key !== "grants") return inspect(scope, workspace);
    // Only a named role can hold a standing approval.
    if (!role) actions.edit("settingsSearch", { role: screen().settings?.casts.find(c => c.role)?.role });
    return inspect(scope + ".grants", workspace);
  }

  function reach(target: string) {
    const view = screen().settings;
    if (target.startsWith("connect/")) return visit("accounts", { provider: target.slice(8), key: "connect" });
    if (target.startsWith("account/")) return visit("accounts");
    if (target.startsWith("role/")) return visit("roles", { key: target.slice(5) });
    if (/^(plugin|extension|display)\//.test(target)) return visit("extensions", { key: target });
    if (target.startsWith("setting/general.")) return visit("general");
    if (view && target.startsWith("setting/")) {
      actions.edit("settingsSearch", { scope: plain(view.selected.id), workspace: view.workspace });
      return visit("all", { key: groupOf(target.slice(8), view) });
    }
    if (sections.some(kind => kind === target)) return visit(target as Section);
  }

  function edit(patch?: Partial<Draft>) {
    const busy = actions.busy("settings", "write");
    if (patch || !busy) actions.edit("settings", patch, busy ? undefined : "write");
  }
  const dirty = () => { const { scope, text, initial, reset } = open(); return !!scope && (!!reset || text !== initial); };
  /// What decides which settings are on the screen, with the scope that is open there.
  const home = () => { const { key = "", role = "", text } = place(); return { kind: section(), key, role, text, scope: screen().settings?.selected.id }; };
  /// Whether the person has gone from where a draft was opened, to another section, scope, card, role or search.
  function left({ home: at, path }: Partial<Draft>) {
    const now = home(), carded = now.kind !== "general" && now.kind !== "accounts";
    return !!at && (at.kind !== now.kind || at.text !== now.text || at.scope !== now.scope
      || carded && !!path && (at.key !== now.key || at.role !== now.role && path[0] !== "doors"));
  }

  /// One editor is open at a time. It gives way to another until something in it changes.
  function begin(draft: Draft, key?: string) {
    if (dirty()) return;
    if (key !== undefined) actions.edit("settingsSearch", { key });
    actions.edit("settings", undefined, actions.busy("settings", "write") ? undefined : "write");
    actions.edit("settings", { ...draft, initial: draft.text, home: home() });
  }

  function keep() {
    const view = screen().settings!;
    edit({ ...base(view), seen: reading(view, open()) });
  }

  function resume() {
    const { home: { scope: at = "", ...home } = {}, scope, workspace } = open();
    turn(sectionOf(home));
    actions.edit("settingsSearch", home);
    return inspect(at || scope, at && at !== scope ? undefined : workspace);
  }

  async function fix(scope: string) {
    turn("all");
    actions.edit("settingsSearch", { kind: "all", key: "", text: "" });
    await inspect(scope);
    const view = screen().settings;
    if (view?.selected.id === scope && !view.repairAtSource) begin(change(view));
  }

  // Put the change on the file as it is now, provided the setting still reads as it did. Otherwise the writer refuses the older base.
  async function write(draft: Draft, own: boolean) {
    const { scope, workspace, role: permissionRole, seen } = draft;
    const { settings: now } = await actions.query("settings", version(), "read", { scope, workspace, permissionRole });
    let kept = false;
    await actions.run("settings", version(), "write", now && (own || reading(now, draft) === seen) ? { ...draft, ...base(now) } : draft, reply => {
      kept = !reply.refusal;
      if (kept && draft === open()) actions.edit("settings");
      // A stale refusal can arrive before the file watch. Refresh after every settled save.
      void inspect();
    }, "independent");
    // The next picture of this setting is one that holds the change. Words typed during the save go on from there.
    for (let last; last !== saves.latest;) await (last = saves.latest);
    if (kept && id(open()) === id(draft) && screen().settings?.selected.id === (draft.home?.scope ?? scope)) keep();
    return kept;
  }

  /// Saves go one at a time in the order pressed. Of several for one setting only the newest waits, and it follows this window's own earlier one.
  /// Answers whether this one was kept. One that had to wait behind another says no, as its press has nothing to go on from yet.
  async function put(draft: Draft) {
    const idle = !queue.size;
    queue.set(id(draft), draft);
    actions.paint();
    let own: string | undefined, kept = false;
    for (let next: Draft | undefined; idle && (next = queue.values().next().value); actions.paint()) {
      const setting = id(next);
      own = await write(next, own === setting) ? setting : undefined;
      if (next === draft) kept = !!own;
      if (queue.get(setting) === next) queue.delete(setting);
    }
    return kept;
  }

  const post = (companion: string, at: Ground, text?: string) => change(screen().settings!, regularSetting(companion), text, scopeFor(at));

  /// Saves somebody the person works with from any page, whatever Settings has open, and says why where it could not. Their entry is the only thing written,
  /// on the file as it is now. One that is there already was saved by an earlier try whose answer never came.
  async function befriend(who: Companion): Promise<string | undefined> {
    let told: string | undefined;
    for (let last: string | undefined; ;) {
      const { settings: view, refusal } = await actions.query("settings", version(), "read", { scope: "machine" });
      if (!view) return refusal ? toldOf(refusal) : ui("views.unavailable");
      if (view.companions.some(({ id, name, instructions }) => id === who.id && name === who.name && instructions === who.instructions)) break;
      if (view.hash !== view.activeHash) return ui("settings.stale");
      // Refused on this very reading, so asking again would say the same.
      if (last === view.hash) return told ?? ui("settings.unsure");
      last = view.hash;
      const reply = await actions.query("settings", version(), "write", companionDraft(view, who));
      told = reply.refusal && toldOf(reply.refusal);
      if (!told) break;
    }
    await inspect();
  }

  return {
    inspect, visit, reopen, reach, begin, befriend, resume, edit, discard: () => edit(), dirty, left, fix,
    save: () => put(open()),
    /// One press sets one value. Without a value it resets the key.
    choose: (row: Setting, text?: string, kind?: string) =>
      put({ ...change(screen().settings!, row, text), kind, reset: text === undefined, home: home() }),
    /// Says what a companion usually does at a place, or that they are not usual there, in that place's own file and from wherever Settings is open. A room
    /// or a repository says only what its workspace does not.
    post(companion: string, at: Ground, next?: Usual) {
      const text = said(usualAbove(screen().settings, at, companion), next);
      return put({ ...post(companion, at, text), reset: text === undefined, home: home() });
    },
    /// Lets a place say nothing of a companion.
    unpost: (companion: string, at: Ground) => put({ ...post(companion, at), reset: true, home: home() }),
    beginPost: (companion: string, at: Ground) => begin(post(companion, at, JSON.stringify(regularAt(screen().settings, at, companion) ?? {}, ["role", "for"]))),
    /// The value on its way to a setting, which its control shows until a reading holds it.
    pending: (key?: string, scope = screen().settings?.selected.id) => actions.note("saving/" + scope + " " + key, () => queue.get(id({ scope, key }))),
    keep,
    // Each visible role and the draft have independent, replaceable reads.
    async casting(version: number, scope: string, workspace: string | undefined, value: RoleCast) {
      return (await actions.query("accounts", version, "casting", { scope, workspace, value })).casting;
    },
  };
}

/// The name the person gave a companion, as it is now. None for one the settings no longer hold, or before they are read.
export const companionName = (view: Pick<SettingsView, "companions"> | undefined, id?: string) => view?.companions?.find(one => one.id === id)?.name;

/// Whom a line names. One taken out of the settings is still told of, and nobody is before the settings are read.
export const companionLabel = (view: SettingsView | undefined, id?: string) => id && view ? companionName(view, id) ?? ui("companion.gone") : undefined;

/// A companion as the settings hold them under their id. The picture is long, so it comes after what a person reads in the file.
export const companionText = ({ name, instructions, avatar, met }: Omit<Companion, "id">) => JSON.stringify({ name, instructions, met, avatar });
/// A companion's one setting: the name, the words that say who they are and their picture, saved together.
export function companionDraft(view: SettingsView, { id, ...who }: Companion): Draft {
  const path = ["companions", id];
  return change(view, { key: path.join("."), path, effective: { file: "", path: "" }, modified: false }, companionText(who));
}

/// Whom a project usually works with, as its file writes it. None for someone who is not usual there.
export function regularOf(value?: string): Usual | undefined {
  const entry: unknown = value === undefined ? false : JSON.parse(value);
  return entry && typeof entry === "object" ? entry : undefined;
}
/// The setting that makes someone usual where nothing is said of them yet.
export const regularSetting = (id: string): Setting => ({ key: "regulars." + id, path: ["regulars", id], effective: { file: "", path: "" }, modified: false });

/// The host can start on an enabled account before the person has ever opened Accounts.
export const canTry = ({ enabled, ready, phase, problem }: AccountView) =>
  enabled && (ready || phase === "unchecked" && !problem);

/// An account only the person can bring back: its sign-in lapsed or waits for them.
export const needsPerson = ({ enabled, busy, prompt, phase }: AccountView) =>
  enabled && (!!prompt || !busy && (phase === "signedOut" || phase === "expired"));

export const scopeLabel = (kind: string) => kind === "person" ? ui("settings.person") : say({ key: kind });
export const scopePlace = ({ name, workspace }: Pick<ScopeChoice, "name" | "workspace">) => [workspace, name].filter(Boolean).join(" / ");
/// A project, a room or a workspace by its names, as its scope is listed.
export const placeWords = ({ repository, room, workspace }: Ground) => repository ?? scopePlace({ name: room, workspace });
export const scopeName = (choice: ScopeChoice) =>
  [scopeLabel(choice.kind), scopePlace(choice), choice.grants && ui("permissions.grants")].filter(Boolean).join(" · ");
export const sectionTitle = (kind: string) => say({ key: kind === "accounts" ? "accounts.title" : "settings." + kind });

export const cellLabel = (value: string) => say({ key: "permissions." + (value === "false" ? "refused" : value) });
const cards: Record<string, string> = { hand_back: "handBack", "helper.start": "helper", "own.run": "run" };
/// An action by what it does. The person's own doors keep the names they were given.
export function actionName(name: string, kind?: string) {
  const act = kind?.replace(/^act\.|@\d+$/g, "") ?? name;
  return named("door." + (cards[act] ?? act)) ?? name;
}

export const valueLabel = (leaf: string, value: string) => leaf.includes("doors.") ? cellLabel(value)
  : say({ key: (leaf === "harness" ? "status." : "settings.") + value });
export const stepLabel = (step: string) => say({ key: "status." + step });
/// What may be done at a usage limit. Each is tried once, in the order the file gives.
export const limitSteps = ["account", "agent", "wait", "stop"];
/// What a maker's program can have been set up with already, on this computer and in a project.
export const setupParts = ["instructions", "skills", "plugins", "mcp", "settings"] as const;
export const partLabel = (part: string) => say({ key: "settings.part." + part });
export const isSetup = (leaf: string) => leaf.startsWith("setup.");
export const choiceJson = (value: string) => value === "true" || value === "false" ? value : JSON.stringify(value);

/// JSON as a person would type it. The writer escapes everything beyond ASCII, and the numbers stay exactly as written.
export const plainJson = (json: string) => json.replace(/\\(?:u([0-9a-f]{4})|.)/gi, (escape, code) => {
  const letter = code && String.fromCharCode(parseInt(code, 16));
  return letter && letter >= " " && letter !== '"' && letter !== "\\" ? letter : escape;
});

/// Whom a role may hand work to, as its file writes it. A place left out is where the work already is.
export type DelegatePlace = { workspace?: string; room?: string; repository?: string; projects?: boolean | "any" };
export type Delegate = DelegatePlace & { role: string };

export function delegatePlace({ workspace, room, repository, projects }: DelegatePlace) {
  if (room) return [workspace, room].filter(Boolean).join(" / ");
  if (projects === "any") return ui("roles.allProjects");
  if (projects) return ui("roles.anyProject", { workspace: workspace ?? "" });
  return [repository && ui("repository") + " " + repository, workspace && ui("workspace") + " " + workspace].filter(Boolean).join(" · ")
    || ui("roles.samePlace");
}

/// Why a value cannot be saved yet, though it is well formed.
export function unfinished(leaf: string, text: string) {
  const value: unknown = leaf === "delegates" && isJson(text) ? JSON.parse(text) : undefined;
  return Array.isArray(value) && (value as Delegate[]).some(d => !d.role.trim()) ? ui("roles.nameRole") : undefined;
}

export const delegateLabel = ({ role, ...place }: Delegate) => place.workspace || place.room || place.repository || place.projects ? role + " · " + delegatePlace(place) : role;

function words(leaf: string, value: string | undefined, choices?: string[]) {
  if (value == null) return ui("settings.none");
  if (value === "") return ui("settings.empty");
  if (choices) return valueLabel(leaf, value);
  if (leaf === "askSeconds") return duration(Number(value));
  if (leaf === "delegates") return (JSON.parse(value) as Delegate[]).map(delegateLabel).join("\n") || ui("settings.none");
  if (isSetup(leaf)) return (JSON.parse(value) as string[]).map(partLabel).join(", ") || ui("settings.setup.nothing");
  if (leaf === "onLimit") return (JSON.parse(value) as string[]).map(stepLabel).join(" → ");
  return plainJson(value);
}

const usually = (regular?: Usual) => regular ? [regular.role ?? ui("regulars.anyRole"), regular.for].filter(Boolean).join(" · ") : ui("regulars.left");

const roots = ["general", "defaults", "accounts", "companions", "regulars", "doors", "plugins"];
// A role's name can hold a dot. Its path says which, and without one follow the longest name the scope knows.
function groupOf(key: string, view: SettingsView, path?: string[]) {
  const role = path?.[0] === "roles" ? path[1] : view.casts.flatMap(c => c.role && key.startsWith(`roles.${c.role}.`) ? [c.role] : [])
    .sort((a, b) => b.length - a.length)[0];
  return role ? "roles." + role : roots.find(root => key.startsWith(root + ".")) ?? "other";
}
export const groupTitle = (group: string) => group.startsWith("roles.") ? group.slice(6) : sectionTitle(group);

function settingTitle(view: SettingsView, group: string, leaf: string) {
  const [head, ...rest] = leaf.split("."), name = rest.join(".");
  if (group === "companions" || group === "regulars") return companionName(view, leaf) ?? leaf;
  if (group === "accounts" || group === "doors" || group === "plugins") return leaf;
  return head === "doors" && name ? ui("permissions.action") + " · " + actionName(name)
    : head === "env" && name ? ui("settings.env") + " · " + name : named("settings." + leaf) ?? leaf;
}

/// The words for the setting a draft holds, wherever the person has gone since.
export function draftTitle(view: SettingsView, { key, path, scope }: Draft) {
  if (!key) return view.scopes.flatMap(g => g.choices).find(c => c.id === scope)?.file ?? scope ?? "";
  const group = groupOf(key, view, path);
  const at = group === "regulars" && scope ? groundIn(scope) : undefined;
  return [groupTitle(group), settingTitle(view, group, group === "other" ? key : key.slice(group.length + 1)), at && placeWords(at)].filter(Boolean).join(" · ");
}

export function matching(query: string) {
  const terms = query.trim().toLowerCase().match(/\S+/g);
  return (...fields: (string | undefined)[]) => {
    const text = fields.join(" ").toLowerCase();
    return !terms || terms.every(term => text.includes(term));
  };
}

// Both searches use the same translated rows, down to the overridden source.
export function settingsRows(view: SettingsView | undefined, query = "") {
  const matches = matching(query);
  if (!view) return [];
  const scopes = new Map(view.scopes.flatMap(group => group.choices).map(choice => [choice.file, choice]));
  return view.settings.flatMap(row => {
    const { key, choices } = row, group = groupOf(key, view, row.path), leaf = group === "other" ? key : key.slice(group.length + 1);
    const describe = ({ file, path, value }: SettingValue) => {
      const scope = scopes.get(file), own = file === view.selected.file, part = groupOf(path, view);
      // Only what goes with giving work takes its value from elsewhere. A rule of an outside file is a row of its own.
      const follows = leaf.startsWith("doors.") && !leaf.startsWith("doors.outside/") && !path.endsWith(leaf);
      const from = [follows && ui("settings.follows", { action: actionName("split") }), scope && part !== group && groupTitle(part), !scope ? ui(file ? "settings.outside" : "settings.default") : !own && scopeName(scope)]
        .filter(Boolean).join(" · ") || ui("settings.here");
      return { value: group === "regulars" ? usually(regularOf(value)) : words(leaf, value, choices), from, origin: [from, !own && file, file && path !== key && path].filter(Boolean).join(" · ") };
    };
    const title = settingTitle(view, group, leaf), current = describe(row.effective);
    if (row.additive) current.from = current.origin = ui("settings.combined");
    const contributions = row.declarations.map(({ source, effect }) => ({ ...describe(source), relation: say({ key: "settings." + effect }) }));
    if (!matches(title, groupTitle(group), key, row.modified ? "@modified" : "", current.value, current.origin,
      ...contributions.flatMap(p => [p.relation, p.value, p.origin]),
      key === "general.language" ? languageNames.join(" ") : "")) return [];
    return [{ row, group, leaf, title, current, contributions, choices, target: "setting/" + key }];
  });
}
export type SettingItem = ReturnType<typeof settingsRows>[number];

/// One entry of a cast after the person changes a field of it. An account, a model and an effort belong to the driver they were chosen
/// for, so choosing another driver starts the entry over rather than carry them to a driver that may not offer them.
export function recast(entry: Cast, change: Cast): Cast {
  return "provider" in change && change.provider !== entry.provider ? { ...change } : { ...entry, ...change };
}

export function castDraft(view: SettingsView, item: RoleCast): Draft {
  const path = item.role ? ["roles", item.role, "cast"] : ["defaults", "cast"];
  return { ...change(view, { key: path.join("."), path, effective: { file: "", path: "" }, modified: false }, JSON.stringify(item)), kind: "cast" };
}
