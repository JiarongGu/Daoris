import { useState } from "react";
import { stopped } from "../core/clock.ts";
import type { Visit } from "../core/navigation.ts";
import type { Store } from "../core/store.ts";
import { part } from "../core/view.ts";
import { Standby } from "../organisms/standby.tsx";
import { Place, type Kept } from "../assistant/room.tsx";
import { Speaking } from "../assistant/speaking.tsx";
import { Shell } from "../templates/shell.tsx";
import { Home } from "./home.tsx";
import { Settings } from "./settings.tsx";

const Shown = part(function Shown({ store, visit, leave, kept }: { store: Store; visit: Visit; leave: () => void; kept: Kept }) {
  const { place, rows, status } = store.read();
  const row = rows.get(place);
  return place === "home" || !place && !!status?.asks.length ? <Home store={store} visit={visit} />
    : place === "settings" ? <Settings store={store} visit={visit} leave={leave} />
    : row?.task || row?.kind === "session" ? <Place store={store} id={place} kept={kept} visit={visit} />
    : <Standby store={store} visit={visit} />;
});

/// One window over one record. The page changes with the place; the list, the strip and what stands beside the page do not. A conversation that was read when the
/// last window closed is at the same line.
export function Window({ store }: { store: Store }) {
  const [kept] = useState<Kept>(() => ({ views: new Map(), places: new Map(store.visited.flatMap(place => {
    const left = store.left(place);
    return left ? [[place, { ...left, folds: { ...left.folds }, end: false }]] : [];
  })) }));
  return <Speaking store={store} now={stopped()}><Shell store={store}>{(visit, leave) => <Shown store={store} visit={visit} leave={leave} kept={kept} />}</Shell></Speaking>;
}
