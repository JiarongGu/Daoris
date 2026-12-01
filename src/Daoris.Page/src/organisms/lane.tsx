import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { addressOf } from "../core/router.ts";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { RowList } from "./row-list.tsx";
import "./lane.css";

/// One quest's lane in an ask: its state, its title (a link that opens its session where it has one), what its line says and waits on, and its delivery run under it.
export function LaneRow({ row }: { row: Row }) {
  const title = <Text tone="title">{show(row.title)}</Text>;
  return (
    <Card className="lane" data={row.id} state={row.state}>
      <Box className="lane-main">
        <StateMark state={row.state} />
        {row.opens ? <Link href={addressOf(row.opens)}>{title}</Link> : title}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      <MetaLine items={[row.detail ? show(row.detail) : null, row.waitsOn ? show(row.waitsOn) : null]} />
      {row.children.length > 0 ? <RowList parentId={row.id} tight /> : null}
    </Card>
  );
}
