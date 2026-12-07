import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Chip } from "../atoms/chip.tsx";
import { SettingRow } from "./setting-row.tsx";
import { Note } from "./note.tsx";

/// A setting with its hint and chips, and one with an act and a note under both.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <SettingRow label={ui("account.next")} hint={ui("account.next-tip")} control={<Box className="gallery-row"><Chip picked onClick={() => {}}>Work account</Chip><Chip onClick={() => {}}>Home account</Chip></Box>} />
      <SettingRow label={ui("account.rename-label")} hint="Claude" control={<Button size="sm">{ui("account.rename")}</Button>} note={<Note tone="caution">{ui("agents.account.waits.limit")}</Note>} />
    </Box>
  );
}
