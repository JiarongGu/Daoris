import { getBridge, useShenoraEvent } from "@shenora/react";
import { ask, heard, module } from "./host.ts";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import type { ChangeMsg, OpenRequest, PressReply, PressRequest, Row, ShutRequest, SnapshotMsg, Text } from "../gen/contract.ts";
import { go } from "./router.ts";
import { Store } from "./store.ts";
import { lang } from "./translate.ts";

const Views = createContext<Store | null>(null);
const More = createContext<() => void>(() => {});
const page = 50;   // how many more of a story's entries one request for earlier ones asks for

/// The page's one line to the Views module: it asks for the place (answered by its snapshot), keeps the rows the module pushes as changes, and asks for the
/// place again when a change skips one. It keeps no judgement; the rows are the units'. A request for earlier entries of a story asks for the place again
/// with a longer tail.
export function ViewsProvider({ place, children }: { place: string; children: ReactNode }) {
  const store = useMemo(() => new Store(), []);
  const asking = useRef(0);
  const early = useRef<ChangeMsg[]>([]);   // changes that arrive before the snapshot they follow is read
  const [shown, setShown] = useState({ place, tail: page });
  const tail = shown.place === place ? shown.tail : page;
  const more = useCallback(() => setShown({ place, tail: tail + page }), [place, tail]);

  const open = useCallback(async () => {
    const mine = ++asking.current;
    let snapshot: SnapshotMsg;
    try { snapshot = await ask<SnapshotMsg, OpenRequest>("OPEN", { place, tail }); }
    catch { if (mine === asking.current && place !== "home") go("home"); return; }   // a place the core does not know: Home
    if (mine !== asking.current) return;
    store.snapshot(snapshot.place, snapshot.seq, snapshot.rows);
    const waiting = early.current.splice(0).sort((a, b) => a.seq - b.seq);
    if (!waiting.every((c) => store.change(c.seq, c.upsert, c.remove))) void open();
  }, [place, tail, store]);

  useEffect(() => {
    getBridge().notifyReady().then(() => open(), () => {});
    return () => { asking.current++; };
  }, [open]);

  useShenoraEvent<ChangeMsg>(module, "CHANGE", (change) => {
    heard();
    if (store.place === "") early.current.push(change);
    else if (!store.change(change.seq, change.upsert, change.remove)) void open();
  });

  return <Views.Provider value={store}><More.Provider value={more}>{children}</More.Provider></Views.Provider>;
}

/// Asks for the earlier entries of the story the place shows.
export function useMore(): () => void {
  return useContext(More);
}

function useStore(): Store {
  return useContext(Views) ?? (() => { throw new Error("no ViewsProvider above"); })();
}

/// A row by id, redrawn when the store holds a newer version of that row alone.
export function useRow(id: string): Row | undefined {
  const store = useStore();
  return useSyncExternalStore((listener) => store.subscribe(id, listener), () => store.row(id));
}

/// The first of the given rows that the test accepts (a card's window in a slot of its line), redrawn when any of them changes.
export function useFind(ids: string[], accepts: (row: Row) => boolean): Row | undefined {
  const store = useStore();
  return useSyncExternalStore(
    (listener) => { const stops = ids.map((id) => store.subscribe(id, listener)); return () => stops.forEach((stop) => stop()); },
    () => { for (const id of ids) { const row = store.row(id); if (row && accepts(row)) return row; } return undefined; });
}

/// The first of the given rows that is of a kind (the card's name, its plan), redrawn when any of them changes.
export function useKind(ids: string[], kind: string): Row | undefined {
  return useFind(ids, (row) => row.kind === kind);
}

export type Press = (row: string, verb: string, version: number, payload?: Record<string, string>) => Promise<PressReply>;

/// The places the sidebar's doors open, in the core's order, each once: the keys that go to a place follow it.
export function useDoors(): string[] {
  const store = useStore();
  const nav = useRow("shell/nav");
  return useMemo(() => [...new Set((nav?.children ?? []).flatMap((id) => store.row(id)?.opens ?? []))], [nav, store]);
}

/// What the palette shows for the words typed: the command rows in the order the core ranked them, and where it found none the words the core says so in.
export type Found = { rows: Row[]; nothing?: Text };

/// The palette's answer for the words typed (`palette/side` is the side panel's own search); nothing until the first answer. It asks again for each change of the
/// words, keeps the last answer meanwhile and takes the answer of the latest ask alone, and tells the core when the palette closes so its rows are pressed no more.
/// The page ranks and matches nothing.
export function usePalette(scope: "palette" | "palette/side", query: string): Found | undefined {
  const [found, setFound] = useState<Found>();
  useEffect(() => {
    let live = true;
    ask<SnapshotMsg, OpenRequest>("OPEN", { place: scope, query, lang }).then((snapshot) => {
      const byId = new Map(snapshot.rows.map((row) => [row.id, row]));
      const root = byId.get(scope);
      if (live) setFound({ rows: (root?.children ?? []).flatMap((id) => byId.get(id) ?? []), nothing: root?.detail });
    }, () => {});
    return () => { live = false; };
  }, [scope, query]);
  useEffect(() => () => { void ask<unknown, ShutRequest>("SHUT", { place: scope }).catch(() => {}); }, [scope]);
  return found;
}

/// A press on a row's act, with the version shown and, for an act that takes the owner's words, its payload; resolves with the row as it now stands or the
/// refusal's words.
export function usePress(): Press {
  return useCallback((row, verb, version, payload) => ask<PressReply, PressRequest>("PRESS", { row, verb, version, payload }), []);
}
