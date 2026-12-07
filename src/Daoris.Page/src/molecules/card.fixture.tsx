import type { RowState } from "../gen/contract.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Paragraph } from "../atoms/text.tsx";
import { Card } from "./card.tsx";
import { StateMark } from "./state-mark.tsx";

const states: RowState[] = ["Idle", "NeedsYou", "Failed", "Done"];

/// The frame, its edge named by the row's state: plain, the owner's, failed and done.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      {states.map((state) => <Card key={state} state={state} className="gallery-card"><StateMark state={state} /><Paragraph>{ui("boundary.behind")}</Paragraph></Card>)}
    </Box>
  );
}
