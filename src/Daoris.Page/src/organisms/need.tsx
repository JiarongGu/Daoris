import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { RequirementRow } from "./requirement.tsx";
import "./need.css";

/// What one quest gave a requirement, drawn as any requirement is: its mark, its words (a link to the line that gave it, where there is one), what it proved or why it did not, and when.
function Proof({ id }: { id: string }) {
  const row = useRow(id);
  return row ? <RequirementRow row={row} /> : null;
}

/// One requirement of an ask as the owner put it, with its state, what it should show, and under it the proof each quest gives it.
export function NeedRow({ row }: { row: Row }) {
  return (
    <Card className="need" data={row.id} state={row.state}>
      <Box className="need-head">
        <StateMark state={row.state} />
        <Text tone="title">{show(row.title)}</Text>
      </Box>
      {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
      <Box className="need-proofs">{row.children.map((id) => <Proof key={id} id={id} />)}</Box>
    </Card>
  );
}
