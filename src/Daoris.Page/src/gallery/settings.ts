// One fictional home's settings, accounts and cast verdicts. Configuration and Runtime decide what they mean. This lays files over one another at the
// size a real home has, and a write changes the file it names, so a save can be followed into the next reading.
import type { AccountView, CastVerdict, PressReply, ResolvedSetting, RoleCast, RolePermissions, Row, ScopeChoice, ScopeGroup, SettingValue, SettingsView } from "../gen/views.ts";

import { signInDefinitions } from "./accounts.ts";
import { doors, switches } from "./extensions.ts";
import { bird } from "./portrait.ts";

type Json = Record<string, any>;
type Layer = { file: string; at: string[]; own: boolean; cells: Map<string, unknown> };
const at = "2026-12-01T11:52:00Z", next = "2026-12-01T13:00:00Z";

const env = (home: string, folder: string) => ({ [home]: "/accounts/" + folder, PATH: "/tools" });
const home = (): Json => ({
  machine: {
    version: 1,
    general: { theme: "light" },
    companions: { wren: { name: "Wren", instructions: "Listens first and answers in a few plain words.\nSays so when something was forgotten.", avatar: bird }, moss: { name: "Moss", instructions: "Starts with the answer." } },
    accounts: {
      Meadow: [{ name: "day", env: env("MEADOW_HOME", "day") }, { name: "night", env: env("MEADOW_HOME", "night") }],
      Brook: [{ name: "local", env: {} }],
      Heath: [{ name: "dawn", env: {} }],
      Grove: [{ name: "day", env: env("GROVE_HOME", "one") }, { name: "night", env: env("GROVE_HOME", "two") },
        { name: "extra", site: "hill:1", env: {}, enabled: false }],
    },
    doors: { publish: { kind: "act.*", is: "tool" }, run: { kind: "act.own.run@1", is: "own" } },
    defaults: { instructions: "autumn", askSeconds: 120 },
    roles: {
      lead: { cast: { provider: "Grove", model: "Autumn", effort: "high" }, doors: { split: "allow" }, description: "Plans the season and shares out the work.",
        delegates: [{ role: "builder" }, { role: "reviewer", workspace: "garden" }],
        instructions: "Turn the request into tasks.\nWait for each part, then read it against the request." },
      builder: { cast: { provider: "Meadow", account: "day", model: "Summer", next: [{ provider: "Grove", model: "Autumn" }, { provider: "Meadow", model: "Summer" }] },
        doors: { publish: "ask", run: "ask" }, description: "Makes one change to the garden notes.",
        instructions: "Keep to the brief.\nRead the garden's own notes first. Don't change last year's dates." },
      reviewer: { harness: "restricted", cast: { provider: "Meadow", model: "Spring" }, instructions: "Read the result against the request." },
    },
  },
  "machine.grants": { version: 1, roles: { builder: { doors: { publish: { kind: "act.*", is: "tool" } } } } },
  "workspaces/garden": { version: 1, regulars: { wren: { role: "builder", for: "Keeps the planting dates right" } }, defaults: { instructions: "春天" } },
  "workspaces/field.grants": { version: 1, roles: {} },
  "repositories/orchard": { version: 1 },
});

const builtIn: Json = { harness: "full", instructions: "", onLimit: ["account", "agent", "wait"],
  compaction: { threshold: undefined, retain: undefined, cast: undefined },
  cast: { next: [], provider: undefined, model: undefined, effort: undefined, account: undefined },
  askSeconds: 300, reviseOnce: false,
  setup: { personal: ["instructions", "skills", "plugins", "mcp", "settings"], project: ["instructions", "skills"] }, doors: { hand_back: "allow", status: "allow", split: false } };
const builtInDoors: Json = { hand_back: { kind: "act.hand_back@1", is: "tool" }, status: { kind: "act.status@1", is: "tool" }, split: { kind: "act.split@1", is: "tool" } };
const general: Record<string, [unknown, string[]]> = { language: ["system", ["system", "en", "zh-Hans"]], theme: ["system", ["system", "light", "dark"]],
  layout: ["reading", ["reading", "wide"]], notifications: [true, ["true", "false"]] };

const words = (value: unknown) => value === undefined || typeof value === "string" ? value : JSON.stringify(value);
const flat = (block: Json = {}) => Object.entries(block).flatMap(([key, value]): [string, unknown][] =>
  ["cast", "compaction", "env", "doors", "setup"].includes(key) ? Object.entries(value as Json).map(([name, cell]) => [key + "." + name, cell]) : [[key, value]]);
