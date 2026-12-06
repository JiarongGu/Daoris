import type { ReactNode } from "react";
import type { Row } from "../gen/contract.ts";
import { fillsSlot, glanceSlot } from "../core/accounts.ts";
import { marked } from "../core/filter.ts";
import { show, ui } from "../core/translate.ts";
import { useFind, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Meter } from "../atoms/meter.tsx";
import { Text } from "../atoms/text.tsx";
import { MetaLine } from "./meta-line.tsx";
import { StateMark, StateWord } from "./state-mark.tsx";
import { Until } from "./until.tsx";
import "./entry-line.css";

/// A fact of the closed line that holds no share (a plan, how long ago the account was read), by the unit's own choice (its class is `glance`): its title under the name, faint.
export function Glance({ id }: { id: string }) {
  const row = useRow(id);
  return row && glanceSlot(row.class) && row.figures?.share === undefined ? <Text tone="faint">{show(row.title)}</Text> : null;
}

/// One slot of the closed line, the same place in every row: the window the unit put there as its title, a short bar and its words, with when it resets under them (the countdown and the
/// clock the unit worded). A window the account lacks keeps the slot with a mark, so the rows line up. A full one draws in the colour of what stops, as the meter does.
function Slot({ ids, slot }: { ids: string[]; slot: 1 | 2 }) {
  const row = useFind(ids, (r) => fillsSlot(r, slot));
  if (!row) return <Box className="glance empty" title={ui("account.not-read")}><Text tone="faint">—</Text></Box>;
  const said = show(row.detail ?? row.title);
  return (
    <Box className="glance">
      <Text tone="soft">{show(row.title)}</Text>
      <Meter share={row.figures!.share!} label={said} />
      <Text>{said}</Text>
      {row.waitsOn ? <Text tone="faint">{show(row.waitsOn)}</Text> : null}
    </Box>
  );
}

/// The closed half of an entry, the cells of a line that opens in place (a summary's content): the state mark and the name over what it is and its glance facts, the glance cell (the two window
/// slots of an account, else a sentence: a wait's cause), where it stands (the state's word and until when) and the chevron. The same four cells in every row of a list, so they align down it;
/// the body an entry opens to is its own.
export function EntryLine({ row, name, sub, sentence, slots = false }: { row: Row; name: ReactNode; sub?: string; sentence?: string; slots?: boolean }) {
  return (
    <>
      <Box className="entry-name">
        <StateMark state={row.state} quiet />
        {name}
        <Box className="entry-sub">
          {sub ? <Text tone="faint">{sub}</Text> : null}
          {row.children.map((id) => <Glance key={id} id={id} />)}
        </Box>
      </Box>
      <Box className={slots ? "entry-glance slots" : "entry-glance"}>
        {slots ? <><Slot ids={row.children} slot={1} /><Slot ids={row.children} slot={2} /></> : <Box className="entry-sentence"><Text tone="soft">{sentence ?? ""}</Text></Box>}
      </Box>
      <Box className="entry-standing">
        {slots && row.waitsOn ? <Text tone="soft">{show(row.waitsOn)}</Text> : <>
          {marked(row, "quiet") || marked(row, "stated") ? null : <StateWord state={row.state} />}
          <MetaLine items={[row.deadline ? <Until iso={row.deadline} /> : null]} />
        </>}
      </Box>
      <Icon name="chevron" />
    </>
  );
}
