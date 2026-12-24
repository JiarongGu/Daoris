import { eventBus, getBridge } from "@shenora/react";
import type { ContextReply, ContextRequest, OpenReply, OpenRequest, PressReply, PressRequest, WindowChange, WindowStatus } from "../gen/views.ts";
import { Store } from "./store.ts";
import { waitsForHost } from "./press.ts";
import { setLanguage } from "./translate.ts";
import { draftKeeper } from "./drafts.ts";
import { calling } from "./calling.ts";
import { remember } from "./desk.ts";
import { keepLately } from "./lately.ts";
import { keepLook } from "./look.ts";

// Unsent words, how the columns were left and where each place was read to stay on this computer. A page that may not keep anything still works, for as long as it is open.
function keeper() {
  try {
    remember(window.localStorage);
    return draftKeeper(window.localStorage);
  } catch { return undefined; }
}

export async function connect() {
  const bridge = getBridge();
  await bridge.notifyReady();
  const store = new Store(
    payload => bridge.invoke<OpenReply, OpenRequest>("VIEWS", "OPEN", { payload }),
    requestAnimationFrame,
    session => bridge.invoke<ContextReply, ContextRequest>("VIEWS", "CONTEXT", { payload: { session } }),
    payload => bridge.invoke<PressReply, PressRequest>("VIEWS", "PRESS", {
      payload,
      // The host owns the dialog and run settlement waits, including a
      // Resume queued behind Stop. Detach still ends the call.
      timeoutMs: waitsForHost(payload.verb, payload.row) ? Infinity : undefined,
    }),
    general => {
      setLanguage(general.language);
      document.documentElement.dataset.theme = general.theme;
      document.documentElement.dataset.layout = general.layout;
    },
    keeper(),
  );
  try {
    keepLook(store, window.localStorage);
    keepLately(store, window.localStorage);
  } catch { /* as with the drafts */ }
  eventBus.subscribe<WindowChange>("VIEWS", "CHANGE", event => { if (event.payload) store.receive(event.payload); });
  eventBus.subscribe<WindowStatus>("VIEWS", "STATUS", event => { if (event.payload) store.status(event.payload); });
  // A desktop that cannot call, or a window that is closing, leaves the list as it was. Nothing waits for this.
  store.hear(calling(call => { bridge.invoke("VIEWS", "CALL", { payload: call ?? null }).catch(() => {}); }));
  eventBus.subscribe<{ place: string }>("VIEWS", "VISIT", event => { if (event.payload) store.bring(event.payload.place); });
  void store.resume();
  return store;
}
