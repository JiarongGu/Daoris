import { Box } from "./box.tsx";
import { Kbd } from "./kbd.tsx";

/// Keys as a keyboard prints them.
export function Fixture() {
  return <Box className="gallery-row"><Kbd>Ctrl+K</Kbd><Kbd>Alt+Left</Kbd><Kbd>Esc</Kbd><Kbd>Ctrl+Shift+/</Kbd></Box>;
}
