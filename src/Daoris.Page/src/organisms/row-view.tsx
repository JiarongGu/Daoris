import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { AccountCard } from "./account-card.tsx";
import { Composer } from "./composer.tsx";
import { DecisionCard } from "./decision-card.tsx";
import { RowLine } from "./row-line.tsx";
import { RunCard } from "./run-card.tsx";
import { Section } from "./section.tsx";
import { Setting } from "./setting.tsx";
import { Entry } from "./transcript.tsx";
import { show } from "../core/translate.ts";
import { Well } from "../molecules/well.tsx";

/// The one renderer of a row: its shape picks the organism, so a unit that publishes a new kind of row needs no change here. A card is a decision card, a form a
/// composer, a setting its row, a well its text as written, an account its card, a run the delivery run's card, the said, fold and rule shapes are the transcript's entries, and any other a line. It is drawn again whenever the store
/// holds a newer version of that row, and of that row alone.
export function RowView({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  switch (row.shape) {
    case "Form": return <Composer id={id} />;
    case "Region": return <Section id={id} />;
    case "Setting": return <Setting row={row} press={press} />;
    case "Well": return <Well caption={row.detail ? show(row.detail) : undefined} text={show(row.title)} data={id} />;
    case "Account": return <AccountCard row={row} press={press} />;
    case "Card": return <Box as="article" className="row" data={id}><DecisionCard row={row} press={press} /></Box>;
    case "Run": return <Box as="article" className="row" data={id}><RunCard row={row} press={press} /></Box>;
    case "SaidOwner": case "SaidAgent": case "Fold": case "Rule": return <Entry row={row} />;
    default: return <Box as="article" className="row" data={id}><RowLine row={row} press={press} /></Box>;
  }
}
