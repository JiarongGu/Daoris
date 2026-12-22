import type { Cast, ResolvedSetting, RoleCast, ScopeChoice, SettingValue, SettingsView } from "../gen/views.ts";
import type { Actions, Draft } from "./press.ts";
import type { Screen } from "./store.ts";
import { languageNames, say, ui } from "./translate.ts";

export function settingsEditor(actions: Actions, screen: () => Screen, install: (view: SettingsView) => void) {
  const version = () => screen().rows.get("settings")?.version ?? 0;
  function inspect(scope?: string | { scopeKind: string; name: string }, workspace?: string,
    permissions?: { permissionRole: string; requestKind?: string }) {
    // Only the installed reply owns the refresh target, including its workspace.
    const current = screen().settings;
    const target = scope === undefined ? { scope: current?.selected.id, workspace: current?.workspace }
      : typeof scope === "string" ? { scope, workspace } : scope;
    if (!permissions && actions.draft("settingsSearch").kind === "permissions")
      permissions = { permissionRole: current?.permissions?.role ?? "", requestKind: current?.permissions?.request?.kind };
    return actions.run("settings", version(), "read", { ...target, ...permissions }, reply => {
      if (!reply.refusal && reply.settings) install(reply.settings);
    }, "independent");
  }
  function edit(patch?: Partial<Draft>) {
    const busy = actions.busy("settings", "write");
    if (patch || !busy) actions.edit("settings", patch, busy ? undefined : "write");
  }
  function save() {
    const draft = actions.draft("settings");
    return actions.run("settings", version(), "write", draft, reply => {
      if (!reply.refusal && draft === actions.draft("settings")) actions.edit("settings");
      // A stale refusal can arrive before the file watch. Refresh after every settled save.
      void inspect();
    }, "independent");
  }
  // Each visible role and the draft have independent, replaceable reads.
  async function casting(version: number, scope: string, workspace: string | undefined, value: RoleCast) {
    return (await actions.query("accounts", version, "casting", { scope, workspace, value })).casting;
  }
  return { inspect, edit, discard: () => edit(), save, casting };
}

export const scopeLabel = (kind: string) => kind === "person" ? ui("settings.person") : say({ key: kind });
export const scopeName = ({ kind, name, grants }: ScopeChoice) =>
  [scopeLabel(kind), name, grants && ui("settings.grants")].filter(Boolean).join(" · ");

export const optionLabel = (key: string) => say({ key: "settings." + key });
function describe({ file, path, value }: SettingValue, scopes: Map<string, ScopeChoice>, choices?: string[]) {
  const choice = scopes.get(file);
  const scope = choice ? scopeName(choice) : file ? ui("settings.outside") : ui("settings.default");
  return {
    value: value == null ? ui("settings.none") : value === "" ? ui("settings.empty") : choices ? optionLabel(value) : value,
    origin: [scope, file, file && path].filter(Boolean).join(" · "),
  };
}

export function matching(query: string) {
  const terms = query.trim().toLowerCase().match(/\S+/g);
  return (...fields: (string | undefined)[]) => {
    const text = fields.join(" ").toLowerCase();
    return !terms || terms.every(term => text.includes(term));
  };
}

// Both searches use the same translated rows, down to the overridden source.
export function settingsRows(view: SettingsView | undefined, query: string) {
  const matches = matching(query);
  if (!view) return [];
  const scopes = new Map(view.scopes.flatMap(group => group.choices).map(choice => [choice.file, choice]));
  return view.settings.flatMap(row => {
    const { choices } = row;
    const title = choices ? optionLabel(row.key.slice(8)) : row.key;
    const group = choices ? ui("settings.general") : row.key.startsWith("defaults.") ? ui("settings.defaults")
      : row.key.startsWith("roles.") ? ui("settings.roles") : ui("settings.declarations");
    const state = row.modified ? ui("settings.modified") : row.effective.file ? ui("settings.inherited") : "";
    const current = describe(row.effective, scopes, choices);
    if (row.additive) current.origin = ui("settings.combined");
    const contributions = row.declarations.map(({ source, effect }) =>
      ({ ...describe(source, scopes, choices), relation: optionLabel(effect) }));
    if (!matches(title, group, row.key, state, row.modified ? "@modified" : "", current.value, current.origin,
      ...contributions.flatMap(p => [p.relation, p.value, p.origin]),
      row.key === "general.language" ? languageNames.join(" ") : "")) return [];
    return [{ row, group, title, current, contributions, state, choices, target: "setting/" + row.key }];
  });
}

export type Setting = ReturnType<typeof settingsRows>[number];
export const sourceText = (view: SettingsView) => view.hash ? view.text : '{\n  "version": 1\n}';
export function change(view: SettingsView, row?: ResolvedSetting, reset = false): Draft {
  const source = sourceText(view);
  return { scope: view.selected.id, workspace: view.workspace, replaces: view.hash, revision: view.revision,
    source, key: row?.key, path: row?.path, reset,
    text: row ? row.json ?? JSON.stringify(row.effective.value ?? "") : source };
}

/// One entry of a cast after the person changes a field of it. An account, a model and an effort belong to the driver they were chosen
/// for, so choosing another driver starts the entry over rather than carry them to a driver that may not offer them.
export function recast(entry: Cast, change: Cast): Cast {
  return "provider" in change && change.provider !== entry.provider ? { ...change } : { ...entry, ...change };
}

export function castDraft(view: SettingsView, item: RoleCast): Draft {
  return { ...change(view), kind: "cast", key: item.role ?? ui("settings.defaults"),
    path: item.role ? ["roles", item.role, "cast"] : ["defaults", "cast"], text: JSON.stringify(item) };
}

export function choiceJson(key: string, value: string) {
  return key === "general.notifications" ? value : JSON.stringify(value);
}
