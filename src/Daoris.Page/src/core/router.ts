import { useSyncExternalStore } from "react";

/// The place the address names (`#home`); Home where it names none. Each place has one address, so Back returns to it.
export const places = ["home"] as const;
export type Place = (typeof places)[number];

function current(): Place {
  const named = location.hash.replace(/^#\/?/, "");
  return (places as readonly string[]).includes(named) ? (named as Place) : "home";
}

function subscribe(listener: () => void): () => void {
  addEventListener("hashchange", listener);
  return () => removeEventListener("hashchange", listener);
}

export function usePlace(): Place {
  return useSyncExternalStore(subscribe, current);
}
