import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Disclosure } from "./disclosure.tsx";
import { Paragraph, Text } from "./text.tsx";

/// Closed, and open from the start.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Disclosure summary={<Text>{ui("pane.kind.context")}</Text>}><Paragraph>{ui("boundary.behind")}</Paragraph></Disclosure>
      <Disclosure open summary={<Text>{ui("pane.kind.usage")}</Text>}><Paragraph>{ui("boundary.behind")}</Paragraph></Disclosure>
    </Box>
  );
}
