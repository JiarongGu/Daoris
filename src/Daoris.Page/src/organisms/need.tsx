import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { addressOf } from "../core/router.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./need.css";

/// What one quest gave a requirement: its mark, its title (a link to the line that gave it, where the line exists), the repository, what it proved or why it did not,
/// and how and when that is known.
function Proof({ id }: { id: string }) {
  const row = useRow(id);
  if (!row) return null;
  const title = <Text tone="strong">{show(row.title)}</Text>;
  return (
    <Box className="need-proof" data-row={id}>
      <StateMark state={row.state} quiet />
      <Box className="need-proof-words">
        {row.opens ? <Link href={addressOf(row.opens)}>{title}</Link> : title}
        <MetaLine items={[row.class ?? null, row.detail ? show(row.detail) : null]} />
        <EvidenceLine evidence={row.evidence} />
      </Box>
      {row.since ? <Time iso={row.since} brief /> : null}
    </Box>
  );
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
