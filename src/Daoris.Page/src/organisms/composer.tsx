import { useState, type KeyboardEvent } from "react";
import type { Act } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { useFolderPicker } from "../core/dialogs.ts";
import { toast } from "../core/toasts.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import "./composer.css";

/// One box that takes the owner's words, laid out as the row's form says: the field its words fill (with its label and how many lines it grows to), a row under it
/// with the one of the row's children to pick (named by the payload key it fills) as chips, a folder press where the row takes a folder, and the form's act as the
/// send press. The row's unit judges every press; this only lays out where the owner's words are written. Enter sends and Shift+Enter breaks a line; a key pressed
/// while a composition (an input method's) is open never sends. A refusal is said under the box and the words stay; accepted, the box clears.
export function Composer({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  const folders = useFolderPicker();
  const [values, setValues] = useState<Record<string, string>>({});
  const [refusal, setRefusal] = useState("");
  const form = row?.form;
  if (!row || !form) return null;
  const set = (key: string, value: string) => setValues((was) => ({ ...was, [key]: value }));
  const words = values[form.field] ?? form.initial ?? "";
  const send = async (act: Act = form.send, level?: string) => {
    try {
      const reply = await press(row.id, act.verb, row.version, { ...values, [form.field]: words, ...(level ? { level } : {}) });
      setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
      if (!reply.refusal) { setValues({}); toast("ok", ui("composer.sent", { act: say(act.label) })); }
    } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
  };
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== "Enter" || e.shiftKey || e.nativeEvent.isComposing || e.keyCode === 229) return;
    e.preventDefault();
    void send();
  };
  const folder = form.folder;
  return (
    <Box as="section" className="composer" label={show(row.title)}>
      <Field bare label={say(form.fieldLabel)} value={words} lines={form.lines} onChange={(v) => set(form.field, v)} onKeyDown={onKeyDown} />
      <Box className="composer-row">
        {form.pick && form.pickLabel ? <Pick label={say(form.pickLabel)} ids={row.children} picked={values[form.pick]} onPick={(v) => set(form.pick!, v)} /> : null}
        {folder && folders.can ? (
          <>
            <Button size="sm" onClick={async () => { const chosen = await folders.pick(); if (chosen) set(folder, chosen); }}>{ui("composer.choose-folder")}</Button>
            {values[folder] ? <Text tone="faint">{values[folder]}</Text> : null}
          </>
        ) : null}
        <Box className="composer-send">
          {form.urgent ? <ActButton act={form.urgent} primary={false} press={() => send(form.urgent, "now")} /> : null}
          <ActButton act={form.send} primary press={() => send()} />
        </Box>
      </Box>
      <RowActs row={row} press={press} primary={false} />
      <Note tone="fail">{refusal}</Note>
    </Box>
  );
}
