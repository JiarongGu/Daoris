// The roles the opening offers (note 186): those of the place the work goes to, whatever Settings was left at, through a change of mind and late answers.
import { test } from "node:test";
import assert from "node:assert/strict";
import type { PressReply, Row, ScopeChoice, SettingsView } from "../gen/views.ts";
import { row } from "../gallery/row.ts";
import { address, assign, choose, everyone, gather, meet } from "./opening.ts";
import { groundFor, movedTo } from "./handing.ts";
import { lacking, rolesHere } from "./roles.ts";
import { Store } from "./store.ts";

const garden = { name: "garden", folder: "D:/Work/garden", line: "trunk", workspace: "web" }, orchard = { name: "orchard", folder: "D:/Work/orchard", line: "main" };
const project = { kind: "project", repo: garden } as const, nowhere = { kind: "none" } as const, shed = { kind: "none", workspace: "shed" } as const;
type Asked = { at: string; answer: (reply: Partial<PressReply>) => Promise<void> };

/// What the host reads at a place. Each role is its name, or the name with the model it has there.
function view(id: string, ...roles: string[]): SettingsView {
  const casts = roles.map(role => { const [name, model = "Summer"] = role.split(":"); return { role: name, cast: { provider: "Orchard", model }, next: [] }; });
  return { casts: [{ cast: {}, next: [] }, ...casts], settings: [], scopes: [], companions: ["wren", "rook"].map(id => ({ id, name: id, instructions: "" })), regulars: [], general: {}, selected: { id } } as unknown as SettingsView;
}
const settle = () => new Promise(done => setImmediate(done));

/// Home with a host that answers when it is told to. Settings was left at a project of its own, which nothing here may take a role from.
async function home(...talks: Row[]) {
  const asked: Asked[] = [];
  let version = 1;
  const rows = () => [row("place/home", "page", { version: 3 }), row("settings", "settings", { version, acts: ["read"] }), ...talks, ...[garden, orchard].map(repository => row("map/" + repository.name, "repository", { repository }))];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: version, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: version, rows: rows() } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, ({ verb, payload }) => new Promise(done => {
      const { scope, workspace } = payload as { scope?: string; workspace?: string };
      // Settings reads for itself without a word about the opening.
      if (verb !== "read" || scope === undefined) return done({ retryable: false, settings: view("repositories/elsewhere", "stranger") });
      asked.push({ at: workspace === undefined ? scope : `${scope} in ${workspace || "none"}`, answer: async reply => { done({ retryable: false, ...reply }); await settle(); } });
    }));
  await store.open({ place: "home" });
  await settle();
  assert.equal(store.read().settings?.selected.id, "repositories/elsewhere");
  const look = () => { const here = rolesHere(store); if (here.at) void store.roles.ask(here.at); return here; };
  return { store, asked, look, names: () => look().roles?.map(({ name, cast }) => cast.model === "Summer" ? name : `${name}:${cast.model}`), draft: () => store.actions.draft("home"),
    answer: (at: string, ...roles: string[]) => asked.findLast(each => each.at === at)!.answer({ settings: view(at, ...roles) }),
    async changed() { version++; await store.open({ place: "home" }); await settle(); } };
}

test("a handoff reads the registered workspace and ignores a different project left open in Settings", async () => {
  const { store } = await home();
  const source = row("task/1", "task", { groups: { role: "writer" } });
  const part = movedTo(store, source, { title: "", brief: "", role: "writer" }, { kind: "project", name: garden.name });
  assert.equal(part.role, "builder");
  assert.equal(groundFor(store, source, part).workspace, "web");
  assert.equal(groundFor(store, source, { ...part, workspace: "lake" }).workspace, "lake");
});

test("the roles are asked for where the press will say the work goes, never where Settings was left", async () => {
  const { store, asked, look, names, answer } = await home(), { actions } = store;
  const at = (edit: () => void) => { asked.length = 0; edit(); look(); return asked.map(each => each.at); };
  assert.deepEqual([names(), look().reading], [undefined, true], "until the answer nothing is said of any role");
  assert.deepEqual(asked.map(each => each.at), ["machine"], "and several parts of the page ask once");
  await answer("machine", "writer");
  assert.deepEqual([names(), look().reading], [["writer"], false]);
  assert.deepEqual(at(() => choose(store, shed)), ["workspaces/shed"]);
  assert.deepEqual(at(() => choose(store, { kind: "none", workspace: "web", room: "launch" })), ["rooms/web/launch in web"]);
  assert.deepEqual(at(() => choose(store, project)), ["repositories/garden in web"]);
  assert.deepEqual(at(() => actions.edit("home", { workspace: "lake" })), ["repositories/garden in lake"], "the workspace the person wrote beside it counts");
  assert.deepEqual(at(() => actions.edit("home", { workspace: "" })), [], "Work gives a request its registration's again, which is read already");
  assert.deepEqual(at(() => actions.edit("home", { direct: true })), ["repositories/garden in none"], "a conversation is told none");
  assert.deepEqual(at(() => choose(store, { kind: "folder", folder: "D:/Club" })), [], "a folder alone goes by the person's own, which are here already");
  assert.deepEqual(at(() => actions.edit("home", { workspace: "club" })), ["workspaces/club"]);
  assert.deepEqual(at(() => choose(store, { kind: "gone", name: "meadow" })), []);
  assert.deepEqual([look().at, look().roles, look().reading], [undefined, undefined, false], "nothing goes out for a project that is registered no more");
});

