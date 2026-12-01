import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { PhaseList } from "../molecules/phase-list.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Until } from "../molecules/until.tsx";
import "./account-card.css";

/// An account as its unit states it: the name the owner gave it, where it stands (ready, limited until a time, signed out, switched off) with what it waits on,
/// the steps of a sign-in while one runs or the one that failed, how it is known and the model tier where the row names one, and the acts it offers (sign in,
/// switch off or on). A signed-out account waits on the owner and is never drawn as a fault. Drawn again in place as its steps change.
export function AccountCard({ row, press }: { row: Row; press: Press }) {
  const name = show(row.title);
  return (
    <Card as="section" className="account-card" label={name} state={row.state} data={row.id}>
      <Box as="header" className="account-head">
        <Heading level={3}>{name}</Heading>
        <StateMark state={row.state} />
      </Box>
      <MetaLine items={[row.detail ? show(row.detail) : null, row.waitsOn ? show(row.waitsOn) : null, row.deadline ? <Until iso={row.deadline} /> : null]} />
      <PhaseList ids={row.children} label={ui("account.signing-in", { name })} />
      <EvidenceLine evidence={row.evidence} />
      <RowActs row={row} press={press} primary={false} />
    </Card>
  );
}
