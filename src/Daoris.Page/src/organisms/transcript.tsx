import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { useMore, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Rule } from "../atoms/rule.tsx";
import { Fold } from "../molecules/fold.tsx";
import { Prose } from "../molecules/prose.tsx";
import { SaidHead } from "../molecules/said-head.tsx";
import { RowList } from "./row-list.tsx";
import { RowView } from "./row-view.tsx";
import "./transcript.css";

/// One entry of a story, drawn by its row's shape: the owner's words as a bubble on the sunken ground, an agent's with its head (who, the tier that ran, when) and
/// prose at the reading size, a fold that counts a burst of tool runs and opens in place, or a step rule where the work moved.
export function Entry({ row }: { row: Row }) {
  switch (row.shape) {
    case "SaidOwner": return <Box className="said-owner" data={row.id}><Paragraph lines>{show(row.title)}</Paragraph></Box>;
    case "SaidAgent":
      return (
        <Box as="article" className="said-agent" data={row.id}>
          <SaidHead who={row.detail ? show(row.detail) : undefined} tier={row.evidence.tier ?? undefined} iso={row.since ?? row.evidence.asOf} />
          <Prose text={show(row.title)} />
        </Box>
      );
    case "Fold": return <Fold summary={show(row.title)}><RowList parentId={row.id} tight /></Fold>;
    default: return <Rule label={show(row.title)} />;
  }
}

/// A story, in the core's time order: its entries one renderer each, a delivery run among them as one card where it began, and, where earlier entries are not
/// shown, the way to ask for them. A story with nothing in it says so.
export function Transcript({ id }: { id: string }) {
  const row = useRow(id);
  const more = useMore();
  if (!row) return null;
  return (
    <Box className="transcript" data={id}>
      {row.detail ? <Box className="transcript-earlier"><Text tone="faint">{show(row.detail)}</Text><Button size="sm" onClick={more}>{ui("page.more")}</Button></Box> : null}
      {row.children.length === 0 ? <Paragraph tone="faint">{ui("transcript.empty")}</Paragraph> : row.children.map((child) => <RowView key={child} id={child} />)}
    </Box>
  );
}
