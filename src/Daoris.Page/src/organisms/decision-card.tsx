import { useState } from "react";
import type { Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { toast } from "../core/toasts.ts";
import { useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { Fold } from "../molecules/fold.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { Note } from "../molecules/note.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Passage } from "../molecules/passage.tsx";
import "./decision-card.css";

/// The one anatomy of everything that needs the owner: who waits and since when, what is asked (its title a link where the row says what it opens), what each answer
/// does and where to look (the row's detail, as its unit wrote it), how it is known, and the acts the row offers, each a button named for its verb. One press
/// answers; the card then settles to what was answered and leaves its section when the core removes it. What Daoris put to a holder (a child of shape well) is folded under the detail, its summary the child's own words, opened only on a press. A row that moved under the press is refused with its words
/// and the card is drawn as it now stands.
export function DecisionCard({ row, press }: { row: Row; press: Press }) {
  const [answered, setAnswered] = useState<string | null>(null);
  const title = show(row.title);
  return (
    <Card as="section" className={answered ? "decision-card settled" : "decision-card"} label={title} state={row.state}>
      <Box as="header" className="decision-head">
        <StateMark state={row.state} />
        {row.waitsOn ? <Text tone="soft">{show(row.waitsOn)}</Text> : null}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      <Heading level={3}>{row.opens ? <Link href={`#${row.opens}`}>{title}</Link> : title}</Heading>
      {row.detail ? <Paragraph lines>{show(row.detail)}</Paragraph> : null}
      {row.children.map((id) => <Held key={id} id={id} />)}
      <EvidenceLine evidence={row.evidence} />
      {answered ? <Note>{ui("decision.answered", { act: answered })}</Note> : (
        <RowActs row={row} press={press} done={(_, act) => { setAnswered(say(act.label)); toast("ok", ui("decision.sent", { act: say(act.label) })); }} />
      )}
    </Card>
  );
}

/// A child line of the card, drawn as its words (a policy proposal's changes, each said in the reader's language), or a child well, folded: its title is the summary, its
/// detail the text it holds. A child of any other shape is not the card's.
function Held({ id }: { id: string }) {
  const child = useRow(id);
  if (child?.shape === "Line") return <Paragraph>{show(child.title)}</Paragraph>;
  if (!child || child.shape !== "Well" || !child.detail) return null;
  return <Fold summary={show(child.title)}><Passage text={show(child.detail)} data={id} /></Fold>;
}
