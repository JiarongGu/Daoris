import "./icon.css";

/// The in-house glyphs, on a 16-unit grid: the places, a few acts, and the seven state shapes. A `fill` glyph is a solid shape, any other a line.
const glyphs = {
  home: { d: "M2.5 7.5 8 3l5.5 4.5V13H10V9.5H6V13H2.5z" },
  asks: { d: "M3 3.5h10v7H7.5L4.5 13v-2.5H3z" },
  studio: { d: "M2.5 13V5.5L8 3l5.5 2.5V13M2.5 13h11M6.5 13V9h3v4" },
  gear: { d: "M6.4 2.5h3.2l.4 1.6 1.3.7 1.5-.6 1.6 2.8-1.2 1.1v1.8l1.2 1.1-1.6 2.8-1.5-.6-1.3.7-.4 1.6H6.4L6 13.9l-1.3-.7-1.5.6-1.6-2.8 1.2-1.1V8.1L1.6 7l1.6-2.8 1.5.6L6 4.1zM8 6.5a1.5 1.5 0 1 0 0 3 1.5 1.5 0 0 0 0-3z" },
  search: { d: "M7 3a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM10 10l3.5 3.5" },
  plus: { d: "M8 3.5v9M3.5 8h9" },
  menu: { d: "M3 4.5h10M3 8h10M3 11.5h10" },
  chevron: { d: "m6 4 4 4-4 4" },
  send: { d: "M8 12.5v-9M4.5 7 8 3.5 11.5 7" },
  desk: { d: "M2.5 11.5h11M4 11.5V8a4 4 0 0 1 8 0v3.5M8 4V2.8" },
  close: { d: "M4 4l8 8M12 4l-8 8" },
  rail: { d: "M2.5 3.5h11v9h-11zM10 3.5v9" },
  side: { d: "M2.5 3.5h11v9h-11zM6 3.5v9" },
  back: { d: "M10 4 6 8l4 4" },
  mark: { d: "M8 2.5a5.5 5.5 0 1 0 0 11 5.5 5.5 0 1 0 0-11zM8 2.5a2.75 2.75 0 0 1 0 5.5 2.75 2.75 0 0 0 0 5.5" },
  folder: { d: "M2.5 4.5h4l1.2 1.5h5.8v6.5h-11z" },
  needs: { d: "M8 2.5 13.5 8 8 13.5 2.5 8z", fill: true },
  working: { d: "M8 4a4 4 0 1 0 0 8 4 4 0 0 0 0-8z", fill: true },
  waiting: { d: "M8 3a5 5 0 1 0 0 10A5 5 0 0 0 8 3zM8 5.2V8l1.8 1.3" },
  done: { d: "m3.5 8.5 3 3 6-7" },
  failed: { d: "M8 3 13.5 12.5h-11z", fill: true },
  idle: { d: "M8 3.5a4.5 4.5 0 1 0 0 9 4.5 4.5 0 0 0 0-9z" },
  off: { d: "M8 3a5 5 0 1 0 0 10A5 5 0 0 0 8 3zM4.5 11.5l7-7" },
} as const;

export type Glyph = keyof typeof glyphs;

/// A glyph that carries meaning with a word beside it or a name on its press, never alone: hidden from reading aloud.
export function Icon({ name, tone = "" }: { name: Glyph; tone?: string }) {
  const glyph: { d: string; fill?: boolean } = glyphs[name];
  return (
    <svg className={`icon${glyph.fill ? " solid" : ""}${tone ? ` ${tone}` : ""}`} viewBox="0 0 16 16" aria-hidden="true">
      <path d={glyph.d} />
    </svg>
  );
}