const choices = (key: string) => key === "harness" ? ["full", "restricted"] : key === "reviseOnce" ? ["true", "false"]
  : key.startsWith("doors.") ? ["allow", "ask", "false"] : undefined;

function resolve(key: string, layers: Layer[], path: string[] | undefined, options?: string[]): ResolvedSetting {
  const set = layers.filter(l => l.cells.has(key)), winner = set.at(-1)!, own = set.find(l => l.own);
  const value = (l: Layer): SettingValue => ({ file: l.file, path: [...l.at, key].join("."), value: words(l.cells.get(key)) });
  return { key: [...path?.slice(0, -1) ?? winner.at, key].join("."), path, modified: !!own, additive: false, json: JSON.stringify((own ?? winner).cells.get(key)),
    effective: value(winner), choices: options, declarations: set.slice(0, -1).map(l => ({ source: value(l), effect: "overridden" })) };
}

function choice(id: string): ScopeChoice {
  const [folder, member, room] = id.split("/"), grants = id.endsWith(".grants");
  return { id, file: `settings/${id}.json`, grants, name: (room ?? member)?.replace(/\.grants$/, ""), workspace: room ? member : undefined,
    kind: folder === "workspaces" ? "workspace" : folder === "repositories" ? "repository" : folder === "rooms" ? "room" : "person" };
}

