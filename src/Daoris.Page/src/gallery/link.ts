// The studio's address, which is the link a person shares, and what the studio and the window inside it say to each other.
import { chapters } from "./frames.ts";

/// What the studio shows. A width of 0 fills the room there is.
export type View = { state: string; width: number; lang: "zh-Hans" | "en"; theme: "light" | "dark" };

/// The widths worth a button: roomy, the least at which the wide layout holds with the inspection pane closed, and the least the window takes.
export const widths = [0, 1280, 1024, 640];

export function readView(search: string, dark = false): View {
  const query = new URLSearchParams(search), width = Number(query.get("width")), theme = query.get("theme");
  return {
    state: query.get("view") || chapters[0]!,
    width: Number.isInteger(width) && width >= 320 && width <= 3840 ? width : 0,
    lang: query.get("lang") === "en" ? "en" : "zh-Hans",
    theme: theme === "light" || theme === "dark" ? theme : dark ? "dark" : "light",
  };
}

export function viewAddress({ state, width, lang, theme }: View): string {
  const query = new URLSearchParams({ view: state });
  if (width) query.set("width", String(width));
  query.set("lang", lang);
  query.set("theme", theme);
  return "?" + query;
}

/// How a window of this width stands in the room there is, its hairline edge included: as it is, or smaller when the room is narrower, and always as tall
/// as the room.
export function fit(width: number, room: { width: number; height: number }) {
  const outer = width ? width + 2 : room.width, scale = Math.min(1, room.width / outer || 1);
  return { width: outer, height: Math.round(room.height / scale), scale };
}

/// The studio to its window. `turn` numbers each state asked for, so an answer about an earlier one is known for what it is.
// The downloadable gallery runs from disk, where the two frames have opaque origins.
export const galleryOrigin = () => location.protocol === "file:" ? "*" : location.origin;

export type Ask =
  | { gallery: "draw"; turn: number; id: string; theme: string; lang: string }
  | { gallery: "look"; theme: string; lang: string }
  | { gallery: "next" };

/// The window to its studio: it is listening, it has drawn a state (`missed` when the part it should have scrolled to is not there), the story in it moved
/// on, or it could not draw.
export type Answer =
  | { gallery: "here" }
  | { gallery: "drawn"; turn: number; missed?: string }
  | { gallery: "moved"; turn: number; id: string }
  | { gallery: "failed"; turn: number; why: string };
