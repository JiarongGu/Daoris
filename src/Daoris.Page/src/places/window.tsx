import { useSyncExternalStore } from "react";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { Paragraph } from "../atoms/text.tsx";
import { Shell } from "../templates/shell.tsx";
import { Home } from "./home.tsx";
import { Session } from "./session.tsx";

export function Window({ store }: { store: Store }) {
  const screen = useSyncExternalStore(store.subscribe, store.read, store.read);
  useSyncExternalStore(store.actions.subscribe, store.actions.read, store.actions.read);
  const { place, rows, status } = screen;
  const home = rows.get("place/home");
  const latest = home?.children[0];
  const session = rows.get(place);
  return (
    <Shell screen={screen} store={store}>
      {place === "home" || !place && (status?.asks.length || status?.receipts?.length)
        ? <Home page={home} latest={latest ? rows.get(latest) : undefined} store={store}
            visit={place => void store.open({ place })} />
        : session ? <Session key={place} session={session} rows={rows} store={store} />
        : !screen.refusal && <Paragraph tone="soft">{ui("views.replaying")}</Paragraph>}
    </Shell>
  );
}
