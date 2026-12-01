import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Chip } from "../atoms/chip.tsx";
import { Text } from "../atoms/text.tsx";
import "./pick.css";

/// One choice among a row's children; the pick is the row's id, its title only what is shown.
function Choice({ id, picked, onPick }: { id: string; picked: boolean; onPick: (id: string) => void }) {
  const row = useRow(id);
  return row ? <Chip picked={picked} onClick={() => onPick(id)}>{show(row.title)}</Chip> : null;
}

/// Chips that choose one of a row's children (the repository an ask is for, or who it goes to); with none to choose from it says so.
export function Pick({ label, ids, picked, onPick }: { label: string; ids: string[]; picked: string | undefined; onPick: (id: string) => void }) {
  return (
    <Box className="pick" label={label}>
      {ids.length === 0 ? <Text tone="faint">{ui("composer.nothing-to-pick")}</Text> : null}
      {ids.map((id) => <Choice key={id} id={id} picked={picked === id} onPick={onPick} />)}
    </Box>
  );
}
