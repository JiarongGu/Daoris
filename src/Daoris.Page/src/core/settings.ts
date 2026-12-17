import type { RoleSetting, SettingRow, SettingsView } from "../gen/views.ts";
import type { Draft } from "./press.ts";
import { languageNames, say, ui } from "./translate.ts";

export const scopeKinds = ["machine", "workspaces", "repositories", "rooms"];
export const scopeKind = (scope: string) => scope.split(/[/.]/)[0]!;
export function scopeName(scope: string) {
  const [kind, name] = scope.replace(/\.grants$/, "").split("/");
  const label = kind === "machine" ? ui("settings.person") : kind === "workspaces" ? ui("workspace")
    : kind === "repositories" ? ui("repository") : ui("room");
  return [label, name, scope.endsWith(".grants") && ui("settings.grants")].filter(Boolean).join(" · ");
}

export const optionLabel = (key: string) => say({ key: "settings." + key });
function describe(source: RoleSetting, choices?: string[]) {
  const { file, path, value } = source;
  const scope = !file ? ui("settings.default") : file.startsWith("settings/")
    ? scopeName(file.slice(9, -5)) : ui("settings.outside");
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
export function settingsRows(settings: SettingsView | undefined, query: string) {
  const matches = matching(query);
  return (settings?.rows ?? []).flatMap(row => {
    const { choices } = row;
    const title = choices ? optionLabel(row.key.slice(8)) : row.key;
    const group = choices ? ui("settings.general") : row.key.startsWith("defaults.") ? ui("settings.defaults")
      : row.key.startsWith("roles.") ? ui("settings.roles") : ui("settings.declarations");
    const state = row.modified ? ui("settings.modified") : row.effective.file ? ui("settings.inherited") : "";
    const current = describe(row.effective, choices);
    const prior = row.previous.map(value => describe(value, choices));
    if (!matches(title, group, row.key, state, row.modified ? "@modified" : "", current.value, current.origin,
      ...prior.flatMap(p => [p.value, p.origin]),
      row.key === "general.language" ? languageNames.join(" ") : "")) return [];
    const overrides = row.modified && row.effective.file === "settings/" + settings!.scope + ".json" && row.effective.path === row.key;
    return [{ row, group, title, current, prior, state, choices, overrides, target: "setting/" + row.key }];
  });
}

export type Setting = ReturnType<typeof settingsRows>[number];
export const sourceText = (view: SettingsView) => view.hash ? view.text : '{\n  "version": 1\n}';
export function change(view: SettingsView, row?: SettingRow, reset = false): Draft {
  const source = sourceText(view);
  return { scope: view.scope, replaces: view.hash, source, key: row?.key, path: row?.path, reset,
    text: row ? row.json ?? JSON.stringify(row.effective.value ?? "") : source };
}

export function choiceJson(key: string, value: string) {
  return key === "general.notifications" ? value : JSON.stringify(value);
}

// A conflict can precede the reload, or the newer file may not parse.
// Always keep the whole disk text alongside this shortcut.
export function diskValue(view: SettingsView, path?: string[]) {
  if (!path) return;
  try {
    let at = JSON.parse(view.text);
    for (const key of path) {
      if (!at || !Object.hasOwn(at, key)) return ui("settings.none");
      at = at[key];
    }
    return JSON.stringify(at);
  } catch { return; }
}
