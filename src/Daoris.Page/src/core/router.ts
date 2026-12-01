import { useSyncExternalStore } from "react";

/// The place the address names (`#home`, `#asks`, `#session/` and the line's id), so Back returns to it; Home where it names none. Which places there are is the core's to say:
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

/// Goes to a place by name.
export function go(place: string): void {
  location.hash = addressOf(place);
}
