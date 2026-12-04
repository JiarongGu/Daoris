import { show } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Passage } from "../molecules/passage.tsx";
import { AgentRow } from "./agent-row.tsx";
import { AccountCard } from "./account-card.tsx";
import { ProviderList } from "./provider-list.tsx";
import { Composer } from "./composer.tsx";
import { DecisionCard } from "./decision-card.tsx";
import { Digest } from "./digest.tsx";
import { FactRow } from "./fact-row.tsx";
import { RequirementRow } from "./requirement.tsx";
import { RowLine } from "./row-line.tsx";
import { LandingCard } from "./landing-card.tsx";
import { Section } from "./section.tsx";
import { Setting } from "./setting.tsx";
import { Entry } from "./transcript.tsx";

/// The one renderer of a row: its shape picks the organism, so a unit that publishes a new kind of row needs no change here. A card is a decision card, a form a
/// composer, a setting its row, an account its card, a landing its card, a requirement its line, a session a session's row in an ask (a line with its landing drawn under it), an agent its rail row, a digest the since-you-left row, an item a line with no state mark, a fact its label and value on one line, a well its text as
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
    case "Providers": return <ProviderList row={row} />;
    case "Account": return <AccountCard row={row} press={press} />;
    case "Card": return <Box as="article" className="row" data={id}><DecisionCard row={row} press={press} /></Box>;
    case "Landing": return <Box as="article" className="row" data={id}><LandingCard row={row} press={press} /></Box>;
    case "Agent": return <AgentRow row={row} press={press} />;
    case "Requirement": return <RequirementRow row={row} />;
    case "Digest": return <Digest row={row} />;
    case "Session": return <Box as="article" className="row" data={id}><RowLine row={row} press={press} nested /></Box>;
    case "Fact": return <Box as="article" className="row" data={id}><FactRow row={row} press={press} /></Box>;
    case "Item": return <Box as="article" className="row" data={id}><RowLine row={row} press={press} item /></Box>;
    case "Well": return <Passage caption={row.detail ? show(row.detail) : undefined} text={show(row.title)} data={id} />;
    case "SaidTo": case "SaidAgent": case "Fold": case "Rule": return <Entry row={row} />;
    default: return <Box as="article" className="row" data={id}><RowLine row={row} press={press} /></Box>;
  }
}
