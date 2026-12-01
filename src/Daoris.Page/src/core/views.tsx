import { getBridge, useShenoraEvent } from "@shenora/react";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useSyncExternalStore, type ReactNode } from "react";
import type { ChangeMsg, OpenRequest, PressReply, PressRequest, Row, SnapshotMsg } from "../gen/contract.ts";
import { Store } from "./store.ts";

const module = "VIEWS";
const Views = createContext<Store | null>(null);

/// The page's one line to the Views module: it asks for the place (answered by its snapshot), keeps the rows the module pushes as changes, and asks for the
/// place again when a change skips one. It keeps no judgement; the rows are the units'.
export function ViewsProvider({ place, children }: { place: string; children: ReactNode }) {
  const store = useMemo(() => new Store(), []);
  const asking = useRef(0);
  const early = useRef<ChangeMsg[]>([]);   // changes that arrive before the snapshot they follow is read

  const open = useCallback(async () => {
    const mine = ++asking.current;
    const snapshot = await getBridge().invoke<SnapshotMsg, OpenRequest>(module, "OPEN", { payload: { place } });
    if (mine !== asking.current) return;
    store.snapshot(snapshot.place, snapshot.seq, snapshot.rows);
    const waiting = early.current.splice(0).sort((a, b) => a.seq - b.seq);
    if (!waiting.every((c) => store.change(c.seq, c.upsert, c.remove))) void open();
  }, [place, store]);

  useEffect(() => {
    getBridge().notifyReady().then(() => open(), () => {});
    return () => { asking.current++; };
  }, [open]);

  useShenoraEvent<ChangeMsg>(module, "CHANGE", (change) => {
    if (store.place === "") early.current.push(change);
    else if (!store.change(change.seq, change.upsert, change.remove)) void open();
  });

  return <Views.Provider value={store}>{children}</Views.Provider>;
}

function useStore(): Store {
  return useContext(Views) ?? (() => { throw new Error("no ViewsProvider above"); })();
}

/// A row by id, redrawn when the store holds a newer version of that row alone.
export function useRow(id: string): Row | undefined {
  const store = useStore();
  return useSyncExternalStore((listener) => store.subscribe(id, listener), () => store.row(id));
}

export type Press = (row: string, verb: string, version: number) => Promise<PressReply>;

/// A press on a row's act, with the version shown; resolves with the row as it now stands or the refusal's words.
export function usePress(): Press {
  return useCallback((row, verb, version) => getBridge().invoke<PressReply, PressRequest>(module, "PRESS", { payload: { row, verb, version } }), []);
}
