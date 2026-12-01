import { bindings, comboOf } from "../core/keys.ts";
import { close, useOverlay } from "../core/overlay.ts";
import { show, ui } from "../core/translate.ts";
import { usePalette } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Scrim } from "../atoms/scrim.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import "./shortcuts.css";

function Line({ words, combo }: { words: string; combo: string }) {
  return <Box as="li" className="shortcut"><Text>{words}</Text><Kbd>{combo}</Kbd></Box>;
}

/// The shortcuts sheet (Ctrl+/): the keys that have no row of their own, in the words the table says, then the core's command rows that a key reaches, each with
/// its combo, so the sheet lists what the palette lists.
function Sheet() {
  const commands = usePalette("palette", "");
  return (
    <Scrim onClose={close}>
      <Box className="shortcuts" role="dialog" aria-modal="true" label={ui("keys.title")}>
        <Heading>{ui("keys.title")}</Heading>
        <Box as="ul" className="shortcut-list">
          {bindings.flatMap((b) => b.say ? [<Line key={b.id} words={ui(b.say)} combo={b.combo} />] : [])}
          {(commands ?? []).flatMap((row) => { const combo = comboOf(row.id); return combo ? [<Line key={row.id} words={show(row.title)} combo={combo} />] : []; })}
        </Box>
      </Box>
    </Scrim>
  );
}

export function Shortcuts() {
  return useOverlay()?.kind === "keys" ? <Sheet /> : null;
}
