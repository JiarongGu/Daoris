import "./icon.css";

// One hand for the whole window: a 16-unit field, one stroke, round ends, no fill. A glyph names what it shows, not where it is used.
const glyphs = {
  home: "M2.5 7.5 8 3l5.5 4.5V13H10V9.5H6V13H2.5z",
  back: "M14 8H2.5M8 2.5 2.5 8 8 13.5",
  forward: "M2 8h11.5M8 2.5 13.5 8 8 13.5",
  chevron: "m6 4 4 4-4 4",
  down: "m4 6 4 4 4-4",
  up: "m4 10 4-4 4 4",
  side: "M2.5 3.5h11v9h-11zM6 3.5v9",
  extension: "M6 2.5v3M10 2.5v3M4 5.5h8v3a4 4 0 0 1-8 0zM8 12.5v1.5",
  search: "M11 6.5a4.5 4.5 0 1 1-9 0 4.5 4.5 0 1 1 9 0ZM10 10l4 4",
  more: "M3 8h.3M8 8h.3M13 8h.3",
  plus: "M8 3v10M3 8h10",
  settings: "M2 4.5h2m3 0h7M2 11.5h7m3 0h2M7 4.5a1.5 1.5 0 1 1-3 0 1.5 1.5 0 1 1 3 0Zm5 7a1.5 1.5 0 1 1-3 0 1.5 1.5 0 1 1 3 0Z",
  check: "m3 8.5 3.5 3.5L13 4.5",
  alert: "M8 2.5 14.5 13.5H1.5zM8 6.5v3.5M8 12h.01",
  info: "M14 8A6 6 0 1 1 2 8a6 6 0 1 1 12 0ZM8 7.5V11M8 5h.01",
  clock: "M14 8A6 6 0 1 1 2 8a6 6 0 1 1 12 0ZM8 4.5V8l2.5 1.5",
  close: "m4 4 8 8M12 4l-8 8",
  save: "M8 2.5v7.5M4.5 7 8 10.5 11.5 7M2.5 13.5h11",
  source: "M6 3 2.5 6.5 6 10M2.5 6.5h7a4 4 0 0 1 4 4v2.5",
  change: "M8 2.5v6M5 5.5h6M5 12.5h6",
  answer: "M2.5 3h11v8H7l-3.5 2.5V11h-1z",
  run: "m3 4.5 3.5 3.5L3 11.5M8.5 11.5H13",
  web: "M14 8A6 6 0 1 1 2 8a6 6 0 1 1 12 0ZM2 8h12M8 2c2 1.8 2.6 3.8 2.6 6S10 12.2 8 14c-2-1.8-2.6-3.8-2.6-6S6 3.8 8 2Z",
  helper: "M10.5 5.5a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0ZM3 13.5c.6-2.6 2.500-4 5-4s4.400 1.400 5 4",
  plan: "M6.5 4h7M6.500 8h7M6.500 12h7M2.500 4h.5M2.500 8h.5M2.500 12h.5",
  tool: "M9.500 2.500a3.500 3.500 0 0 0-1 4.500L2.500 13l.500.500L9 7.500a3.500 3.500 0 0 0 4.500-4L11.500 5.500l-1.500-1.500Z",
  desk: "M2.500 3.500h11v9h-11zM9.500 3.500v9",
  branch: "M5 2.5v11M5 9.5c0-3.5 6.5-1.5 6.5-6M9 5.5l2.5-2.5L14 5.5",
  idle: "M13 8A5 5 0 1 1 3 8a5 5 0 1 1 10 0Z",
  send: "M8 13V3M3.5 7.5 8 3l4.5 4.5",
  stop: "M4.5 4.5h7v7h-7z",
  attach: "m13 7.5-5.2 5.2a3 3 0 0 1-4.3-4.3l5.6-5.5a2 2 0 0 1 2.8 2.8L6.4 11.2A1 1 0 0 1 5 9.8l4.7-4.7",
  copy: "M5.5 5.5v-2a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v6a1 1 0 0 1-1 1h-2M3.5 5.5h6a1 1 0 0 1 1 1v6a1 1 0 0 1-1 1h-6a1 1 0 0 1-1-1v-6a1 1 0 0 1 1-1Z",
  external: "M9 2.5h4.5V7M13.5 2.5l-6 6M11.5 9.5v3a1 1 0 0 1-1 1h-7a1 1 0 0 1-1-1v-7a1 1 0 0 1 1-1h3",
  folder: "M2 12V4a1 1 0 0 1 1-1h3l1.5 2H13a1 1 0 0 1 1 1v6a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1Z",
  file: "M9 2H4.5a1 1 0 0 0-1 1v10a1 1 0 0 0 1 1h7a1 1 0 0 0 1-1V5.5zM9 2v3.5h3.5",
  changes: "M8 3v6M5 6h6M5 12.5h6",
  terminal: "m3 4.5 3.5 3.5L3 11.5M8 12h5",
  refresh: "M13.5 8a5.5 5.5 0 1 1-1.6-3.9M13.5 2.5v3h-3",
  edit: "m10.5 3 2.5 2.5-7 7-3 .5.5-3zM9 4.5 11.5 7",
  remove: "M2.5 4.5h11M6 4.5v-2h4v2M4 4.5l.5 9h7l.5-9M6.75 7v4M9.25 7v4",
  archive: "M2 3h12v3H2zM3 6v7h10V6M6.5 8.5h3",
  pin: "M6 2.5h4M6.5 2.5v4L4.5 9h7l-2-2.5v-4M8 9v5",
  bell: "M4 11.5V7a4 4 0 0 1 8 0v4.5M2.5 11.5h11M7 13.5h2",
  mute: "M4 11.5V7a4 4 0 0 1 8 0v4.5M2.5 11.5h11M7 13.5h2M2.5 2.5l11 11",
  chat: "M2.5 3.5h11V11H8l-3 2.5V11H2.5z",
  person: "M10.5 5.5a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0ZM3 13.5c.5-2.5 2.5-4 5-4s4.5 1.5 5 4",
  monitor: "M2.5 2.5h11a1 1 0 0 1 1 1v6a1 1 0 0 1-1 1h-11a1 1 0 0 1-1-1v-6a1 1 0 0 1 1-1zM8 10.5v3M5.5 13.5h5",
  gauge: "M2.5 12a6.25 6.25 0 1 1 11 0M8 9l3-3M9 9a1 1 0 1 1-2 0 1 1 0 1 1 2 0",
  plugin: "M6 2.5v3M10 2.5v3M4 5.5h8v3a4 4 0 0 1-8 0zM8 12.5v2",
  expand: "M9.5 2.5h4v4M13.5 2.5l-5 5M6.5 13.5h-4v-4M2.5 13.5l5-5",
  shrink: "M13 6.5H9.5V3M9.5 6.5 13.5 2.5M3 9.5h3.5V13M6.5 9.5l-4 4",
};

export type IconName = keyof typeof glyphs;
export const iconNames = Object.keys(glyphs) as IconName[];

export function Icon({ name }: { name: IconName }) {
  return <svg className={`icon glyph-${name}`} viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d={glyphs[name]} /></svg>;
}

/// Something is on its way. It never stands alone: the words beside it say what. Under reduced motion it holds still.
export function Spinner() {
  return <svg className="icon spinner" viewBox="0 0 16 16" aria-hidden="true" focusable="false"><path d="M8 2.5A5.5 5.5 0 1 1 2.5 8" /></svg>;
}
