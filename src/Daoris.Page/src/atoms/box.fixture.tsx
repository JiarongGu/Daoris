import { Box } from "./box.tsx";
import { Text } from "./text.tsx";

/// The one container draws nothing of its own: a named section holding a list, each item the row it draws.
export function Fixture() {
  return (
    <Box as="section" className="gallery-stack" label="Box">
      <Box as="ul" className="gallery-list">
        <Box as="li" data="fixture/one"><Text>section › ul › li</Text></Box>
        <Box as="li" data="fixture/two"><Text tone="soft">data-row="fixture/two"</Text></Box>
      </Box>
    </Box>
  );
}
