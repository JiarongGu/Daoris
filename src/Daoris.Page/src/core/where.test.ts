import { test } from "node:test";
import assert from "node:assert/strict";
import type { PressReply, PressRequest, Row } from "../gen/views.ts";
import { row } from "../gallery/row.ts";
import { draftOf, open } from "./branches.ts";
import { address, choose, everyone, folders, hand, holderAt, openRoom, siteAt, sites, take } from "./opening.ts";
import { Store } from "./store.ts";
import { homeOf, isPath, sameFolder, siteOf } from "./where.ts";

const garden = { name: "garden", folder: "D:/Work/garden", line: "trunk", workspace: "web" };
const orchard = { name: "orchard", folder: "D:/Work/orchard", line: "main" };
const session = (id: string, folder: string, more: Partial<Row> = {}, request: object = {}): Row => row("session/" + id, "session", { groups: { repository: folder, role: "writer" }, ...more,
  evidence: { seq: 1, request: { session: id, role: "writer", folder, place: { names: [] }, ...request } as unknown as Row["evidence"]["request"] } });

// A store on Home with two projects, the conversations given, and every press it sent.
async function home(...talks: Row[]) {
  const sent: PressRequest[] = [], rows = [row("place/home", "page", { version: 3 }), row("sessions", "sessions", { children: talks.map(({ id }) => id) }), ...talks,
    ...[garden, orchard].map(repository => row("map/" + repository.name, "repository", { repository }))];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async (request): Promise<PressReply> => {
      if (["open", "start", "branch"].includes(request.verb)) sent.push(JSON.parse(JSON.stringify(request)));
      return { retryable: false };
    });
  await store.open({ place: "home" });
  return { store, sent, rows: store.read().rows };
}

test("a folder is a project only where one is registered, however it is spelled", () => {
  const at = (folder: string) => siteOf([garden, orchard], { text: "", folder }).kind;
  assert.deepEqual(["d:\\work\\garden\\", "D:/Work/garden/docs", "D:/Other/garden", "", " "].map(at), ["project", "folder", "folder", "none", "none"]);
  assert.deepEqual([sameFolder("/work/A", "/work/a"), sameFolder("/work/a/", "/work/a"), sameFolder("/", "/")], [false, true, true]);
  assert.deepEqual(["D:\\work", "/work", "\\\\server\\share", "work/garden", "garden", "D:"].map(isPath), [true, true, true, false, false, false]);
});

test("asking for a check once does not turn the next greeting into another task", async () => {
  const { store } = await home();
  store.actions.edit("home", { text: "Check the notice", role: "writer", companion: "wren", workspace: "club" });
  await hand(store, 3, false);
  const { direct, companion, workspace } = store.actions.draft("home");
  assert.deepEqual([direct, companion, workspace], [true, "wren", "club"]);
});

test("each place that is chosen leaves nothing of the last one, and only a folder of its own is sent as one", async () => {
  const { store, sent } = await home(), { actions } = store;
  actions.edit("home", { text: "Plan the beds", room: "hall" });
  choose(store, { kind: "project", repo: garden });
  await hand(store, 3, false);
  actions.edit("home", { text: "Sort the names" });
  choose(store, { kind: "folder", folder: "D:/Club" });
  await hand(store, 3, false);
  actions.edit("home", { text: "Say it kindly", direct: true, role: "writer" });
  await hand(store, 3, true);
  actions.edit("home", { text: "Say it again" });
  choose(store, { kind: "none" });
  await hand(store, 3, true);
  const where = sent.map(({ verb, payload }) => {
    const { repository, folder, workspace, branch, room } = payload as Record<string, string>;
    return [verb, repository, folder, workspace, branch, room];
  });
  assert.deepEqual(where, [["open", "garden", undefined, "web", undefined, undefined], ["open", undefined, "D:/Club", undefined, undefined, undefined],
    ["start", undefined, "D:/Club", undefined, undefined, undefined], ["start", undefined, "", undefined, undefined, undefined]]);
});

test("a project that moved is worked on where it is now, and one that is gone holds the words back", async () => {
  const { store, sent } = await home(), { actions } = store;
  actions.edit("home", { text: "Water the beds", direct: true, role: "writer", repository: "garden", folder: "D:/Old/garden", branch: "old" });
  await hand(store, 3, true);
  assert.deepEqual([sent[0]!.payload].map(payload => { const { folder, branch } = payload as Record<string, string>; return [folder, branch]; }), [["D:/Work/garden", "trunk"]]);
  actions.edit("home", { text: "Water them again", repository: "meadow", folder: "D:/Work/garden" });
  await hand(store, 3, true);
  assert.deepEqual([siteAt(store), sent.length, actions.draft("home").text], [{ kind: "gone", name: "meadow" }, 1, "Water them again"]);
});

