import "./icon.css";

const glyphs = {
  home: "M2.5 7.5 8 3l5.5 4.5V13H10V9.5H6V13H2.5z",
  chevron: "m6 4 4 4-4 4",
  side: "M2.5 3.5h11v9h-11zM6 3.5v9",
};

export function Icon({ name }: { name: keyof typeof glyphs }) {
  return <svg className={`icon glyph-${name}`} viewBox="0 0 16 16" aria-hidden="true"><path d={glyphs[name]} /></svg>;
}
