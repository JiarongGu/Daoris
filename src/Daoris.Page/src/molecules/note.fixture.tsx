import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Note } from "./note.tsx";

/// Each tone, and a note with nothing to say (it draws nothing).
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Note>{ui("boundary.behind")}</Note>
      <Note tone="you">{ui("agents.account.waits.sign-in")}</Note>
      <Note tone="caution">{ui("silent.never")}</Note>
      <Note tone="fail">{ui("page.refused", { words: ui("page.unreachable") })}</Note>
      <Note tone="fail" />
    </Box>
  );
}
