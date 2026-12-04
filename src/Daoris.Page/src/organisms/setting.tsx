import { useState } from "react";
import type { Row } from "../gen/contract.ts";
import { say, show } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Field } from "../atoms/field.tsx";
import { Time } from "../atoms/time.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import { RowActs, sendAct } from "../molecules/row-acts.tsx";
import { SettingRow } from "../molecules/setting-row.tsx";

/// A setting on its thing: its label, where its value comes from (and its time where it has one, a rule's last use, drawn by the time atom in the reader's own
/// time), and its control as its form says. A form of lines is a box that starts from what the setting
/// holds and sends with *Set*; one of no lines is its options as chips, and a chip pressed sends at once. *Set* and the row's other acts (*Clear*) are the row's
/// acts; the unit judges every press, and one note under the row says a refusal, whichever press it came from.
export function Setting({ row, press }: { row: Row; press: Press }) {
  const [words, setWords] = useState<string | null>(null);
  const refusal = useState("");
  const form = row.form;
  // A setting with no form is a fact to read (its value and where it comes from), with the acts the row offers: never an empty group.
  if (!form) return <SettingRow label={show(row.title)} hint={row.detail ? <>{show(row.detail)}{row.since ? <> <Time iso={row.since} /></> : null}</> : undefined} data={row.id}
    control={<RowActs row={row} press={press} primary={false} refusal={refusal} />} note={<Note tone="fail">{refusal[0]}</Note>} />;
  const typed = words ?? form.initial ?? "";
  const picks = form.lines === 0 && form.pickLabel;
  const control = picks
    ? <Pick label={say(form.pickLabel!)} ids={row.children} picked={form.initial ?? undefined} onPick={(id) => void sendAct(row, press, form.send.verb, { [form.field]: id }, refusal[1])} />
    : <Field label={say(form.fieldLabel)} value={typed} lines={form.lines} onChange={setWords} />;
  return (
    <SettingRow label={show(row.title)} hint={row.detail ? <>{show(row.detail)}{row.since ? <> <Time iso={row.since} /></> : null}</> : undefined} data={row.id}
      control={<>{control}<RowActs row={row} press={press} primary={false} acts={picks ? row.acts : [form.send, ...row.acts]} refusal={refusal}
        payload={() => ({ [form.field]: typed })} done={(_, act) => { if (act === form.send) setWords(null); }} /></>}
      note={<Note tone="fail">{refusal[0]}</Note>} />
  );
}