test("a place that was only guessed for one agent does not go to the team", async () => {
  const { store } = await home(session("1", "D:/Club"));
  address(store, "writer");
  assert.deepEqual(siteAt(store), { kind: "folder", folder: "D:/Club" });
  everyone(store);
  assert.equal(siteAt(store).kind, "none");
  choose(store, { kind: "project", repo: orchard });
  address(store, "writer");
  everyone(store);
  assert.equal(siteAt(store).kind, "project");
});

test("a choice already made stays: the project's room when the project is taken again, a guess once it is confirmed, and what was named beside no folder", async () => {
  const { store } = await home(session("1", "D:/Club")), { actions } = store, project = { kind: "project", repo: garden } as const;
  openRoom(store, project, "rain");
  assert.deepEqual(holderAt(store), project);
  take(store, project);
  assert.deepEqual(siteAt(store), { kind: "none", workspace: "web", room: "rain" }, "the project was chosen already");
  take(store, { kind: "project", repo: orchard });
  assert.deepEqual(siteAt(store), { kind: "project", repo: orchard });
  actions.edit("home", { folder: undefined, repository: undefined, workspace: undefined, branch: undefined });
  address(store, "writer");
  take(store, { kind: "folder", folder: "d:/club/" });
  everyone(store);
  assert.deepEqual(siteAt(store), { kind: "folder", folder: "D:/Club" }, "the person took what was guessed");
  for (const named of [{ workspace: "club" }, { room: "hall" }]) {
    actions.edit("home", { folder: undefined, workspace: undefined, room: undefined, guessed: undefined, ...named });
    address(store, "writer");
    assert.deepEqual(siteAt(store), { kind: "none", ...named }, "nothing is guessed over a place that was named");
  }
  actions.edit("home", { folder: "D:/Club", room: "hall" });
  assert.deepEqual(holderAt(store), { kind: "folder", folder: "D:/Club" }, "a room with a folder still shows the folder");
  actions.edit("home", { folder: "D:/Work/garden" });
  assert.deepEqual(holderAt(store), project);
});

test("the folders offered are the person's own, once each, and never a task's copy or a conversation's empty folder", async () => {
  const { store, rows } = await home(session("1", "D:/Club"), session("2", "/daoris/conversations/2", { groups: { role: "writer" } }), session("3", "/daoris/copies/c3", {}, { lease: "c3" }),
    session("4", "d:/club/"), session("5", "D:/Work/garden"), session("6", "D:/Letters", {}, { lease: "c6" }));
  assert.deepEqual(folders(rows), ["D:/Club", "D:/Work/garden", "D:/Letters"]);
  assert.deepEqual(sites(store).map(site => site.kind === "project" ? site.repo.name : site.kind === "folder" ? site.folder : site.kind), ["none", "garden", "orchard", "D:/Club", "D:/Letters"]);
});

test("work belongs to the place its own row names, not to a project of the same name, and beginning there leads back to it", async () => {
  const { store, rows } = await home();
  const at = (entry: Row) => { choose(store, homeOf([garden, orchard], rows, entry)); return siteAt(store); }, task = (groups: object) => row("task/3", "task", { groups: groups as Row["groups"] });
  assert.deepEqual(at(session("1", "D:/Other/garden")), { kind: "folder", folder: "D:/Other/garden" });
  assert.deepEqual(at(session("2", "D:/Work/garden")), { kind: "project", repo: garden });
  assert.deepEqual(at(task({ repository: "orchard" })), { kind: "project", repo: orchard });
  assert.deepEqual(at(task({ workspace: "garden" })), { kind: "none", workspace: "garden" }, "a workspace names no folder, and the last place does not stay");
  assert.deepEqual(at(task({})), { kind: "none" });
});

test("a new direction in another folder leaves the first conversation's project behind", async () => {
  const talk = session("7", "D:/Work/garden", { groups: { repository: "garden", role: "writer" } }, { place: { names: [], repository: "garden", workspace: "web" } });
  const { store, sent } = await home(talk), { actions } = store;
  const from = { entry: 2 };
  for (const folder of [undefined, "D:/Work/orchard", "D:/Club"]) {
    actions.edit(draftOf(talk.id), { from, text: "Another way", folder });
    await open(store, talk);
  }
  assert.deepEqual(sent.map(({ payload }) => { const { repository, workspace, folder } = payload as Record<string, string>; return [repository, workspace, folder]; }),
    [["garden", "web", "D:/Work/garden"], ["orchard", undefined, "D:/Work/orchard"], [undefined, undefined, "D:/Club"]]);
});