export function settings(state: string) {
  const files = home(), writes: Record<string, number> = {}, brought = doors(state), plugins = switches(state);
  if (state === "settings-empty") {
    for (const id of Object.keys(files)) delete files[id];
    files.machine = { version: 1 };
  }
  if (state === "settings-sign-in") files.machine.accounts = signInDefinitions();
  // One companion with a workspace, a room of it that differs and a repository of its own. Two more places go by the workspace.
  if (state === "settings-posts") {
    files["repositories/orchard"].regulars = { wren: { role: "reviewer" } };
    files["repositories/seeds"] = { version: 1 };
    files["rooms/garden/Planning"] = { version: 1, regulars: { wren: { role: "lead", for: "Reads the plan once more" } } };
    files["workspaces/field"] = { version: 1 };
  }
  // A project with roles of its own, on two makers. On their card the newcomer has no place there yet.
  if (state.startsWith("welcome")) files["workspaces/社区花园"] = { version: 1, regulars: state === "welcome-card" ? {} : { moss: { role: "finisher", for: "收尾和回信" } },
    roles: { writer: { cast: { provider: "Meadow", model: "Summer" }, description: "写通知" }, finisher: { cast: { provider: "Grove", model: "Autumn" }, description: "收尾" } } };
  if (state === "settings-rejected") files["workspaces/garden"].defaults.instructions = false;
  const refused = () => files["workspaces/garden"]?.defaults?.instructions === false;
  const hash = (id: string) => files[id] ? id + "@" + (writes[id] ?? 1) : "";
  const revision = () => Object.keys(files).map(hash).join();

  function read(payload: Json): SettingsView {
    const folder = payload.scopeKind === "repository" ? "repositories" : payload.scopeKind + "s";
    const id: string = payload.name ? [folder, payload.scopeKind === "room" && payload.workspace, payload.name].filter(Boolean).join("/") : payload.scope ?? "machine";
    const all = [...new Set([...Object.keys(files), id])].sort().map(choice), selected = all.find(c => c.id === id)!;
    const file = files[id], personal = id === "machine", plain = id.replace(/\.grants$/, "");
    const workspace = selected.workspace ?? payload.workspace;
    const chain = ["machine", ...workspace ? ["workspaces/" + workspace] : [], plain].filter((scope, i, list) => files[scope] && list.indexOf(scope) === i).map(scope => all.find(c => c.id === scope)!);
    const block = (role?: string) => {
      const prefix = role ? ["roles", role] : ["defaults"];
      const layers: Layer[] = [{ file: "", at: [], own: false, cells: new Map([...flat(builtIn), ...brought.map((d): [string, unknown] => ["doors." + d.name, d.cell])]) }];
      for (const scope of chain) for (const name of role ? ["defaults", role] : ["defaults"])
        layers.push({ file: scope.file, at: name === role ? prefix : ["defaults"], own: scope === selected && (name === role || !role),
          cells: new Map(flat(name === role ? files[scope.id].roles?.[role] : files[scope.id].defaults)) });
      for (const name of new Set(chain.flatMap(scope => Object.keys(files[scope.id].doors ?? {}))))
        if (!layers.some(l => l.cells.has("doors." + name))) layers[0]!.cells.set("doors." + name, "allow");
      return [...new Set(layers.flatMap(l => [...l.cells.keys()]))].map(key => {
        const [head, ...rest] = key.split("."), path = [...prefix, head!, ...rest.length ? [rest.join(".")] : []];
        const row = resolve(key, layers, path, choices(key)), door = head === "doors" && role && selected.grants;
        const approved = files[plain + ".grants"]?.roles?.[role!]?.doors?.[rest.join(".")];
        return { ...row, key: path.join("."), ...selected.grants && { path: door ? path : undefined, choices: undefined, modified: !!(door && approved),
          json: door ? JSON.stringify(approved ?? declared(rest.join("."))) : row.json, effective: door && approved ? { file: selected.file, path: path.join("."), value: "allow" } : row.effective } };
      });
    };
    const declared = (name: string): Json => chain.reduce((found, scope) => files[scope.id].doors?.[name] ?? found, builtInDoors[name] ?? brought.find(d => d.name === name)?.declaration);
    const top = (root: string) => [...new Set(chain.flatMap(scope => Object.keys(files[scope.id][root] ?? {})))].map(name => ({ ...resolve(name, chain.map(scope => ({
      file: scope.file, at: [root], own: scope === selected, cells: new Map(Object.entries<unknown>(files[scope.id][root] ?? {})) })), [root, name]),
      ...(root === "accounts" || root === "companions" ? !personal : selected.grants) && { path: undefined } }));
    const added = plugins.map(({ id, enabled }) => ({ ...resolve(id, [
      { file: `settings/plugins/${id}.json`, at: ["plugins"], own: false, cells: new Map<string, unknown>([[id, enabled]]) },
      ...chain.map((scope): Layer => ({ file: scope.file, at: ["plugins"], own: scope === selected, cells: new Map(Object.entries<unknown>(files[scope.id].plugins ?? {})) })),
    ], ["plugins", id], ["true", "false"]), ...selected.grants && { path: undefined } }));
    const window = Object.entries(general).map(([name, [initial, options]]) => {
      const cells: Layer[] = [{ file: "", at: ["general"], own: false, cells: new Map([[name, initial]]) }];
      cells.push({ file: "settings/machine.json", at: ["general"], own: personal, cells: new Map(Object.entries<unknown>(files.machine.general ?? {})) });
      return { ...resolve(name, cells, ["general", name], options), ...!personal && { path: undefined } };
    });
    const names = [...new Set(chain.flatMap(scope => Object.keys(files[scope.id].roles ?? {})))].sort();
    const role: string | undefined = payload.permissionRole;
    const blocks = [undefined, ...names, ...role && !names.includes(role) ? [role] : []].map(name => ({ name, rows: block(name) }));
    const rows = [...blocks.flatMap(b => b.rows), ...top("accounts"), ...top("companions"), ...top("regulars"), ...top("doors"), ...added];
    const at = (name: string | undefined, key: string) => rows.find(r => r.key === [...name ? ["roles", name] : ["defaults"], key].join("."))?.effective.value;
    const casts = blocks.map(({ name }): RoleCast => ({ role: name, next: JSON.parse(at(name, "cast.next") ?? "[]"),
      cast: { provider: at(name, "cast.provider"), account: at(name, "cast.account"), model: at(name, "cast.model"), effort: at(name, "cast.effort") } }));
    const source = { file: "/work/limits.json", path: "rules.act.pub*" };
    const permissions = role === undefined ? undefined : ((): RolePermissions => ({
      role, companion: selected.grants ? plain : id + ".grants",
      request: payload.requestKind ? { kind: payload.requestKind, verdict: "refused", by: [{ kind: "act.pub*", name: "limit", source }], restricted: false, lacking: false } : undefined,
      doors: [...rows.filter(r => r.key.startsWith((role ? "roles." + role : "defaults") + ".doors.")).map(r => {
        const name = r.key.split(".doors.")[1]!, declaration = declared(name) as RolePermissions["doors"][number]["declaration"];
        const cell = r.effective.value === "false" ? "refused" as const : r.effective.value as "ask" | "allow";
        const kind = declaration.is === "own" ? declaration.kind : `act.${name}@1`, limited = name === "publish";
        return { name, declaration, cell, constraint: false, source: { file: builtInDoors[name] ? "" : "settings/machine.json", path: "doors." + name },
          decision: { kind, verdict: limited ? "refused" as const : cell, restricted: false, lacking: false,
            by: limited ? [{ kind: "act.pub*", name: "limit", source }] : [{ kind, name, source: r.effective.file ? r.effective : undefined }] } };
      }), { name: "limit", declaration: { kind: "act.pub*", is: "own" }, source, constraint: true, cell: "refused" }],
    }))();
    const kinds = ["person", "workspace", "repository", "room"] as const;
    const scopes = kinds.map((kind): ScopeGroup => ({ kind, canCreate: kind !== "person", choices: all.filter(c => c.kind === kind) }));
    const shown = Object.fromEntries(window.map(r => [r.key.slice(8), r.effective.value]));
    const companions = Object.entries<Json>(files.machine?.companions ?? {}).map(([id, who]) => ({ id, name: who.name, instructions: "", ...who }));
    const usual = (scopes: string[]) => Object.entries<any>(Object.assign({}, ...scopes.map(scope => files[scope]?.regulars))).flatMap(([companion, one]) => one ? [{ companion, ...one }] : []);
    // A place that leaves everyone out is told of too. Only one that nothing was said of goes by its workspace.
    const regulars = all.flatMap(({ kind, name, workspace, id, grants }) => {
      const at = [...workspace ? ["workspaces/" + workspace] : [], id];
      return kind === "person" || grants || !at.some(scope => Object.keys(files[scope]?.regulars ?? {}).length) ? [] : [{ [kind]: name, ...workspace && { workspace }, people: usual(at) }];
    });
    return { casts, companions, regulars, selected, scopes, permissions, workspace, workspaces: selected.kind === "repository" ? ["field", "garden"] : [],
      general: { ...shown, notifications: shown.notifications === "true" } as SettingsView["general"], settings: personal ? [...window, ...rows] : [...rows, ...window],
      problems: refused() ? { "settings/workspaces/garden.json": "defaults.instructions is false, where a text is expected" } : {},
      text: file ? JSON.stringify(file, null, 2) : "", hash: hash(id), activeHash: refused() && id === "workspaces/garden" ? "earlier" : hash(id),
      revision: revision(), excluded: [], repairAtSource: false };
  }

  function write({ scope, replaces, revision: judged, path, text, kind, reset }: Json): PressReply {
    if (judged !== revision()) return { retryable: false, refusal: { words: { key: "permissions.changed" } } };
    if (replaces !== hash(scope)) return { retryable: false, refusal: { words: { key: "views.denied" }, text: `the file's hash now is ${hash(scope)}` } };
    let value = reset && kind !== "handing" ? undefined : JSON.parse(text);
    if (kind === "cast") value = { ...value.cast, next: value.next };
    if (kind === "role") value = { ...value, cast: { ...value.cast.cast, next: value.cast.next } };
    const file = files[scope] ??= { version: 1 };
    if (!path) files[scope] = value;
    else {
      const parent = path.slice(0, -1).reduce((node: Json, key: string) => node[key] ??= {}, file);
      if (kind === "handing") {
        if (value.split === null) delete parent.doors?.split;
        else if (value.split !== undefined) (parent.doors ??= {}).split = value.split;
        value = value.delegates;
      }
      if (reset) delete parent[path.at(-1)]; else parent[path.at(-1)] = value;
    }
    writes[scope] = (writes[scope] ?? 1) + 1;
    return { retryable: false, inForce: true, outcome: { key: "settings.saved" } };
  }
  return { read, write, accounts: () => files.machine?.accounts ?? {} };
}

