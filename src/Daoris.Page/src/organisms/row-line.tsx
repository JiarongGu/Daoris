import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Until } from "../molecules/until.tsx";
import { Parts } from "./parts.tsx";
import { RowList } from "./row-list.tsx";
import "./row-line.css";

/// One line for a row that asks nothing of the owner: its state, its title (a link where the row says what it opens), what it is, what it waits on and until when, since when,
/// the rows it names as chips (or, `nested`, drawn under it in full), and the acts it offers (a row of class `door` also a door button to the place it opens). An `item` (a line of a list with no state of its own) has no state mark, its title wraps
/// whole (a plan's warning or stop is read in full), and its first act is primary.
export function RowLine({ row, press, item = false, nested = false }: { row: Row; press: Press; item?: boolean; nested?: boolean }) {
  const title = <Text tone="title">{show(row.title)}</Text>;
  return (
    <Card className={item ? "row-line item" : "row-line"} data={row.id} state={row.state}>
      <Box className="row-line-main">
        {item ? null : <StateMark state={row.state} />}
        {row.opens ? <Link href={`#${row.opens}`}>{title}</Link> : title}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      <MetaLine items={[row.detail ? show(row.detail) : null, row.waitsOn ? show(row.waitsOn) : null, row.deadline ? <Until iso={row.deadline} /> : null]} />
      {nested ? <RowList parentId={row.id} tight /> : <Parts ids={row.children} />}
      {row.opens && row.class?.split(" ").includes("door") ? <Link className="button default sm door" href={`#${row.opens}`}>{ui("announce.open")}</Link> : null}
      <RowActs row={row} press={press} primary={item} />
    </Card>
  );
}