test("a change of mind never shows the roles of another place, however late an answer comes, and a place looked at before is there at once", async () => {
  const { store, asked, look, names, answer, changed } = await home();
  await (look(), answer("machine", "writer"));
  choose(store, project);
  assert.equal(names(), undefined);
  choose(store, shed);
  look();
  await answer("repositories/garden in web", "writer:Spring", "painter");
  assert.deepEqual([names(), look().reading], [undefined, true], "what the project said belongs to the project");
  await answer("workspaces/shed", "digger");
  assert.deepEqual(names(), ["digger"]);
  choose(store, project);
  assert.deepEqual([names(), look().reading], [["writer:Spring", "painter"], false]);

  asked.length = 0;
  await changed();
  assert.deepEqual([names(), look().reading], [["writer:Spring", "painter"], true], "the last answer stands while it is asked again");
  await changed();
  look();
  const [older, newer] = asked.filter(each => each.at === "repositories/garden in web");
  await newer!.answer({ settings: view("", "painter:Winter") });
  await older!.answer({ settings: view("", "writer") });
  assert.deepEqual([names(), look().reading], [["painter:Winter"], false], "an older answer does not come over a newer one");
});

test("a refused reading says why, keeps what was known and is asked again", async () => {
  const { store, asked, look, names, answer, changed } = await home(), refusal = { words: { key: "views.denied" }, text: "the file is broken" };
  choose(store, project);
  look();
  await asked.at(-1)!.answer({ refusal });
  assert.deepEqual([rolesHere(store).roles, rolesHere(store).refusal?.text, rolesHere(store).reading], [undefined, "the file is broken", false]);
  look();
  await answer("repositories/garden in web", "painter");
  assert.deepEqual([names(), look().refusal], [["painter"], undefined]);
  await changed();
  look();
  await asked.at(-1)!.answer({ refusal });
  assert.deepEqual([rolesHere(store).roles?.length, rolesHere(store).refusal?.text], [1, "the file is broken"]);
});

test("somebody chosen gets a role the place has once it is known, and a role the person picked stays and is told of where the place lacks it", async () => {
  const talk = row("session/1", "session", { at: "2026-05-01T09:00:00Z", groups: { role: "digger" }, evidence: { seq: 1, request: { session: "1", role: "digger", companion: "rook", folder: "", place: { names: [] } } } as unknown as Row["evidence"] });
  const { store, look, answer, draft, changed } = await home(talk), roles = () => [draft().role, ...draft().others?.map(({ role }) => role) ?? []];
  choose(store, project);
  gather(store, ["wren", "rook"]);
  assert.deepEqual(roles(), [undefined, "digger"], "nobody is given a role of the place Settings was left at");
  await answer("repositories/garden in web", "painter", "writer");
  assert.deepEqual([roles(), lacking(store)], [["painter", "painter"], []]);
  assign(store, "rook", "digger");
  choose(store, shed);
  await answer("workspaces/shed", "digger");
  assert.deepEqual([roles(), lacking(store)], [["digger", "digger"], []]);
  choose(store, project);
  assert.deepEqual([roles(), lacking(store)], [["painter", "digger"], ["digger"]]);
  await changed();
  look();
  await answer("repositories/garden in web", "writer");
  assert.deepEqual([roles(), lacking(store)], [["writer", "digger"], ["digger"]], "settings that change take a role from nobody the person gave it to");

  everyone(store);
  address(store, "painter");
  choose(store, shed);
  assert.deepEqual([draft().role, lacking(store)], ["painter", ["painter"]]);
  choose(store, nowhere);
  assert.deepEqual(lacking(store), [], "nothing is missing before the place was read");
  look();
  await answer("machine");
  assert.deepEqual(lacking(store), [], "nor where no role was ever set up: the first start there brings some");
  await changed();
  meet(store, "wren", "digger", "session/1");
  look();
  await answer("machine", "writer");
  assert.deepEqual([draft().role, lacking(store)], ["digger", ["digger"]], "somebody met elsewhere comes as who they were there");
});

test("each role comes with what it is for, its models in their order and the widest place that says something of it", async () => {
  const { store, asked, look } = await home(), files = { person: "settings/machine.json", workspace: "settings/workspaces/web.json", repository: "settings/repositories/garden.json" };
  const says = (role: string, leaf: string, value: string, ...from: string[]) => ({ key: `roles.${role}.${leaf}`, path: ["roles", role, ...leaf.split(".")], effective: { file: from[0], path: `roles.${role}.${leaf}`, value },
    declarations: from.slice(1).map(file => ({ source: { file, path: `roles.${role}.${leaf}`, value: "" }, effect: "overridden" })) });
  const every = { key: "roles.painter.instructions", path: ["roles", "painter", "instructions"], effective: { file: files.person, path: "defaults.instructions", value: "Be kind." }, declarations: [] };
  choose(store, project);
  look();
  await asked.at(-1)!.answer({ settings: { ...view("repositories/garden", "writer:Spring", "painter", "helper"), scopes: Object.entries(files).map(([kind, file]) => ({ kind: kind as ScopeChoice["kind"], canCreate: true, choices: [{ id: "", file, kind, grants: false }] })),
    settings: [says("writer", "description", "Writes for the site.", files.repository, files.person), says("painter", "cast.model", "Summer", files.repository), every] } as unknown as SettingsView });
  assert.deepEqual(look().roles?.map(({ name, duty, cast, from }) => [name, duty, cast.model, from]),
    [["writer", "Writes for the site.", "Spring", "person"], ["painter", undefined, "Summer", "repository"], ["helper", undefined, "Summer", undefined]]);
});
