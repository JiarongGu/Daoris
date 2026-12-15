import { eventBus, getBridge } from "@shenora/react";
import type { ContextReply, ContextRequest, OpenReply, OpenRequest, PressReply, PressRequest, WindowChange, WindowStatus } from "../gen/views.ts";
import { Store } from "./store.ts";

export async function connect() {
  const bridge = getBridge();
  await bridge.notifyReady();
  const store = new Store(
    payload => bridge.invoke<OpenReply, OpenRequest>("VIEWS", "OPEN", { payload }),
    requestAnimationFrame,
    session => bridge.invoke<ContextReply, ContextRequest>("VIEWS", "CONTEXT", { payload: { session } }),
    payload => bridge.invoke<PressReply, PressRequest>("VIEWS", "PRESS", {
      payload,
      // Match Shenora's file dialogs. The host still ends the wait on quit
      // or restart, and starts the Hal deadline only after a choice.
      timeoutMs: payload.row === "home" && payload.verb === "folder" ? Infinity : undefined,
    }),
  );
  eventBus.subscribe<WindowChange>("VIEWS", "CHANGE", event => { if (event.payload) store.receive(event.payload); });
  eventBus.subscribe<WindowStatus>("VIEWS", "STATUS", event => { if (event.payload) store.status(event.payload); });
  void store.open({ place: "home" });
  return store;
}
