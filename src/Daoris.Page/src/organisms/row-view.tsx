import { show } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Passage } from "../molecules/passage.tsx";
import { AgentRow } from "./agent-row.tsx";
import { AccountCard } from "./account-card.tsx";
import { Composer } from "./composer.tsx";
import { DecisionCard } from "./decision-card.tsx";
import { Digest } from "./digest.tsx";
import { FactRow } from "./fact-row.tsx";
import { RequirementRow } from "./requirement.tsx";
import { RowLine } from "./row-line.tsx";
import { RunCard } from "./run-card.tsx";
import { Section } from "./section.tsx";
import { Setting } from "./setting.tsx";
import { NeedRow } from "./need.tsx";
import { Entry } from "./transcript.tsx";

/// The one renderer of a row: its shape picks the organism, so a unit that publishes a new kind of row needs no change here. A card is a decision card, a form a
/// composer, a setting its row, an account its card, a run the delivery run's card, a requirement its line, a need an ask's requirement with its proofs, a lane a quest's line of work in an ask (a line with its run drawn under it), an agent its rail row, a digest the since-you-left row, an item a line with no state mark, a fact its label and value on one line, a well its text as
/// written under its detail, the said, fold and rule shapes are the transcript's entries, and any other a line. It is drawn again whenever the store holds a newer
/// version of that row, and of that row alone.
export function RowView({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  switch (row.shape) {
    case "Form": return <Composer id={id} />;
    case "Region": return <Section id={id} />;
    case "Setting": return <Setting row={row} press={press} />;
    case "Account": return <AccountCard row={row} press={press} />;
    case "Card": return <Box as="article" className="row" data={id}><DecisionCard row={row} press={press} /></Box>;
    case "Run": return <Box as="article" className="row" data={id}><RunCard row={row} press={press} /></Box>;
    case "Agent": return <AgentRow row={row} press={press} />;
    case "Requirement": return <RequirementRow row={row} />;
    case "Digest": return <Digest row={row} />;
    case "Need": return <NeedRow row={row} />;
    case "Lane": return <Box as="article" className="row" data={id}><RowLine row={row} press={press} nested /></Box>;
    case "Fact": return <Box as="article" className="row" data={id}><FactRow row={row} press={press} /></Box>;
    case "Item": return <Box as="article" className="row" data={id}><RowLine row={row} press={press} item /></Box>;
    case "Well": return <Passage caption={row.detail ? show(row.detail) : undefined} text={show(row.title)} data={id} />;
    case "SaidOwner": case "SaidAgent": case "Fold": case "Rule": return <Entry row={row} />;
    default: return <Box as="article" className="row" data={id}><RowLine row={row} press={press} /></Box>;
  }
}
