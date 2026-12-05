import type { ReactNode } from "react";
import type { Row } from "../gen/contract.ts";
import { glanceSlot } from "../core/accounts.ts";
import { marked } from "../core/filter.ts";
import { show } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Meter } from "../atoms/meter.tsx";
import { Text } from "../atoms/text.tsx";
import { MetaLine } from "./meta-line.tsx";
import { StateMark, StateWord } from "./state-mark.tsx";
import { Until } from "./until.tsx";
import "./entry-line.css";

/// One fact of the closed line, by the unit's own choice (its class is `glance`, or `glance-late` for the second slot): one that holds a share stands in the glance cell as its title, a short bar and its words, one that holds
/// none (a plan, "2 of 3 sessions done") under the name. A full one draws in the colour of what stops, as the meter does.
export function Glance({ id, shares }: { id: string; shares: boolean }) {
  const row = useRow(id);
  const share = row?.figures?.share;
  const slot = glanceSlot(row?.class);
  if (!row || !slot || (share !== undefined) !== shares) return null;
  return share !== undefined
    ? <Box className={slot === 2 ? "glance late" : "glance"}><Text tone="soft">{show(row.title)}</Text><Meter share={share} label={show(row.detail ?? row.title)} /><Text>{show(row.detail ?? row.title)}</Text></Box>
    : <Text tone="faint">{show(row.title)}</Text>;
}

/// The closed half of an entry, the cells of a line that opens in place (a summary's content): the state mark and the name over what it is and its glance facts, the glance cell (the facts that hold a share, else a sentence: an account's own, a thread's wait),
/// where it stands (the state's word and until when) and the chevron. The same four cells in every row of a list, so they align down it; the body an entry opens to is its own.
export function EntryLine({ row, name, sub, sentence }: { row: Row; name: ReactNode; sub?: string; sentence?: string }) {
  return (
    <>
      <Box className="entry-name">
        <StateMark state={row.state} quiet />
        {name}
        <Box className="entry-sub">
          {sub ? <Text tone="faint">{sub}</Text> : null}
          {row.children.map((id) => <Glance key={id} id={id} shares={false} />)}
        </Box>
      </Box>
      <Box className="entry-glance">
        {row.children.map((id) => <Glance key={id} id={id} shares />)}
        <Box className="entry-sentence"><Text tone="soft">{sentence ?? ""}</Text></Box>
      </Box>
      <Box className="entry-standing">
        {marked(row, "quiet") || marked(row, "stated") ? null : <StateWord state={row.state} />}
        <MetaLine items={[row.deadline ? <Until iso={row.deadline} /> : null]} />
      </Box>
      <Icon name="chevron" />
    </>
  );
}
