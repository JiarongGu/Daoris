import "./icon.css";

const glyphs = {
  home: "M2.5 7.5 8 3l5.5 4.5V13H10V9.5H6V13H2.5z",
  back: "M14 8H2.5M8 2.5 2.5 8 8 13.5",
  forward: "M2 8h11.5M8 2.5 13.5 8 8 13.5",
  chevron: "m6 4 4 4-4 4",
  side: "M2.5 3.5h11v9h-11zM6 3.5v9",
  search: "M11 6.5a4.5 4.5 0 1 1-9 0 4.5 4.5 0 1 1 9 0ZM10 10l4 4",
  more: "M3 8h.3M8 8h.3M13 8h.3",
  plus: "M8 3v10M3 8h10",
  settings: "M2 4.5h2m3 0h7M2 11.5h7m3 0h2M7 4.5a1.5 1.5 0 1 1-3 0 1.5 1.5 0 1 1 3 0Zm5 7a1.5 1.5 0 1 1-3 0 1.5 1.5 0 1 1 3 0Z",
  down: "m4 6 4 4 4-4",
};

export function Icon({ name }: { name: keyof typeof glyphs }) {
  return <svg className={`icon glyph-${name}`} viewBox="0 0 16 16" aria-hidden="true"><path d={glyphs[name]} /></svg>;
}
