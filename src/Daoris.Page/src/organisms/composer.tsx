import { useState, type KeyboardEvent } from "react";
import type { Act } from "../gen/contract.ts";
import { composing } from "../core/keys.ts";
import { say, show, ui } from "../core/translate.ts";
import { useFolderPicker } from "../core/dialogs.ts";
import { toast } from "../core/toasts.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import "./composer.css";

/// One box that takes the owner's words, laid out as the row's form says: the field its words fill (with its label and how many lines it grows to), a row under it
/// with the one of the row's children to pick (named by the payload key it fills) as chips, a folder press where the row takes a folder, and the form's act as the
/// send press, and any other act the row offers beside it (the account form's second home) sent with the same words through the same press and the same note. The row's unit judges every press; this only lays out where the owner's words are written. Enter sends and Shift+Enter breaks a line; a key pressed
/// while a composition (an input method's) is open never sends. A refusal is said under the box and the words stay; accepted, the box clears. A form of no lines
/// draws its title in place of a plain field (a secret's name), with when what it holds was set (its `since`) in the reader's own time. A form's secret is a masked
/// field after it, whose value is sent once and emptied however the send ends, so it never stays on the page; the browser's own eye shows it to the owner typing.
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
  // The one press of every act of this form, the send and the others alike: a refusal is the one note. An act that takes the owner's words (the send, the urgent send, an account's second home) carries them and, accepted, clears them with the old refusal; any other act of the row (finish, stop) carries none and leaves them.
  const submit = async (act: Act) => {
    const takes = act.needs || act === form.send || act === form.urgent;
    try {
      const reply = await press(row.id, act.verb, row.version, takes ? { ...values, [form.field]: words } : undefined);
      setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
      if (!reply.refusal && takes) { setValues({}); toast("ok", ui("composer.sent", { act: say(act.label) })); }
    } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
    finally { if (takes && form.secret) set(form.secret, ""); }
  };
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== "Enter" || e.shiftKey || composing(e.nativeEvent)) return;
    e.preventDefault();
    void submit(form.send);
  };
  const folder = form.folder;
  return (
    <Box as="section" className="composer" label={show(row.title)}>
      {form.lines > 0 ? <Field bare label={say(form.fieldLabel)} value={words} lines={form.lines} onChange={(v) => set(form.field, v)} onKeyDown={onKeyDown} /> : (
        <Box className="composer-head">
          <Text>{show(row.title)}</Text>
          {row.since ? <Text tone="faint">{ui("composer.set")} <Time iso={row.since} brief /></Text> : null}
        </Box>
      )}
      {form.secret && form.secretLabel ? <Field bare secret label={say(form.secretLabel)} value={values[form.secret] ?? ""} onChange={(v) => set(form.secret!, v)} onKeyDown={onKeyDown} /> : null}
      <Box className="composer-row">
        {form.pick && form.pickLabel ? <Pick label={say(form.pickLabel)} ids={row.children} picked={values[form.pick]} onPick={(v) => set(form.pick!, v)} /> : null}
        {folder && folders.can ? (
          <>
            <Button size="sm" onClick={async () => { const chosen = await folders.pick(); if (chosen) set(folder, chosen); }}>{ui("composer.choose-folder")}</Button>
            {values[folder] ? <Text tone="faint">{values[folder]}</Text> : null}
          </>
        ) : null}
        <Box className="composer-send">
          {row.acts.map((act) => <ActButton key={act.verb} act={act} primary={false} press={() => submit(act)} />)}
          {form.urgent ? <ActButton act={form.urgent} primary={false} press={() => submit(form.urgent!)} /> : null}
          <ActButton act={form.send} primary press={() => submit(form.send)} />
        </Box>
      </Box>
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
      <Note tone="fail">{refusal}</Note>
    </Box>
  );
}
