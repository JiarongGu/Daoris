import { useState } from "react";
import type { Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Field } from "../atoms/field.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { SettingRow } from "../molecules/setting-row.tsx";

/// A setting on its thing: its label, where its value comes from, and its control as its form says. A form of lines is a box that starts from what the setting
/// holds and sends with *Set*; one of no lines is its options as chips, and a chip pressed sends at once. The row's other acts (*Clear*) stand beside them. The
/// unit judges every press; a refusal is said under the row, and an accepted one shows the value as it now stands.
export function Setting({ row, press }: { row: Row; press: Press }) {
  const [words, setWords] = useState<string | null>(null);
  const [refusal, setRefusal] = useState("");
  const form = row.form;
  if (!form) return null;
  const send = async (value: string) => {
    try {
      const reply = await press(row.id, form.send.verb, row.version, { [form.field]: value });
      setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
      if (!reply.refusal) setWords(null);
    } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
  };
  const typed = words ?? form.initial ?? "";
  const control = form.lines === 0 && form.pickLabel
    ? <Pick label={say(form.pickLabel)} ids={row.children} picked={form.initial ?? undefined} onPick={(id) => void send(id)} />
    : <><Field label={say(form.fieldLabel)} value={typed} lines={form.lines} onChange={setWords} /><ActButton act={form.send} primary={false} press={() => send(typed)} /></>;
  return (
    <SettingRow label={show(row.title)} hint={row.detail ? show(row.detail) : undefined} data={row.id}
      control={<>{control}<RowActs row={row} press={press} primary={false} /></>} note={<Note tone="fail">{refusal}</Note>} />
  );
}
