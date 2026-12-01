import { useSyncExternalStore } from "react";

/// The places the rail lists, each with one address (`#home`, `#sessions`, ...), so Back returns to it. A line's panel is `#session/` and the line's id, which the
/// rail shows as Sessions.
export const places = ["home", "sessions", "asks", "company"] as const;
export type RailPlace = (typeof places)[number];

const panel = "session/";

function current(): string {
  const named = location.hash.replace(/^#\/?/, "");
  if (named.startsWith(panel) && named.length > panel.length) return named;
  return (places as readonly string[]).includes(named) ? named : "home";
}

function subscribe(listener: () => void): () => void {
  addEventListener("hashchange", listener);
  return () => removeEventListener("hashchange", listener);
}

/// The place the address names; Home where it names none.
export function usePlace(): string {
  return useSyncExternalStore(subscribe, current);
}

/// The rail place a place belongs to.
export function railOf(place: string): RailPlace {
  return place.startsWith(panel) ? "sessions" : (places as readonly string[]).includes(place) ? (place as RailPlace) : "home";
}

/// The address of a line's panel, from the line row's id.
export function panelOf(lineId: string): string {
  return `#${panel}${lineId.replace(/^line\//, "")}`;
}
