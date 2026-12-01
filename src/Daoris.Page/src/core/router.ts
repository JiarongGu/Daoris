import { useSyncExternalStore } from "react";

/// The places the activity bar lists, each with one address (`#home`, `#asks`, ...), so Back returns to it. A line's transcript is `#session/` and the line's id;
/// it belongs to Home, whose side panel lists the conversations.
export const places = ["home", "asks", "studio"] as const;
export type Activity = (typeof places)[number];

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

/// The activity a place belongs to.
export function activityOf(place: string): Activity {
  return (places as readonly string[]).includes(place) ? (place as Activity) : "home";
}

const lineOf = (lineId: string) => lineId.replace(/^line\//, "");

/// The address of a line's transcript, from the line row's id.
export function panelOf(lineId: string): string {
  return `#${panel}${lineOf(lineId)}`;
}

/// The address of an activity, from its row's id (`activity/home`).
export function addressOf(activityId: string): string {
  return `#${activityId.replace(/^activity\//, "")}`;
}

/// Whether the place shown is the transcript of that line.
export function isPanelOf(place: string, lineId: string): boolean {
  return place === `${panel}${lineOf(lineId)}`;
}

/// The id of the line a transcript place shows.
export function lineIdOf(place: string): string {
  return `line/${place.slice(panel.length)}`;
}