// Runtime's replies for the saved roles and the edits the interactions make. A cast it was not asked about has none.
const incomplete = { discovered: false, models: [], canSave: false, saveProblem: "roles.resolve" };
const autumn = { discovered: false, canSave: true, problem: "accounts.signingIn", models: [{ name: "Autumn", unavailable: "accounts.signingIn" }] };
const night = { account: "night", discovered: true, canSave: true, models: [{ name: "Spring" }, { name: "Summer" }] };
const day = { ...night, account: "day", problem: "accounts.notOffered", models: [{ name: "Spring" }, { name: "Summer", unavailable: "accounts.notOffered" }] };
const builder = (account: string, model?: string): RoleCast => ({ role: "builder", cast: { provider: "Meadow", account, model: "Summer" },
  next: [{ provider: "Grove", model: "Autumn" }, { provider: "Meadow", model }] });
const castKey = (value: RoleCast) => JSON.stringify(value, ["role", "cast", "next", "provider", "account", "model", "effort"]);
const casts = new Map<string, CastVerdict[]>([
  [castKey({ cast: {}, next: [] }), [incomplete]],
  [castKey({ role: "lead", cast: { provider: "Grove", model: "Autumn", effort: "high" }, next: [] }), [autumn]],
  [castKey({ role: "reviewer", cast: { provider: "Meadow", model: "Spring" }, next: [] }), [{ ...day, problem: undefined }]],
  [castKey(builder("day", "Summer")), [day, autumn, day]],
  [castKey(builder("night", "Summer")), [night, autumn, night]],
  [castKey(builder("night")), [night, autumn, { ...night, canSave: false, saveProblem: "roles.resolve" }]],
  [castKey(builder("night", "Spring")), [night, autumn, night]],
]);
export const casting = (value: RoleCast) => casts.get(castKey(value));

