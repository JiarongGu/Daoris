import { comboOf } from "../core/keys.ts";
import { useBindings } from "../core/use-keys.ts";
import { close, useOverlay } from "../core/overlay.ts";
import { show, ui } from "../core/translate.ts";
import { usePalette, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Dialog } from "../molecules/dialog.tsx";
import "./shortcuts.css";

/// A key whose words the strip's row for it says.
function RowLine({ row, combo }: { row: string; combo: string }) {
  const words = useRow(row);
  return words ? <Line words={show(words.title)} combo={combo} /> : null;
}

function Line({ words, combo }: { words: string; combo: string }) {
  return <Box as="li" className="shortcut"><Text>{words}</Text><Kbd>{combo}</Kbd></Box>;
}

/// The shortcuts sheet (Ctrl+/): the keys that have no row of their own, in the words the table says (a region's toggle in the words of its strip row), then the core's command rows that a key reaches, each with
/// its combo, so the sheet lists what the palette lists.
function Sheet() {
  const commands = usePalette("palette", "")?.rows;
  const table = useBindings();
  return (
    <Dialog className="shortcuts" label={ui("keys.title")} onClose={close}>
        <Heading>{ui("keys.title")}</Heading>
        <Box as="ul" className="shortcut-list">
          {table.flatMap((b) => b.say ? [<Line key={b.id} words={ui(b.say)} combo={b.combo} />] : b.row ? [<RowLine key={b.id} row={b.row} combo={b.combo} />] : [])}
          {(commands ?? []).flatMap((row) => { const combo = comboOf(table, row.id); return combo ? [<Line key={row.id} words={show(row.title)} combo={combo} />] : []; })}
        </Box>
    </Dialog>
  );
}

export function Shortcuts() {
  return useOverlay()?.kind === "keys" ? <Sheet /> : null;
}
