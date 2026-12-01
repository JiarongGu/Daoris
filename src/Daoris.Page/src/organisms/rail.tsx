import { useState } from "react";
import { counted, show, ui } from "../core/translate.ts";
import { closeFloats, toggleRail, useSheetOpen } from "../core/rail.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { RowView } from "./row-view.tsx";
import "./rail.css";

/// A row of a card with the press that opens its detail over the cards.
function Item({ id, open }: { id: string; open: (id: string) => void }) {
  return (
    <Box className="rail-item">
      <RowView id={id} />
      <Button size="square" variant="ghost" onClick={() => open(id)} title={ui("rail.detail")} aria-label={ui("rail.detail")}><Icon name="chevron" /></Button>
    </Box>
  );
}

/// One card of the rail: its title with how many stand in it, the figure its unit gave beside it, and its rows. A card with no rows says what its unit says (*not reported*,
/// or the figure of a card that is only empty), else that nothing stands in it yet.
function RailCard({ id, open }: { id: string; open: (id: string) => void }) {
  const card = useRow(id);
  if (!card || card.shape !== "Region") return null;
  const empty = card.children.length === 0;
  return (
    <Card as="section" className="rail-card" data={id}>
      <Box className="rail-card-head">
        <LabelCount label={show(card.title)} count={counted(card.title)} state={card.state} />
        {card.detail && !empty ? <Text tone="faint">{show(card.detail)}</Text> : null}
      </Box>
      {empty ? <Text tone="faint">{card.detail ? show(card.detail) : ui("rail.empty")}</Text> : <Box className="rail-items">{card.children.map((child) => <Item key={child} id={child} open={open} />)}</Box>}
    </Card>
  );
}

/// A row's detail over the cards: what it is and how it is known in full, and the rows under it (an agent's or a gate's output, in a well that follows its end).
function Detail({ id, back }: { id: string; back: () => void }) {
  const row = useRow(id);
  return (
    <Box className="rail-detail">
      <Button size="sm" variant="ghost" onClick={back}><Icon name="chevron" />{ui("rail.back")}</Button>
      {row ? (
        <>
          <Box className="rail-detail-head"><StateMark state={row.state} /><Heading level={3}>{show(row.title)}</Heading></Box>
          {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
          {row.waitsOn ? <Text tone="faint">{show(row.waitsOn)}</Text> : null}
          <EvidenceLine evidence={row.evidence} />
          {row.children.map((child) => <RowView key={child} id={child} />)}
        </>
      ) : null}
    </Box>
  );
}

/// The right region beside a session: the cards the core sends under `region/rail`, and one row's detail opened over them. Until the core has sent them it says it is
/// reading, which is not the same as having nothing to show.
export function Rail() {
  const region = useRow("region/rail");
  const [opened, setOpened] = useState<string | null>(null);
  return (
    <Box as="aside" className="rail" label={ui("rail.label")}>
      <Box className="rail-close"><Button size="sm" variant="ghost" onClick={closeFloats}><Icon name="close" />{ui("rail.close")}</Button></Box>
      {!region ? <Text tone="faint">{ui("rail.loading")}</Text> : opened ? <Detail id={opened} back={() => setOpened(null)} /> : (
        <>{region.children.map((id) => <RailCard key={id} id={id} open={setOpened} />)}</>
      )}
    </Box>
  );
}

/// The rail's press in the bar, from 80rem.
export function RailToggle() {
  return <Box className="rail-toggle"><Button size="square" variant="ghost" onClick={toggleRail} title={ui("rail.toggle")} aria-label={ui("rail.toggle")}><Icon name="rail" /></Button></Box>;
}

function Piece({ id }: { id: string }) {
  const piece = useRow(id);
  return piece ? <Text>{show(piece.title)}</Text> : null;
}

function Chip({ id }: { id: string }) {
  const chip = useRow(id);
  const open = useSheetOpen();
  if (!chip || chip.kind !== "chip") return null;
  return (
    <Button size="sm" variant="ghost" onClick={toggleRail} aria-expanded={open} title={show(chip.title)} aria-label={show(chip.title)}>
      <StateMark state={chip.state} quiet />
      {chip.children.map((piece) => <Piece key={piece} id={piece} />)}
    </Button>
  );
}

/// Below 80rem the bar wears one chip, worded by the core from the rail's own rows (*3 of 5 · +120 -30 · 2 at work*); a press opens the rail over the pane.
export function RailChip() {
  const region = useRow("region/rail");
  return <Box className="rail-chip">{(region?.children ?? []).map((id) => <Chip key={id} id={id} />)}</Box>;
}
