import { useState } from "react";
import { counted, show, ui } from "../core/translate.ts";
import { OpenOutput } from "../core/rail.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { Well } from "../atoms/well.tsx";
import { Card } from "../molecules/card.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowList } from "./row-list.tsx";
import "./rail.css";

/// One card of the rail: its title with how many stand in it, the figure its unit gave beside it, and its rows (an empty card says so).
function RailCard({ id }: { id: string }) {
  const card = useRow(id);
  if (!card) return null;
  return (
    <Card as="section" className="rail-card" data={id}>
      <Box className="rail-card-head">
        <LabelCount label={show(card.title)} count={counted(card.title)} state={card.state} />
        {card.detail ? <Text tone="faint">{show(card.detail)}</Text> : null}
      </Box>
      {card.children.length > 0 ? <RowList parentId={id} tight /> : <Text tone="faint">{ui("rail.empty")}</Text>}
    </Card>
  );
}

/// What an agent gave, over the cards, with the press back to them.
function Output({ id, back }: { id: string; back: () => void }) {
  const row = useRow(id);
  return (
    <Box className="rail-output">
      <Button size="sm" variant="ghost" onClick={back}><Icon name="chevron" />{ui("rail.back")}</Button>
      <Well follow>{row ? show(row.title) : ""}</Well>
    </Box>
  );
}

/// The right region beside a session: the cards the core sends under `region/rail`, and one agent's output opened over them.
export function Rail() {
  const region = useRow("region/rail");
  const [opened, setOpened] = useState<string | null>(null);
  if (!region) return null;
  return (
    <Box as="aside" className="rail" label={ui("rail.label")}>
      <OpenOutput.Provider value={setOpened}>
        {opened ? <Output id={opened} back={() => setOpened(null)} /> : region.children.map((id) => <RailCard key={id} id={id} />)}
      </OpenOutput.Provider>
    </Box>
  );
}
