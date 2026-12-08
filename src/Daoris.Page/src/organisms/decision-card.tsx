import { useRef, useState, type KeyboardEvent } from "react";
import type { RowAction, PressReply, Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { toast } from "../core/toasts.ts";
import { useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Field } from "../atoms/field.tsx";
import { Link } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { Note } from "../molecules/note.tsx";
import { RowActs, sendAct } from "../molecules/row-acts.tsx";
import { DeadlineChip } from "../molecules/deadline-chip.tsx";
import { composing } from "../core/keys.ts";
import { declineAnswer, firstAnswer } from "../core/answers.ts";
import { StateMark } from "../molecules/state-mark.tsx";
import { Passage } from "../molecules/passage.tsx";
import "./decision-card.css";

/// The one anatomy of everything that needs the owner: the headline (a link where the row says what it opens) with, at its end, when an ask nobody answers is denied,
/// what is asked in the well under it (what the asker asked to run, whole, scrolling inside), where it waits and what each answer does where its unit says so, and the
/// acts the row offers, each a button named for its verb. A card with a form (a permission ask's rule) puts its field, labelled, at the head of each menu of the acts, starting
/// from what the form holds; every press carries what it says. One press answers (the card then holds the focus); the card settles to what was answered and leaves its section
/// when the core removes it. With the focus in the card (not in a menu or a field), Enter gives the first answer, the limited one, and Escape declines: never a standing rule by a key.
/// A row that moved under the press is refused with its words and the card is drawn as it now stands.
export function DecisionCard({ row, press }: { row: Row; press: Press }) {
  const [answered, setAnswered] = useState<string | null>(null);
  const [typed, setTyped] = useState<string | null>(null);
  const refusal = useState("");
  const here = useRef<HTMLElement>(null);
  const form = row.form;
  const title = show(row.title);
  const payload = form ? () => ({ [form.field]: typed ?? form.initial ?? "" }) : undefined;
  const done = (_: PressReply, act: RowAction) => { const said = say(act.label); setAnswered(said); here.current?.focus(); toast("ok", ui("decision.sent", { act: said })); };
  const sending = useRef(false);   // one answer per card: a key or a click while one is on its way is not sent
  const answer = async (act: RowAction | undefined) => {
    if (!act || sending.current) return;
    sending.current = true;
    const reply = await sendAct(row, press, act.verb, payload?.(), refusal[1]);
    if (reply) done(reply, act);
    else sending.current = false;   // refused: the card stands and may be answered again
  };
  const keys = (e: KeyboardEvent) => {
    const at = e.target as Element;
    if (answered || e.repeat || e.defaultPrevented || composing(e.nativeEvent) || at.closest("[role=menu], input, textarea")) return;
    if (e.key === "Escape") void answer(declineAnswer(row.acts));
    else if (e.key === "Enter" && !at.closest("button, a")) void answer(firstAnswer(row.acts));
  };
  return (
    <Card as="section" className={answered ? "decision-card settled" : "decision-card"} label={title} state={row.state} reference={here} focusable onKeyDown={keys}>
      <Box as="header" className="decision-head">
        <StateMark state={row.state} quiet />
        <Heading level={3}>{row.opens ? <Link href={`#${row.opens}`}>{title}</Link> : title}</Heading>
        {answered ? null : row.class === "denied" && row.deadline ? <DeadlineChip iso={row.deadline} /> : row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      {row.waitsOn ? <Text tone="soft">{show(row.waitsOn)}</Text> : null}
      {row.detail ? <Paragraph lines>{show(row.detail)}</Paragraph> : null}
      {row.children.map((id) => <Held key={id} id={id} />)}
      <EvidenceLine evidence={row.evidence} />
      {answered ? <Note>{ui("decision.answered", { act: answered })}</Note>
        : <RowActs row={row} press={press} answer={answer} refusal={refusal}
          menuHead={form ? <><Text tone="faint">{say(form.fieldLabel)}</Text><Field label={say(form.fieldLabel)} value={typed ?? form.initial ?? ""} lines={form.lines} onChange={setTyped} /></> : undefined} />}
      {answered ? null : <Note tone="fail">{refusal[0]}</Note>}
    </Card>
  );
}

/// A child line of the card, drawn as its words (a holder tried, each said in the reader's language), or a child well: its detail the
/// caption, its title the text it holds. A child of any other shape is not the card's.
function Held({ id }: { id: string }) {
  const child = useRow(id);
  if (child?.shape === "Inline") return <Paragraph>{show(child.title)}</Paragraph>;
  if (child?.shape !== "Well") return null;
  return <Passage caption={child.detail ? show(child.detail) : undefined} text={show(child.title)} data={id} />;
}
