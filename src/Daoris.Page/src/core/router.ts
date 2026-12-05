import { useSyncExternalStore } from "react";
import { showAssistant } from "./rail.ts";

/// The place the address names (`#home`, `#settings`, `#session/` and the line's id), so Back returns to it; Home where it names none. Which places there are is the core's to say:
/// the shell row lists the activities, a row says what it opens, and a name the core does not know is answered by going Home (`views.tsx`).
function current(): string {
  const named = location.hash.replace(/^#\/?/, "");
  return named === "" ? "home" : named;
}

function subscribe(listener: () => void): () => void {
  addEventListener("hashchange", listener);
  return () => removeEventListener("hashchange", listener);
}

/// The place the address names.
export function usePlace(): string {
  return useSyncExternalStore(subscribe, current);
}

/// The address of a place, from the name a row says it opens.
export function addressOf(opens: string): string {
  return `#${opens}`;
}

/// Goes to a place by name; what a row opens may also be the assistant in the rail (`rail/assistant`, the palette's *Ask*), which opens the rail on her instead.
export function go(place: string): void {
  if (place === "rail/assistant") showAssistant();
  else location.hash = addressOf(place);
}

/// The window's history as the browser's navigation knows it (Back and Forward through the places visited; absent where the browser has no navigation API).
type Entries = { canGoBack: boolean; canGoForward: boolean; addEventListener(type: "currententrychange", listener: () => void): void; removeEventListener(type: "currententrychange", listener: () => void): void };
const entries = (globalThis as { navigation?: Entries }).navigation;

function subscribeEntries(listener: () => void): () => void {
  entries?.addEventListener("currententrychange", listener);
  return () => entries?.removeEventListener("currententrychange", listener);
}

const reach = (): string => `${entries?.canGoBack === true ? "back" : ""}|${entries?.canGoForward === true ? "forward" : ""}`;

/// Whether there is a place to go back to, and one to go forward to.
export function useHistory(): { back: boolean; forward: boolean } {
  const [back, forward] = useSyncExternalStore(subscribeEntries, reach).split("|");
  return { back: back !== "", forward: forward !== "" };
}

export const goBack = (): void => history.back();
export const goForward = (): void => history.forward();
