// What the host has said, as the page shows it. The host's own words are kept as they came: nothing here is said a second way.
import { useSyncExternalStore } from "react";
import type { Actions, Bridge, HostState, Notices, Params, Result } from "../../../bridge.ts";
import type { Beside, Item } from "@daoris/refs/orca";
import type { Coming } from "./files.ts";

declare global { interface Window { daoris: Bridge } }
export const bridge = window.daoris;

export type Cast = Omit<Result<"cast.list">, "rooms">;
export type Room = Result<"cast.list">["rooms"][number];
export type Seat = Room["seats"][number];
export type Line = NonNullable<Room["last"]>;
export type Talk = Result<"room.read">;
export type Exchange = Talk["asked"][number];
export type Waiting = Notices["person.waiting"]["waiting"][number];
export type Maker = Result<"makers.list">[number];
export type MakerAccounts = Result<"accounts.list">[number];
export type Account = MakerAccounts["accounts"][number];
/** What the person chose for somebody in one conversation. */
export type Choice = NonNullable<Seat["choice"]>;
export type Run = Result<"agentSession.options">;
export type Model = Result<"agentSession.modelCatalog">["models"][number];

export interface State {
  host: HostState;
  /** Undefined until the host has told it. */
  cast?: Cast;
  rooms: readonly Room[];
  makers: readonly Maker[];
  accounts: readonly MakerAccounts[];
  waiting: readonly Waiting[];
  /** The rooms that were opened, and the rows of the conversations in them. */
  talks: Readonly<Record<number, Talk>>;
  sessions: Readonly<Record<string, readonly Item[]>>;
  /** What each of those has going beside its turn, and what it runs on. */
  besides: Readonly<Record<string, Beside | null>>;
  runs: Readonly<Record<string, Run>>;
  /** The models of each maker that was asked for them. */
  models: Readonly<Record<string, readonly Model[]>>;
  /** The files on their way into a draft. */
  coming: Readonly<Record<string, readonly Coming[]>>;
  /** How far each one at work has got, by seat. */
  writing: Readonly<Record<number, string>>;
}

let state: State = { host: { phase: "starting" }, rooms: [], makers: [], accounts: [], waiting: [], talks: {}, sessions: {}, besides: {}, runs: {}, models: {}, coming: {}, writing: {} };
const readers = new Set<() => void>();
/** An agent that writes is told of many times a second. The page is drawn once for all that came meanwhile, so that something else gets its turn too. */
const soon = 16;
let due = false;
function set(change: Partial<State>) {
  state = { ...state, ...change };
  if (due) return;
  due = true;
  setTimeout(() => { due = false; for (const read of readers) read(); }, soon);
}
export const put = (change: Pick<Partial<State>, "coming">) => set(change);
const follow = (read: () => void) => { readers.add(read); return () => { readers.delete(read); }; };

export const now = () => state;
/** `read` has to give the same thing back as long as nothing it reads has changed. */
export const useStore = <T>(read: (state: State) => T): T => useSyncExternalStore(follow, () => read(state));

export const call = <Name extends keyof Actions>(name: Name, ...params: Params<Name>): Promise<Result<Name>> => bridge.host.call(name, ...params);

/** Reads the people, roles, projects and rooms again, after one of them was changed. */
export async function readCast() {
  const { rooms, ...cast } = await call("cast.list");
  set({ cast, rooms });
}

const asking = new Set<string>();
/** Asks a maker for its models, which can start its program and take a while. What is known already is there meanwhile. */
export function readModels(agent: string) {
  if (asking.has(agent) || state.models[agent]?.length) return;
  asking.add(agent);
  void call("agentSession.modelCatalog", { agent }).then(({ models }) => set({ models: { ...state.models, [agent]: models } }), () => {}).finally(() => asking.delete(agent));
}

/** How each conversation stood when it was last asked what it runs on. */
const stood = new Map<string, string>();
function readRun({ session: sessionId, since, choice }: Seat) {
  const stands = JSON.stringify([since, choice]);
  if (!sessionId || stood.get(sessionId) === stands) return;
  stood.set(sessionId, stands);
  void call("agentSession.options", { sessionId }).then(run => set({ runs: { ...state.runs, [sessionId]: run } }), () => stood.delete(sessionId));
}

