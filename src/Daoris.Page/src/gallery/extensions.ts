// One fictional home's plugins and native extensions, in each way one can stand, and what a press makes of them.
import type { ExtensionState, ExtensionView, PluginOffer, PluginPackage, PluginView, PressReply, Row } from "../gen/views.ts";

const offer = (door: string, title: string, summary: string, more: Partial<PluginOffer> = {}): PluginOffer =>
  ({ door, title, summary, connector: door.split(".")[1], asks: false, hidden: false, ...more });
const at = "2026-12-01T11:40:00Z";

const tidy: PluginView = { id: "tidy", title: "Tidy", enabled: true, files: "changed", format: "claude", folder: "/plugins/tidy", version: "1.4.0", author: "Orchard",
  description: "Finds notes nobody opened this year and puts them in order.", unused: ["hooks"],
  connectors: [{ name: "tidy", runs: "node serve.js", running: 2 }],
  offers: [offer("plugin.tidy.search", "Search notes", "Finds a note by any word in it."),
    offer("plugin.tidy.clear", "Clear a folder", "Deletes every note in a folder.", { asks: true }),
    offer("plugin.tidy.skill.sweep", "sweep", "How to clean up after the season.", { connector: undefined, hint: "a folder" })] };
const almanac: PluginView = { id: "almanac", title: "Almanac", enabled: false, files: "ready", format: "claude", folder: "/plugins/almanac", unused: [],
  connectors: [{ name: "almanac", runs: "almanac --serve", running: 0, problem: "almanac is not on this computer." }],
  offers: [offer("plugin.almanac.skill.frost", "frost", "When the first frost is likely.", { connector: undefined })] };

const native: ExtensionView[] = [
  { name: "Echo", version: "1.0.0", state: "running", layers: [{ contract: "drivers", name: "Brook", now: { attached: true, stands: [], untaken: [], turns: 1 } }] },
  { name: "Journal", version: "2.1.0", state: "running", layers: [
    { contract: "services", name: "journal", says: "24 entries kept.", saidAt: at, now: { attached: true, turns: 0, untaken: ["act.prune@1"], stands: [
      { does: "intercepts", kinds: ["act.plant@1"], inHand: 1, waiting: 2, had: 7, lastAt: at },
      { does: "follows", kinds: ["session.closed@1"], inHand: 0, waiting: 0, had: 24, lastAt: at },
    ] } }, { contract: "displays", name: "journal" }] },
  { name: "Greenhouse", version: "0.3.0", state: "failed", layers: [], problem: "It could not reach the greenhouse." },
  { name: "Headroom", version: "1.2.0", state: "next", layers: [{ contract: "platform" }] },
];

/// The tools a plugin adds, as the settings beside it hold them.
export const doors = (state: string) => state !== "settings-extensions" ? [] : [tidy, almanac].flatMap(p => p.offers.map(o => (
  { name: o.door, cell: o.asks ? "ask" : "allow", declaration: { kind: `act.${o.door}@1`, is: "plugin" } })));
export const switches = (state: string) => state !== "settings-extensions" ? [] : [tidy, almanac].map(({ id, enabled }) => ({ id, enabled }));

export function installed(state: string) {
  const empty = state !== "settings-extensions";
  let plugins = empty ? [] : [tidy, almanac], extensions = empty ? [] : native;
  const press: PluginPackage = { id: "press", title: "Press", format: "claude", version: "0.9", description: "Lays out the season's notes as one page.",
    skills: ["layout"], connectors: [{ name: "press", runs: "node press.js", running: 0 }], unused: [] };
  return {
    rows: (row: (id: string, kind: string, values: Partial<Row>) => Row) => [
      row("plugins", "plugins", { acts: ["look", "install", "refresh", "remove"], plugins }),
      row("extensions", "extensions", { acts: ["install", "enable", "disable", "remove"], extensions }),
    ],
    press(row: string, verb: string, payload: { id?: string; name?: string; folder?: string }): PressReply {
      const { id = "", name = "", folder } = payload, words = (of: string): PressReply => (
        { retryable: false, outcome: { key: `${row}.done.${verb}`, args: { name: of } } });
      if (row === "plugins") {
        if (verb === "look") return { retryable: false, packages: [press] };
        if (verb === "remove") plugins = plugins.filter(p => p.id !== id);
        if (verb === "refresh") plugins = plugins.map(p => p.id === id ? { ...p, files: "ready" } : p);
        if (verb === "install") plugins = [...plugins, { ...almanac, id, title: press.title, enabled: true, folder, offers: [], connectors: press.connectors }];
        return words(id);
      }
      const now = extensions.filter(e => e.name === name && e.state !== "next" && e.state !== "off");
      const later = (state: ExtensionState): ExtensionView[] => extensions.filter(e => e.name === name).slice(0, 1).map(e => ({ ...e, state }));
      const turned = verb === "enable" ? now.length ? now.map(e => ({ ...e, state: "running" as const })) : later("next")
        : [...now.map(e => ({ ...e, state: "leaving" as const })), ...(verb === "disable" ? later("off") : [])];
      extensions = extensions.flatMap((e, i) => e.name !== name ? [e] : extensions.findIndex(x => x.name === name) === i ? turned : []);
      return words(name);
    },
  };
}
