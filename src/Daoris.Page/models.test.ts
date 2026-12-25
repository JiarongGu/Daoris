// Hundreds of models: what a search finds first, what stays apart, and what a role's entry can be put on. The models are made up and nothing is asked of one.
import { test } from "node:test";
import assert from "node:assert/strict";
import { arrange, findModels } from "../../packages/ui/src/prompt/pickers/catalogue.ts";
import { fitRun } from "../../packages/ui/src/prompt/pickers/run.ts";
import { agentOf } from "./src/core/branches.ts";
import { knownOf, levelsOf, offers, providersAt, recentAgents } from "./src/core/models.ts";
import { catalogue, described, judged, manyProviders } from "./src/gallery/models.ts";
import { row } from "./src/gallery/row.ts";
import type { Model, Row } from "./src/gen/views.ts";

const rows = (...list: Row[]) => new Map([row("accounts", "accounts", { providers: manyProviders() }), ...list].map(one => [one.id, one]));
const names = (query: string, models = described) => findModels(models, query).map(({ model }) => `${model.maker} ${model.name}`);

test("a model is found however its name is spaced, and a version never runs into another", () => {
  assert.equal(described.length, 352);
  for (const query of ["orchard summer 5.1", "summer5.1 orchard", "ORCHARD Summer-5-1", "orchard/summer-5.1"]) assert.equal(names(query)[0], "Orchard Summer 5.1", query);
  assert.ok(names("5.1").every(name => name.includes("5.1")));
  assert.deepEqual(names("51"), []);
  const fours = names("meadow autumn 4");
  assert.deepEqual([fours[0], fours.at(-1)], ["Meadow Autumn 4.1", "Meadow Autumn 5.4 Long"], "the version asked for comes before a smaller part of another");
  const short = names("sum5"), byName = short.filter(name => /Summer 5\./.test(name));
  assert.deepEqual(short.slice(0, byName.length), byName, "a name cut short in front of its version, and then a maker's");
  assert.ok(byName.length > 20 && short.slice(byName.length).every(name => /^Summit .* 5\./.test(name)));
  assert.ok(names("grove5").every(name => /^Grove .* 5\./.test(name)));
  const models = [{ id: "a", name: "GPT-5.2" }, { id: "b", name: "Claude 4-5" }, { id: "c", name: "远山 大", maker: "山海" }, { id: "d", name: "Old 2024-5" }];
  assert.deepEqual(["gpt5", "claude 4.5", "ys", "shanhai", "sh"].map(query => findModels(models, query).map(({ model }) => model.id)), [["a"], ["b"], ["c"], [], ["c"]]);
  assert.deepEqual(findModels(models, "gpt5")[0]!.ranges, [[0, 5]]);
});

test("the list keeps every model once under its maker, and a search counts them for each", () => {
  const { sections } = arrange({ models: described, query: "", recent: ["grove/spring", "gone"] }), [recent, ...own] = sections;
  assert.deepEqual(recent!.rows.map(({ model }) => model!.id), ["grove/spring"]);
  assert.equal(new Set(own.flatMap(({ rows }) => rows.map(({ key }) => key))).size, 352);
  const { counts, total } = arrange({ models: described, query: "spring", maker: "Brook" });
  assert.equal([...counts.values()].reduce((a, b) => a + b), total);
  assert.equal(arrange({ models: described, query: "harbor", maker: "Brook" }).sections.length, 0);
});

test("a name can be written only where the maker takes one, and never beside the model that has it", () => {
  const ask = (query: string, maker?: string) => arrange({ models: described, makers: [{ name: "Meadow" }, { name: "Heath", named: true }, { name: "Brook", named: true }], query, maker, own: true })
    .sections.flatMap(({ rows }) => rows.flatMap(({ own }) => own ? [own.maker] : []));
  assert.deepEqual([ask("spring"), ask("Fern 1"), ask("Fern 1", "Meadow"), ask("Fern 1", "Heath")], [["Heath"], ["Heath", "Brook"], [], ["Heath"]]);
});

test("an account goes along only to a model it can run", () => {
  const accounts = [{ id: "work", name: "Work", maker: "Orchard", state: "ready" as const }, { id: "any", name: "Any", state: "ready" as const }];
  const models = [...described, { id: "own", name: "Own", maker: "Meadow", accounts: ["work"] }], to = (model: string, account: string) => fitRun({ model, account }, models, [], accounts).account;
  assert.deepEqual([to("orchard/spring", "work"), to("meadow/spring", "work"), to("meadow/spring", "any"), to("own", "work"), to("own", "any")], ["work", null, "any", "work", null]);
});

