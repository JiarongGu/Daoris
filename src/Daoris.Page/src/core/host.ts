import { eventBus, getBridge } from "@shenora/react";
import type { ContextReply, ContextRequest, OpenReply, OpenRequest, PressReply, PressRequest, WindowChange, WindowStatus } from "../gen/views.ts";
import { Store } from "./store.ts";
import { waitsForHost } from "./press.ts";
import { setLanguage } from "./translate.ts";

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
      timeoutMs: waitsForHost(payload.verb) ? Infinity : undefined,
    }),
    general => {
      setLanguage(general.language);
      document.documentElement.dataset.theme = general.theme;
      document.documentElement.dataset.layout = general.layout;
    },
  );
  eventBus.subscribe<WindowChange>("VIEWS", "CHANGE", event => { if (event.payload) store.receive(event.payload); });
  eventBus.subscribe<WindowStatus>("VIEWS", "STATUS", event => { if (event.payload) store.status(event.payload); });
  void store.open({ place: "workspace" });
  return store;
}