/** The room on screen. Its conversations are followed as long as it is. */
let shown: number | undefined;
const followed = new Set<string>();

async function readTalk(room: number) {
  const { seats, said, asked } = await call("room.read", { room }), before = state.talks[room];
  // What was said stays the same object, so what is drawn of it is not drawn again.
  const lines = new Map(before?.said.map(line => [line.seq, line])), questions = new Map(before?.asked.map(one => [one.seq, one]));
  const talk: Talk = { seats, said: said.map(line => lines.get(line.seq) ?? line), asked: asked.map(one => { const was = questions.get(one.seq); return was && was.until === one.until ? was : one; }) };
  set({ talks: { ...state.talks, [room]: talk } });
  if (shown !== room) return;
  seats.forEach(readRun);
  const wanted = new Set(seats.flatMap(({ session }) => session ?? []));
  for (const sessionId of followed) if (!wanted.has(sessionId)) { followed.delete(sessionId); void call("agentSession.unsubscribe", { sessionId }); }
  for (const sessionId of wanted) if (!followed.has(sessionId)) {
    followed.add(sessionId);
    call("agentSession.subscribe", { sessionId }).catch(() => followed.delete(sessionId));
  }
}

export function showRoom(room: number | undefined) {
  shown = room;
  if (room !== undefined) void readTalk(room);
}

const order = (one: Item, other: Item) => one.sequence - other.sequence || (one.sequenceIndex ?? 0) - (other.sequenceIndex ?? 0);
function rowsAfter({ sessionId, event }: Notices["agentSession.event"]): readonly Item[] | undefined {
  if ("page" in event) return event.page.items.toSorted(order);
  if (!("batch" in event)) return undefined;
  const { items, removedItemIds } = event.batch, rows = new Map(state.sessions[sessionId]?.map(row => [row.itemId, row]));
  for (const id of removedItemIds) rows.delete(id);
  for (const item of items) rows.set(item.itemId, item);
  return [...rows.values()].sort(order);
}

const hears: { [Name in keyof Notices]?: (params: Notices[Name]) => void } = {
  "agentSession.event"(params) {
    const { sessionId, event } = params, rows = rowsAfter(params), beside = "backgroundTasks" in event ? event.backgroundTasks : undefined;
    set({ ...rows && { sessions: { ...state.sessions, [sessionId]: rows } }, ...beside !== undefined && { besides: { ...state.besides, [sessionId]: beside } } });
  },
  "accounts.event": ({ makers }) => set({ accounts: makers }),
  "person.waiting": ({ waiting }) => set({ waiting }),
  "room.writing": ({ seat, text }) => set({ writing: { ...state.writing, [seat]: text } }),
  "room.changed"(room) {
    const { [room.id]: talk } = state.talks, there = state.rooms.some(({ id }) => id === room.id);
    const writing = { ...state.writing };
    for (const { id, since } of room.seats) if (since === undefined) delete writing[id];
    set({ writing, rooms: there ? state.rooms.map(one => one.id === room.id ? room : one) : [...state.rooms, room] });
    if (talk && shown === room.id) void readTalk(room.id);
  },
};

type Heard = <Name extends keyof Notices>(name: Name, params: Notices[Name]) => void;
const others = new Set<Heard>();
/** Told of everything the host says, for what is done about it once and not shown. */
export const onNotice = (hear: Heard) => { others.add(hear); return () => { others.delete(hear); }; };

async function begin() {
  followed.clear();
  stood.clear();
  const [, makers, accounts, { waiting }] = await Promise.all([readCast(), call("makers.list"), call("accounts.subscribe"), call("person.waiting")]);
  set({ makers, accounts, waiting });
  showRoom(shown);
}

function stands(host: HostState) {
  set({ host });
  if (host.phase === "ready") void begin();
}

bridge.host.onNotice((name, params) => {
  (hears[name] as ((given: typeof params) => void) | undefined)?.(params);
  for (const hear of others) hear(name, params);
});
bridge.host.onState(stands);
void bridge.host.state().then(stands);
