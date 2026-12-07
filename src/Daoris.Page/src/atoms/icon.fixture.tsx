import { Box } from "./box.tsx";
import { Icon, type Glyph } from "./icon.tsx";
import { Text } from "./text.tsx";

// Every glyph: the compiler fails this list where one is added or gone.
const glyphs = {
  home: 1, you: 1, gear: 1, search: 1, plus: 1, menu: 1, chevron: 1, send: 1, close: 1, rail: 1, side: 1, back: 1, folder: 1,
  needs: 1, working: 1, waiting: 1, done: 1, failed: 1, idle: 1, off: 1,
} satisfies Record<Glyph, 1>;

/// Each glyph beside its name.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      {(Object.keys(glyphs) as Glyph[]).map((name) => <Box key={name} className="gallery-row"><Icon name={name} /><Text tone="faint">{name}</Text></Box>)}
    </Box>
  );
}
