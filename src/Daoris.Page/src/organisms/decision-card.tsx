import { useRef, useState } from "react";
import type { Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { toast } from "../core/toasts.ts";
import { useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Field } from "../atoms/field.tsx";
import { Link } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { reveal } from "../core/shown.ts";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { Note } from "../molecules/note.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Passage } from "../molecules/passage.tsx";
import "./decision-card.css";

/// The one anatomy of everything that needs the owner: who waits and since when, what is asked (its title a link where the row says what it opens), what each answer
/// does and where to look (the row's detail, as its unit wrote it), how it is known, and the acts the row offers, each a button named for its verb. One press
/// answers (the card then holds the focus); the card then settles to what was answered and leaves its section when the core removes it. A child well (what the asker asked to run, what Daoris put to a
/// holder) stands under the detail as wells stand everywhere: its caption above it, its text in it, scrolling inside. A card with a form (a permission ask's rule) draws its
/// field above the acts, starting from what the form holds; every press carries what it says. A row that moved under the press is refused with its words and the card is
/// drawn as it now stands.
export function DecisionCard({ row, press }: { row: Row; press: Press }) {
  const [answered, setAnswered] = useState<string | null>(null);
  const [typed, setTyped] = useState<string | null>(null);
  const here = useRef<HTMLElement>(null);
  const form = row.form;
  const title = show(row.title);
  return (
    <Card as="section" className={answered ? "decision-card settled" : "decision-card"} label={title} state={row.state} reference={here} focusable>
      <Box as="header" className="decision-head">
        <StateMark state={row.state} />
        {row.waitsOn ? <Text tone="soft">{show(row.waitsOn)}</Text> : null}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      <Heading level={3}>{row.opens ? <Link href={`#${row.opens}`}>{title}</Link> : title}</Heading>
      {row.detail ? <Paragraph lines>{show(row.detail)}</Paragraph> : null}
      {row.children.map((id) => <Held key={id} id={id} />)}
      <EvidenceLine evidence={row.evidence} />
      {answered ? <Note>{ui("decision.answered", { act: answered })}</Note> : (<>
        {form ? <Field label={say(form.fieldLabel)} value={typed ?? form.initial ?? ""} lines={form.lines} onChange={setTyped} /> : null}
        <RowActs row={row} press={press} payload={form ? () => ({ [form.field]: typed ?? form.initial ?? "" }) : undefined}
          done={(_, act) => { const said = say(act.tip ?? act.label); setAnswered(said); here.current?.focus(); toast("ok", ui("decision.sent", { act: said })); }} />
      </>)}
    </Card>
  );
}

/// A child line of the card, drawn as its words (a holder tried, each said in the reader's language), or a child well: its detail the
/// caption, its title the text it holds. A child of any other shape is not the card's.
function Held({ id }: { id: string }) {
  const child = useRow(id);
  if (child?.shape === "Line") return <Paragraph>{show(child.title)}</Paragraph>;
  if (child?.shape === "Fact" && child.opens)   // the rule this answer made: its link opens Permissions at it, open, in view and marked (the one rule for what an act made)
    return <Paragraph>{show(child.title)} <Link href={`#${child.opens}`} onClick={() => { if (child.subject) reveal(child.subject); }}>{ui("decision.rule")}</Link></Paragraph>;
  if (child?.shape !== "Well") return null;
  return <Passage caption={child.detail ? show(child.detail) : undefined} text={show(child.title)} data={id} />;
}