test("an effort falls to the nearest level a model has, stays where none was reported and goes where none can be set", () => {
  const efforts = ["low", "medium", "high", "max"].map(id => ({ id, name: id })), facts = { full: ["low", "medium", "high", "max"], short: ["low", "medium"], deep: ["high", "max"], none: [], silent: undefined };
  const models = Object.entries(facts).map(([id, efforts]) => ({ id, name: id, efforts })), to = (model: string, effort?: string) => fitRun({ model, effort }, models, efforts).effort;
  assert.deepEqual([to("full", "max"), to("short", "max"), to("deep", "low"), to("none", "max"), to("silent", "max"), to("short")], ["max", "medium", "high", undefined, "max", undefined]);
  assert.deepEqual([to("silent", "own"), to("full", "own")], ["own", undefined], "a level in a maker's own words has no neighbour to fall to");
  const reported = [...efforts, { id: "default", name: "default" }];
  assert.equal(fitRun({ model: "full", effort: "default" }, models, reported).effort, undefined, "an explicit reset must never become the deepest level of the next model");
  assert.equal(fitRun({ model: "a", effort: "default" }, [{ id: "a", name: "a", efforts: ["default", "low"] }], reported).effort, "default");
  const twice = [{ id: "a", name: "a", efforts: ["low"], byAccount: { work: { efforts: ["low", "max"] }, quiet: {} } }], on = (account: string | null) => fitRun({ model: "a", effort: "max", account }, twice, efforts).effort;
  assert.deepEqual([on("work"), on(null), on("quiet")], ["max", "low", "max"]);
});

test("what several accounts say of a model is told for all of them only where it holds for each", () => {
  const login = (name: string, catalog?: Model[], enabled = true) => ({ name, enabled, phase: "signedIn" as const, ready: true, busy: false, canConnect: true, usage: [], catalog, models: catalog?.map(one => one.name) });
  const maker = (...accounts: ReturnType<typeof login>[]) => ({ provider: "Fern", accounts, byCode: false, ignoreCase: false, reported: [], sharedResets: [], sites: [], variables: [], catalog: [{ name: "one", window: 100, inputs: ["text"] }, { name: "gone" }] });
  const day = login("day", [{ name: "one", window: 1000, efforts: ["high", "low", "max"], defaultEffort: "high", inputs: ["text", "image"] }, { name: "own" }]), night = login("night", [{ name: "one", efforts: ["low", "high"], defaultEffort: "low" }]);
  const { byAccount, accounts, ...all } = knownOf(maker(day, night, login("off", [{ name: "one", efforts: [] }], false))).get("one")!;
  assert.deepEqual([all.window, all.efforts, all.defaultEffort, all.inputs, accounts], [100, ["low", "high"], undefined, ["text"], undefined], "the driver fills in for the silent one, and an account that is off says nothing");
  assert.deepEqual([byAccount!.day!.efforts, byAccount!.day!.window, byAccount!.night!.defaultEffort], [["low", "high", "max"], 1000, "low"]);
  const known = knownOf(maker(day, night));
  assert.deepEqual([known.get("own")!.accounts, known.get("own")!.efforts], [["day"], undefined]);
  assert.deepEqual(knownOf(maker(day, login("late"))).get("own")!.accounts, undefined, "one that has not reported can still be asked");
  assert.deepEqual(offers(new Map([["accounts", row("accounts", "accounts", { providers: [maker(login("late"))] })]]), {}).models.map(({ model }) => model), ["one", "gone"], "until then it is what the driver names");
  assert.deepEqual(levelsOf([{ efforts: ["max", "low"] }, { efforts: ["turbo", "minimal"] }]), ["minimal", "low", "max", "turbo"]);
});

test("a new direction takes nothing from the agent before it once another one is chosen", () => {
  const from = row("session/1", "session", { evidence: { seq: 1, resolved: { provider: "Meadow", model: "Spring", effort: "high", account: "day" } } });
  assert.deepEqual(agentOf(from, { text: "" }), { provider: "Meadow", model: "Spring", effort: "high" });
  assert.deepEqual(agentOf(from, { text: "", provider: "Grove", model: "Spring" }), { provider: "Grove", model: "Spring", effort: undefined, account: undefined });
});

test("an entry is offered every maker's models, with Runtime's word on its own", () => {
  const entry = { provider: "Meadow", account: "night", model: "Summer", effort: "high" }, [verdict] = judged({ cast: entry, next: [] });
  const { models, makers } = offers(rows(), entry, verdict), find = (id: string) => models.find(one => one.id === id)!;
  assert.equal(models.length, catalogue.reduce((sum, one) => sum + one.models.length, 0));
  assert.deepEqual([find("Meadow · Summer").why, find("Meadow · Spring").why, find("Prairie · Spring").why, find("Grove · Spring").why], ["accounts.notOffered", undefined, "accounts.noneReady", undefined]);
  assert.deepEqual([find("Meadow · Spring").resets, find("Grove · Spring").resets, offers(rows(), { provider: "Meadow" }).models.at(-1)!.resets], [undefined, true, undefined]);
  assert.deepEqual(makers.filter(({ named }) => named).map(({ name }) => name), ["Heath"]);
  const own = offers(rows(), { provider: "Heath", model: "Fern 1" });
  assert.ok(own.models.some(({ id }) => id === "Heath · Fern 1") && own.makers.at(-1)!.named, "a name written before stays in the list");
});

