import type { AccountView, Cast, CastVerdict, Model, RoleCast, Row } from "../gen/views.ts";
import type { EffortOption, ModelOption } from "@daoris/ui/prompt";
import { at } from "./row.ts";

// Hundreds of made-up models of nine makers. No maker, model or number here stands for a real one, and nothing asks a model anything.
const sizes: [maker: string, models: number][] = [["Meadow", 64], ["Orchard", 58], ["Grove", 52], ["Brook", 47], ["Harbor", 41], ["Summit", 36], ["Lantern", 30], ["Prairie", 24]];
const lines = ["Spring", "Summer", "Autumn", "Winter", "Rain", "Cloud", "River", "Stone"], kinds = ["", " Mini", " Pro", " Long"];

/// `Summer`, then `Summer 4.5 Mini` and so on: the plain names are the ones the other samples use.
const namesOf = (many: number) => [...lines.slice(0, 4), ...Array.from({ length: many - 4 }, (_, i) => `${lines[i % 8]} ${5 - Math.floor(i / 32)}.${Math.floor(i / 8) % 4 + 1}${kinds[Math.floor(i / 8) % 4]}`)];
const talk = ["For long, many-sided work", "For everyday questions", "For quick sorting and tidying"], room = [1_000_000, 200_000, 128_000];
const five = ["low", "medium", "high", "xhigh", "max"];
// Winters have no effort to set and rains stop at medium, wherever a maker reports levels at all.
const upTo = (name: string, levels: string[]) => name.startsWith("Winter") ? [] : name.startsWith("Rain") ? levels.slice(0, 2) : levels;
/// What each maker says of a model. They differ as makers do: one tells everything, one gives its levels from deep to light and no window, one has names of its own
/// for the models of others, one says that nothing can be set, one leaves the window to its driver, and one gives the bare names.
const reports: Record<string, (name: string, i: number, account: string) => Omit<Model, "name">> = {
  Meadow: (name, i, account) => ({ description: talk[i % 3], window: account === "night" ? 200_000 : 1_000_000, efforts: upTo(name, account === "night" ? five.slice(0, 3) : five), defaultEffort: "medium", inputs: ["text", "image", "file"],
    features: account === "night" ? ["web-search"] : ["web-search", "fast"] }),
  Orchard: (name, i) => ({ displayName: name, description: talk[i % 3], efforts: name.startsWith("Winter") ? [] : ["high", "medium", "low", "minimal"], defaultEffort: "medium", inputs: ["text", "image"] }),
  Grove: name => ({ displayName: name, window: 400_000, efforts: upTo(name, five.slice(0, 4)), defaultEffort: "medium", inputs: ["text", "image"] }),
  Harbor: () => ({ window: 256_000, efforts: [], inputs: ["text"] }),
  Lantern: (name, i) => ({ displayName: name, description: `${talk[i % 3]}. Made by ${sizes[i % 4]![0]}`, window: room[i % 3], efforts: i % 2 ? undefined : ["none", "low", "high"], inputs: ["text"] }),
};
const wire = (maker: string, name: string) => maker === "Lantern" ? "hosted/" + name.toLowerCase().replaceAll(" ", "-") : name;
export const catalogue = sizes.map(([maker, many]) => ({ maker, names: namesOf(many) })).map(({ maker, names }) => ({ maker, names, models: names.map(name => wire(maker, name)) }));

const account = (name: string, models: string[] | undefined, fields: Partial<AccountView> = {}): AccountView =>
  ({ name, enabled: true, phase: "signedIn", ready: true, busy: false, canConnect: true, local: false, readAt: at, models, usage: [], ...fields });
const listing = (maker: string, names: string[], login: string, fields?: Partial<AccountView>) => account(login, names.map(name => wire(maker, name)),
  { catalog: names.map((name, i) => ({ name: wire(maker, name), ...reports[maker]?.(name, i, login) })), ...fields });
const within = (utilization: number): AccountView["usage"] => [{ at, percent: true, quota: { window: "5h", period: { minutes: 300 }, status: "allowed", blocks: false, utilization, resets: "2026-12-02T14:00:00Z" } }];
/// Nobody is signed in at Prairie, Meadow's second account offers half of its models and less of each, and Heath has not said what it runs.
export const manyProviders = (): Row["providers"] => [...catalogue.map(({ maker, names }) => ({ provider: maker, accounts: maker === "Prairie" ? [listing(maker, names, "day", { ready: false, phase: "signedOut" })]
  : [listing(maker, names, "day", { usage: within(.35) }), ...maker === "Meadow" ? [listing(maker, names.filter((_, i) => i % 2 === 0), "night", { usage: within(.08) })] : []],
  ...maker === "Summit" ? { catalog: names.map((name): Model => ({ name, window: 256_000 })) } : {} })), { provider: "Heath", accounts: [account("local", undefined, { phase: "noSignIn", canConnect: false })] }]
  .map(one => ({ ignoreCase: false, variables: [], reported: [], sharedResets: [], byCode: false, sites: [], ...one }));

/// What Runtime would answer about any entry over these accounts.
export const judged = ({ cast, next }: RoleCast): CastVerdict[] => [cast, ...next].map(({ provider, account, model }: Cast) => {
  const own = manyProviders()!.find(one => one.provider === provider), asked = own?.accounts.filter(one => !account || one.name === account) ?? [], discovered = asked.length > 0 && asked.every(({ models }) => models);
  const why = (name: string) => !discovered || asked.some(({ models, ready }) => ready && models!.includes(name)) ? undefined : asked.some(({ ready }) => ready) ? "accounts.notOffered" : "accounts.signedOut";
  return { account, discovered, canSave: !!(provider && model), saveProblem: provider && model ? undefined : "roles.resolve", problem: model && why(model),
    models: [...new Set(own?.accounts.flatMap(({ models }) => models ?? []))].map(name => ({ name, unavailable: why(name) })) };
});

export const efforts: EffortOption[] = ["low", "medium", "high", "max"].map(id => ({ id, name: id[0]!.toUpperCase() + id.slice(1) }));
/// The same models with everything a catalogue can say of one. Every fourth has no effort to set, every fifth stops at medium, and Brook has not said. Orchard's
/// account for work can do more than what holds for all of its accounts.
export const described: ModelOption[] = catalogue.flatMap(({ maker, names }) => names.map((name, i): ModelOption => {
  const levels = maker === "Brook" ? undefined : i % 4 === 3 ? [] : efforts.slice(0, i % 5 === 4 ? 2 : 4).map(({ id }) => id), accepts = i % 2 ? ["image"] as const : ["image", "file"] as const, work = { context: room[i % 3], accepts, features: ["web-search", "fast"], efforts: levels, defaultEffort: "medium" };
  return { id: `${maker}/${name}`.toLowerCase().replaceAll(" ", "-"), name, maker, detail: talk[i % 3], minor: i >= 40, ...work, ...maker === "Prairie" ? { unavailable: "Nobody is signed in" } : {},
    ...maker === "Orchard" ? { context: 128_000, efforts: levels?.slice(0, 2), features: ["web-search"], byAccount: { work } } : {} };
}));
