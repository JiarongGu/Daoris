/// A glyph that carries meaning with its word beside it (never alone): hidden from reading aloud.
export function Icon({ glyph, tone = "" }: { glyph: string; tone?: string }) {
  return <span className={tone ? `icon ${tone}` : "icon"} aria-hidden="true">{glyph}</span>;
}
