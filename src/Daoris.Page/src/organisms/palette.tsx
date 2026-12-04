import { useState, type KeyboardEvent } from "react";
import type { Row } from "../gen/contract.ts";
import { comboOf, composing } from "../core/keys.ts";
import { useBindings } from "../core/use-keys.ts";
import { close, useOverlay } from "../core/overlay.ts";
import { go } from "../core/router.ts";
import { reveal } from "../core/shown.ts";
import { show, say, ui } from "../core/translate.ts";
import { usePalette, usePress } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Field } from "../atoms/field.tsx";
import { Paragraph } from "../atoms/text.tsx";
import { CommandItem } from "../molecules/command-item.tsx";
import { Dialog } from "../molecules/dialog.tsx";
import { Note } from "../molecules/note.tsx";
import "./palette.css";

const list = "palette-list";

function Open({ side }: { side: boolean }) {
  const [query, setQuery] = useState("");
  const [at, setAt] = useState(0);
  const [refusal, setRefusal] = useState<string>();
  const found = usePalette(side ? "palette/side" : "palette", query);
  const rows = found?.rows;
  const table = useBindings();
  const press = usePress();
  const active = Math.min(at, Math.max((rows?.length ?? 1) - 1, 0));

  // Enter does what the row says: its first act is pressed, then the box closes and the place it names is shown (for the words put to the Daoris assistant, the rail opens on
  // her); a row that offers no act opens its place. A refusal is said here and the box stays open.
  const choose = async (row: Row) => {
    const act = row.acts[0];
    const reply = act ? await press(row.id, act.verb, row.version) : undefined;
    if (reply?.refusal) { setRefusal(say(reply.refusal)); return; }
    close();   // before the place opens, so a sheet it opens is not closed with the box
    if (row.opens) go(row.opens);
    if (row.subject) reveal(row.subject);   // a row that finds a thing opens its place at that thing
  };
  const keyed = (event: KeyboardEvent) => {
    if (composing(event.nativeEvent) || !rows || rows.length === 0) return;   // an input method composing owns its keys
    const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0;
    if (step) { event.preventDefault(); setAt((active + step + rows.length) % rows.length); }
    else if (event.key === "Enter" && rows[active]) { event.preventDefault(); void choose(rows[active]); }
  };

  return (
    <Dialog className="palette" label={ui(side ? "side.search" : "palette.label")} onClose={close}>
        <Field label={ui(side ? "side.search" : "palette.label")} placeholder={ui("palette.placeholder")} value={query} onChange={(words) => { setQuery(words); setAt(0); setRefusal(undefined); }} onKeyDown={keyed} combo={{ controls: list, active: rows?.[active] ? `palette-${active}` : undefined }} focused />
        <Box as="ul" className="palette-list" id={list} role="listbox">
          {(rows ?? []).map((row, index) => <CommandItem key={row.id} id={`palette-${index}`} title={show(row.title)} detail={row.detail ? show(row.detail) : undefined} combo={comboOf(table, row.id)} active={index === active} onPress={() => void choose(row)} onHover={() => setAt(index)} />)}
        </Box>
        {found?.nothing ? <Paragraph tone="faint">{show(found.nothing)}</Paragraph> : null}
        <Note tone="fail">{refusal}</Note>
        <Paragraph tone="faint">{ui("palette.hint")}</Paragraph>
    </Dialog>
  );
}

/// The palette: a box over a scrim that the core's command rows fill (places, conversations, the acts a row offers, settings, and last the words put to the front
/// desk), opened by Ctrl+K or the side panel's field. Arrows move, Enter chooses, Esc closes; it ranks and matches nothing.
export function Palette() {
  const open = useOverlay();
  return open?.kind === "palette" ? <Open side={open.side} /> : null;
}
