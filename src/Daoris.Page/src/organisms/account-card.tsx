import { useContext, useState } from "react";
import type { Act, Row } from "../gen/contract.ts";
import { AccountFilter, accountKept, isNext } from "../core/accounts.ts";
import { say, show, ui } from "../core/translate.ts";
import { useKind, useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Chip } from "../atoms/chip.tsx";
import { Field } from "../atoms/field.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Heading } from "../atoms/text.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { EntryLine } from "../molecules/entry-line.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { Note } from "../molecules/note.tsx";
import { PhaseList } from "../molecules/phase-list.tsx";
import { sendAct } from "../molecules/row-acts.tsx";
import { FactRow } from "./fact-row.tsx";
import "./account-card.css";

/// What the account's usage read last said, under its name: who it is signed in as (where the owner's own name stands over it), the plan, then each window with its share
/// and reset (a fact the unit names among its children); how long ago it was read stands on the line and is not drawn again. The name row is the heading's, not a line here.
function Read({ id, press }: { id: string; press: Press }) {
  const row = useRow(id);
  return row?.shape === "Fact" && row.kind !== "name" && row.kind !== "age" ? <FactRow row={row} press={press} /> : null;
}

/// The name the card shows: the unit's name row (the owner's label, else who the account is signed in as), else the title, which is the provider's own words.
function useName(row: Row): { name: string; label: string } {
  const named = useKind(row.children, "name");
  const name = named?.detail ? show(named.detail) : show(row.title);
  return { name, label: named?.evidence.how === "said" ? name : "" };   // the owner's own label is said, who it is signed in as is read
}

/// A rename: the new name in a box, saved with the account's own *rename* press; empty goes back to who it is signed in as.
function Rename({ row, act, press, name, done }: { row: Row; act: Act; press: Press; name: string; done: () => void }) {
  const [label, setLabel] = useState(name);
  const [refusal, setRefusal] = useState("");
  const save = async (value: string) => { if (await sendAct(row, press, act.verb, { label: value }, setRefusal)) done(); };
  return (
    <Box className="account-rename">
      <Field label={ui("account.rename-label")} value={label} onChange={setLabel} focused onKeyDown={(e) => { if (e.key === "Enter") void save(label); if (e.key === "Escape") done(); }} />
      <Box className="row-acts">
        <Button size="sm" onClick={() => void save(label)}>{ui("account.rename-save")}</Button>
        <Button size="sm" onClick={() => void save("")}>{ui("account.rename-clear")}</Button>
        <Button size="sm" onClick={done}>{ui("account.rename-cancel")}</Button>
      </Box>
      <Note tone="fail">{refusal}</Note>
    </Box>
  );
}

/// An act the unit marks as one to confirm and words (the *remove* act): its sentence says what is deleted, and only the act's own button, pressed again, does it.
function Confirm({ row, act, press, done, tell }: { row: Row; act: Act; press: Press; done: () => void; tell: (words: string) => void }) {
  return (
    <Box className="account-confirm" role="alert">
      <Note tone="fail">{say(act.tip!)}</Note>
      <Box className="row-acts">
        <Button size="sm" variant="primary" onClick={() => void sendAct(row, press, act.verb, undefined, tell).then((reply) => { if (!reply) done(); })}>{say(act.label)}</Button>
        <Button size="sm" onClick={done}>{ui("account.confirm-cancel")}</Button>
      </Box>
    </Box>
  );
}

/// The key of an account signed in by one, taken again on its card (its unit's form): masked, sent with the form's own act (the card's one Sign in), never shown back,
/// starting empty and emptied however the send ends.
function KeyForm({ row, press, tell }: { row: Row; press: Press; tell: (words: string) => void }) {
  const form = row.form!;
  const [key, setKey] = useState("");
  const send = async () => { try { await sendAct(row, press, form.send.verb, { [form.field]: key }, tell); } finally { setKey(""); } };
  return (
    <Box className="account-key">
      <Field confidential label={say(form.fieldLabel)} value={key} onChange={setKey} onKeyDown={(e) => { if (e.key === "Enter") void send(); }} />
      <ActButton act={form.send} primary press={send} />
    </Box>
  );
}

/// An account as its unit states it: its name (the owner's, else who it is signed in as, else its provider's), where it stands (ready, limited until a time, signed out,
/// switched off, not installed with where to install it) with what it waits on, the steps of a sign-in while one runs
/// or the one that failed, how it is known, and the acts it offers (sign in or sign in again, switch off or on, remove after its own confirm, rename). A signed-out account waits on the owner and is never
/// drawn as a fault. Drawn again in place as its steps change.
export function AccountCard({ row, press }: { row: Row; press: Press }) {
  const { name, label } = useName(row);
  const [renaming, setRenaming] = useState<Act | null>(null);   // the act that takes the owner's words (the unit's rename), drawn as a box here
  const [said, tell] = useState("");
  const [asking, setAsking] = useState<Act | null>(null);   // the act to confirm (the unit's remove), whose sentence stands under the acts until it is pressed again
  const query = useContext(AccountFilter);
  const plan = useKind(row.children, "plan");
  if (!accountKept({ name, provider: show(row.title), plan: plan ? show(plan.title) : "" }, query)) return null;
  return (
    <Card as="section" className="entry-card account-card" label={name} state={row.state} data={row.id}>
      <Disclosure open={row.class === "fold-open"} summary={<EntryLine row={row} name={<Box className="entry-title"><Heading level={3} title={name}>{name}</Heading>{isNext(row) ? <Box className="account-next" title={ui("account.next-tip")}><Chip>{ui("account.next")}</Chip></Box> : null}</Box>} sub={show(row.title)} slots />}>
      <Box className="account-detail"><MetaLine items={[row.detail ? show(row.detail) : null, row.waitsOn ? show(row.waitsOn) : null]} /></Box>
      <Box className="account-read">{row.children.map((id) => <Read key={id} id={id} press={press} />)}</Box>
      <PhaseList ids={row.children} label={ui("account.signing-in", { name })} />
      <EvidenceLine evidence={row.evidence} />
      {row.form ? <KeyForm row={row} press={press} tell={tell} /> : null}
      <Box className="row-acts">
        {row.acts.map((act) => act.needs
          ? <Button key={act.verb} size="sm" onClick={() => setRenaming(act)}>{say(act.label)}</Button>
          : act.confirm && act.tip
          ? <Button key={act.verb} size="sm" onClick={() => setAsking(act)}>{say(act.label)}</Button>
          : <ActButton key={act.verb} act={act} primary={false} press={async () => { await sendAct(row, press, act.verb, undefined, tell); }} />)}
      </Box>
      <Note tone="fail">{said}</Note>
      {asking ? <Confirm row={row} act={asking} press={press} done={() => setAsking(null)} tell={tell} /> : null}
      {renaming ? <Rename row={row} act={renaming} press={press} name={label} done={() => setRenaming(null)} /> : null}
      </Disclosure>
    </Card>
  );
}
