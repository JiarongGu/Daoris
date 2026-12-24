import type { ExtensionView, PluginPackage, Row } from "../gen/views.ts";
import { type Actions, definite, type Operation } from "./press.ts";
import type { Rows, Screen } from "./store.ts";

/// The contracts a start can be extended in, from what everything stands on to what a person looks at.
export const layers = ["platform", "drivers", "formats", "services", "displays"];

/// One native plugin as a person thinks of it. The list names a changed one twice: what runs now, and what the next start takes.
export type Extension = { name: string; now?: ExtensionView; next?: ExtensionView };

export function extensionsOf(list: ExtensionView[] = []): Extension[] {
  const found = new Map<string, Extension>();
  for (const entry of list) {
    const later = entry.state === "next" || entry.state === "off";
    found.set(entry.name, { ...found.get(entry.name), name: entry.name, [later ? "next" : "now"]: entry });
  }
  return [...found.values()];
}

/// Whether it is still on the list. One taken off it runs until Daoris closes and has nothing more to change.
export const isListed = ({ now, next }: Extension) => !!next || !!now && now.state !== "leaving";
/// Whether the next start loads it.
export const takesPart = ({ now, next }: Extension) => next ? next.state === "next" : !!now && now.state !== "leaving";
/// Whether the next start will differ from this one.
export const waitsForStart = ({ now, next }: Extension) => next?.state === "next" || now?.state === "leaving";

/// What this start runs. One that failed brought nothing.
export const inForce = ({ now }: Extension) => now && now.state !== "failed" ? now.layers : [];

/// How many of the things added do not work as they were installed.
export const troubled = (rows: Rows) =>
  (rows.get("plugins")?.plugins?.filter(p => p.files !== "ready").length ?? 0) + (rows.get("extensions")?.extensions?.filter(e => e.state === "failed").length ?? 0);

/// The panels one display shows on this page. It can have one for each thing it follows.
export const panelsOf = (panels: Row[], display?: string) => display === undefined ? []
  : panels.filter(({ id }) => id === "panel/" + display || id.startsWith("panel/" + display + "/"));

/// The conversations that wait for a driver nobody brings now, by whose it is.
export function undriven(sessions: Row[]) {
  const found = new Map<string, Row[]>();
  for (const row of sessions) {
    const provider = row.detail?.key === "views.stopped.driver" ? row.detail.args?.provider : undefined;
    if (provider) found.set(provider, [...found.get(provider) ?? [], row]);
  }
  return [...found];
}

/// What a link into this section leads to: the card of one thing that was added, or what a system extension does now.
export function spotOf(key = "", all: Extension[] = []): { running: boolean; card?: string; plugin?: string; display?: string } {
  const cut = key.indexOf("/"), kind = cut < 0 ? key : key.slice(0, cut), name = key.slice(cut + 1);
  if (kind === "extension") return { running: true, plugin: name };
  if (kind === "display") return { running: true, display: name,
    plugin: all.find(item => inForce(item).some(layer => layer.contract === "displays" && layer.name === name))?.name };
  return kind === "running" ? { running: true } : { running: false, card: cut < 0 ? undefined : key };
}

const changes = ["install", "refresh", "remove", "enable", "disable"];
/// What a press was about, by the name its own row gives it.
const subject = ({ request }: Operation) => {
  const { id, name } = request.payload as { id?: string; name?: string };
  return id ?? name;
};

/// Adding, reading again and removing. A press stays with its own row, so its answer stands beside the thing it changed.
export function extensionActions(actions: Actions, screen: () => Screen) {
  const row = "extensions";
  const press = (row: "plugins" | "extensions", verb: string, payload: object, settled?: Operation["settled"]) =>
    actions.run(row, screen().rows.get(row)?.version ?? 0, verb, payload, settled, "independent",
      // What an earlier change said is no longer so once another is pressed.
      changes.includes(verb) ? { related: op => changes.includes(op.request.verb) } : undefined);
  const adding = () => actions.draft(row);

  function dismiss() {
    for (const verb of ["look", "install"]) actions.forget("plugins", verb);
    actions.forget("extensions", "install");
    actions.edit(row);
  }

  /// Reading a folder runs nothing of it. What holds no plugin may still be a native one, which only the person can say.
  async function look(folder: string) {
    actions.edit(row, { kind: "reading", folder, packages: undefined });
    await press("plugins", "look", { folder }, ({ refusal, packages }) => {
      if (adding().folder === folder) actions.edit(row, { kind: refusal ? "native" : "found", packages });
    });
  }

  async function find() {
    if (adding().kind === "choosing") return;
    dismiss();
    actions.edit(row, { kind: "choosing" });
    const { folder, refusal } = await actions.query("home", 0, "folder");
    // Put away while the dialog was open: the choice is no longer wanted.
    if (adding().kind !== "choosing") return;
    if (folder) await look(folder);
    else actions.edit(row, refusal && { kind: "unchosen", text: refusal.text ?? "" });
  }

  function install({ id }: PluginPackage) {
    const { folder } = adding();
    return press("plugins", "install", { folder, id }, ({ refusal }) => {
      const { packages = [], folder: now } = adding();
      if (refusal || now !== folder) return;
      if (packages.length === 1) actions.edit(row);
      else actions.edit(row, { packages: packages.map(p => p.id === id ? { ...p, installed: folder } : p) });
    });
  }

  function installNative() {
    const { folder } = adding();
    return press("extensions", "install", { path: folder }, ({ refusal }) => {
      if (!refusal && adding().folder === folder) {
        actions.forget("plugins", "look");
        actions.edit(row);
      }
    });
  }

  return {
    adding, find, look, dismiss, install, installNative,
    refresh: (id: string) => press("plugins", "refresh", { id }),
    remove: (id: string) => press("plugins", "remove", { id }),
    turn: (name: string, on: boolean) => press("extensions", on ? "enable" : "disable", { name }),
    removeNative: (name: string) => press("extensions", "remove", { name }),
    /// What became of the last change to one thing. An install says so where it was pressed.
    about: (row: "plugins" | "extensions", name: string) =>
      changes.flatMap(verb => verb !== "install" && actions.operation(row, verb) || []).filter(op => subject(op) === name),
    /// A removal whose thing is no longer listed, so nothing is left to say it beside.
    removed(row: "plugins" | "extensions", listed: string[]) {
      const op = actions.operation(row, "remove");
      return op && !listed.includes(subject(op)!) ? op : undefined;
    },
    /// The plugin being installed now, by the name its folder gives it.
    installing() {
      const op = actions.operation("plugins", "install");
      return op && !definite(op.reply) ? subject(op) : undefined;
    },
    busy: (row: "plugins" | "extensions") => changes.some(verb => actions.busy(row, verb)),
  };
}
