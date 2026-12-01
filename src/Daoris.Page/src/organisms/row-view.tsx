import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { panelOf } from "../core/router.ts";
import { usePress, useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Composer } from "./composer.tsx";
import { DecisionCard } from "./decision-card.tsx";
import { RowList } from "./row-list.tsx";

/// One line for a row that asks nothing of the owner: its state, its title (a line's is the address of its panel), what it waits on, since when, and the acts it offers.
function RowLine({ row, press }: { row: Row; press: Press }) {
  const title = <Text tone="title">{show(row.title)}</Text>;
  return (
    <Box className="row-line">
      <StateMark state={row.state} />
      {row.kind === "line" ? <Link href={panelOf(row.id)}>{title}</Link> : title}
      {row.detail ? <Text tone="muted">{show(row.detail)}</Text> : null}
      {row.waitsOn ? <Text tone="muted">{show(row.waitsOn)}</Text> : null}
      {row.since ? <Time iso={row.since} /> : null}
      <RowActs row={row} press={press} primary={false} />
    </Box>
  );
}

/// The one renderer of a row. A composer is a form; a row in a section that holds what waits on the owner (`card`) is a decision card; any other a line, with
/// the rows it names as its children under it. It is drawn again whenever the store holds a newer version of that row, and of that row alone.
export function RowView({ id, card = false }: { id: string; card?: boolean }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  if (row.kind === "composer") return <Composer id={id} />;
  return (
    <Box as="article" className="row" data={id}>
      {card ? <DecisionCard row={row} press={press} /> : <RowLine row={row} press={press} />}
      {row.children.length > 0 ? <RowList parentId={id} /> : null}
    </Box>
  );
}
