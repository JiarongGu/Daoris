import { Box } from "./box.tsx";
import { Mark } from "./mark.tsx";
import { Text } from "./text.tsx";

/// The seal at the title strip's size, twice on one page (each masks its own field).
export function Fixture() {
  return <Box className="gallery-row"><Mark /><Text tone="strong">Daoris</Text><Mark /><Text tone="strong">道衍</Text></Box>;
}