// Four drivers that differ in what they can do: Meadow reports windows in percent that reset together, Grove reports a quota with overage and signs in by
// a link, Brook has no sign-in at all, and no installed driver serves Heath.
export function providers(state: string): Row["providers"] {
  const account: AccountView = { name: "day", enabled: true, phase: "signedIn", identity: "Garden", readAt: at,
    ready: true, busy: false, canConnect: true, local: false, models: ["Spring", "Summer"], usage: [] };
  const driver = { ignoreCase: false, variables: ["PATH"], reported: [], sharedResets: [], accounts: [], byCode: false, sites: [] };
  const anywhere = { byCode: true, siteHome: "~/.grove", sites: [{ id: "", name: "Meadowland" }, { id: "hill:1", name: "Hill: Garden" }] };
  const meadow = { homeVariable: "MEADOW_HOME", siteHome: "~/.meadow", homes: "/desk/accounts/Meadow" }, grove = { homeVariable: "GROVE_HOME", homes: "/desk/accounts/Grove", ...anywhere };
  if (state === "settings-empty" || state === "settings-sign-in") return [{ ...driver, provider: "Meadow", ...meadow }, { ...driver, provider: "Grove", ...grove }];
  const usage = (minutes: number, utilization: number, resets = next) => ({ at, percent: true, quota: { window: "Meadow/" + minutes + "m", period: { minutes, allowance: "Meadow" }, status: "allowed", blocks: false, utilization, resets } });
  return [
    { ...driver, provider: "Meadow", ignoreCase: true, sharedResets: [{ at: next, accounts: [
      { name: "day", windows: ["Meadow/300m"], turn: false }, { name: "night", windows: ["Meadow/10080m"], turn: true },
    ] }], ...meadow, accounts: [
      { ...account, models: ["Spring"], usage: [usage(300, .35), usage(10080, .62, "2026-12-06T09:00:00Z")] },
      { ...account, name: "night", identity: "Orchard", phase: "limited", ready: false, limit: { at, resets: next }, hold: { until: next, known: true },
        usage: [{ at, percent: true, quota: { ...usage(10080, 1).quota, status: "rejected", blocks: true } }] },
    ] },
    { ...driver, provider: "Brook", variables: ["PROFILE"], accounts: [
      { ...account, name: "local", local: true, canConnect: false, phase: "noSignIn", identity: undefined, models: undefined, readAt: undefined },
    ] },
    { ...driver, provider: "Heath", variables: [], problem: { key: "accounts.noDriver" }, accounts: [
      { ...account, name: "dawn", ready: false, canConnect: false, phase: "unchecked", identity: undefined, models: undefined, readAt: undefined },
    ] },
    { ...driver, provider: "Grove", ...grove, accounts: [
      { ...account, identity: undefined, ready: false, phase: "signingIn", busy: true, step: "waiting", models: undefined, prompt: { link: "https://example.org/login", code: "ABCD", returns: true, pastes: false, given: false } },
      { ...account, name: "night", ready: false, phase: "expired", models: ["Autumn"],
        usage: [{ at, percent: false, quota: { window: "daylight", period: { minutes: 300 }, status: "allowed_warning", blocks: false, utilization: .89, overage: "allowed" } }] },
      { ...account, name: "extra", site: "hill:1", local: true, ready: false, identity: undefined, enabled: false, phase: "signedOut", models: undefined },
    ] },
  ];
}