test("which accounts listed a model stays with it across makers, without picking an account", () => {
  const { models } = offers(rows(), { provider: "Meadow", account: "night" }, judged({ cast: { provider: "Meadow", account: "night" }, next: [] })[0]);
  const listed = (name: string) => models.find(one => one.id === name)?.reportedBy;
  assert.deepEqual(listed("Meadow · Spring"), ["day", "night"]);
  assert.deepEqual(listed("Meadow · Summer"), ["day"]);
  assert.deepEqual(offers(rows(), { provider: "Grove" }).models.find(one => one.id === "Meadow · Spring")?.reportedBy, ["day", "night"]);
});

test("the same login name in another project supplies the role's model details and search tags", () => {
  const entry = { provider: "Meadow", account: "day", model: "Spring" }, [verdict] = judged({ cast: entry, next: [] });
  const source = rows(), account = source.get("accounts")!.providers![0]!.accounts[0]!;
  account.catalog = [{ name: "Spring", window: 12000, efforts: ["slow"] }];
  const models = offers(source, entry, { ...verdict!, scopedAccounts: {
    day: { phase: "signedIn", ready: true, catalog: [{ name: "Spring", window: 65000, efforts: ["careful"] }] },
    night: { phase: "signedIn", ready: true, catalog: [{ name: "Summer" }] },
  } }).models;
  const spring = models.find(one => one.id === "Meadow · Spring")!;
  assert.deepEqual(spring.reportedBy, ["day"]);
  assert.equal(spring.known.window, 65000);
  assert.deepEqual(spring.known.efforts, ["careful"]);
  assert.equal(account.catalog[0]!.window, 12000);
});

test("a ready account cannot stand in for a signed-out one that alone offers a model", () => {
  const source = rows(), [day] = source.get("accounts")!.providers!.find(one => one.provider === "Meadow")!.accounts;
  Object.assign(day!, { ready: false, phase: "signedOut" });
  const { models } = offers(source, { provider: "Grove" });
  assert.equal(models.find(one => one.id === "Meadow · Summer")?.why, "accounts.noneReady");
  assert.equal(models.find(one => one.id === "Meadow · Spring")?.why, undefined);
});

test("switching maker uses the project's login for every choice, including its capacities and availability", () => {
  const source = rows(), providers = source.get("accounts")!.providers!, meadow = providers.find(x => x.provider === "Meadow")!;
  Object.assign(meadow.accounts[0]!, { identity: "personal", usage: [{ used: 80 }], busy: true });
  const here = providersAt(providers, name => name === "Meadow" ? {
    day: { phase: "signedIn", ready: true, catalog: [{ name: "Rain", window: 92000, efforts: ["long"] }] },
    night: { phase: "signedOut", ready: false, catalog: [{ name: "Snow" }] },
  } : undefined);
  const { models } = offers(source, { provider: "Grove" }, undefined, here);
  const rain = models.find(one => one.id === "Meadow · Rain")!;
  assert.deepEqual([rain.known.window, rain.known.efforts, rain.reportedBy, rain.why], [92000, ["long"], ["day"], undefined]);
  assert.equal(models.find(one => one.id === "Meadow · Snow")?.why, "accounts.noneReady");
  assert.ok(!models.some(one => one.id === "Meadow · Summer"));
  const day = here.find(m => m.provider === "Meadow")!.accounts[0]!;
  assert.deepEqual([day.identity, day.usage, day.busy], [undefined, [], false]);
  assert.equal(meadow.accounts[0]!.identity, "personal");
  assert.ok(offers(source, { provider: "Grove" }).models.some(one => one.id === "Meadow · Summer"));
});

test("the agents that worked last come first, each once", () => {
  const ran = (id: string, at: string, model: string) => row("session/" + id, "session", { at, evidence: { seq: 1, resolved: { provider: "Meadow", model } } });
  assert.deepEqual(recentAgents(rows(ran("1", "2026-12-01T08:00:00Z", "Spring"), ran("2", "2026-12-01T10:00:00Z", "Summer"), ran("3", "2026-12-01T11:00:00Z", "Spring"))), ["Meadow · Spring", "Meadow · Summer"]);
});
