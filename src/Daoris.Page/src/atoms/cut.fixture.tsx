import { Box } from "./box.tsx";
import { Cut } from "./cut.tsx";

/// A folder that fits, one cut in its middle in the side panel's width, and a sentence, which wraps instead.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <Cut text="src/Daoris.Page/src/molecules" />
      <Box className="gallery-narrow"><Cut text="src/Daoris.Views/Rows/Accounts/AccountWindowRows.cs" /></Box>
      <Box className="gallery-narrow"><Cut text="A sentence is no folder: it wraps where it must, as any other text does." /></Box>
    </Box>
  );
}
