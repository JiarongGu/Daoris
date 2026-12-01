import { useState, type KeyboardEvent } from "react";
import type { Act, Key } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { useFolderPicker } from "../core/dialogs.ts";
import { toast } from "../core/toasts.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import "./composer.css";

/// What each composer row takes beyond words: the one of its children to pick (named by the payload key it fills), the field the words go in, and whether a folder
/// is chosen in Shenora's dialog. The host's row says which acts it offers and judges every press; this only lays out where the owner's words are written. A row
/// not named here (a line the owner speaks into) takes words alone.
type Form = { pick?: { key: string; label: Key }; field: { key: string; label: Key; lines: number }; folder?: boolean };
const forms: Record<string, Form> = {
  "composer/ask": { pick: { key: "repo", label: "composer.repository" }, field: { key: "words", label: "composer.words", lines: 3 } },
  "composer/repository": { folder: true, field: { key: "name", label: "composer.name", lines: 1 } },
  "composer/account": { pick: { key: "agent", label: "composer.agent" }, field: { key: "name", label: "composer.name", lines: 1 } },
};
const speech: Form = { field: { key: "words", label: "composer.speak", lines: 3 } };

/// One box that takes the owner's words: the field, a row under it with the picks as chips (the repository, or who it goes to) and the row's act as the send press.
/// Enter sends and Shift+Enter breaks a line; a key pressed while a composition (an input method's) is open never sends. A refusal is said under the box and the
/// words stay; accepted, the box clears.
export function Composer({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  const folders = useFolderPicker();
  const [values, setValues] = useState<Record<string, string>>({});
  const [refusal, setRefusal] = useState("");
  if (!row) return null;
  const form = forms[id] ?? speech;
  const pick = form.pick;
  const set = (key: string, value: string) => setValues((was) => ({ ...was, [key]: value }));
  const send = async (act: Act) => {
    try {
      const reply = await press(row.id, act.verb, row.version, values);
      setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
      if (!reply.refusal) { setValues({}); toast("ok", ui("composer.sent", { act: say(act.label) })); }
    } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
  };
  const [first] = row.acts;
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== "Enter" || e.shiftKey || e.nativeEvent.isComposing || e.keyCode === 229 || !first) return;
    e.preventDefault();
    void send(first);
  };
  return (
    <Box as="section" className="composer" label={show(row.title)}>
      <Field bare label={ui(form.field.label)} value={values[form.field.key] ?? ""} lines={form.field.lines} onChange={(v) => set(form.field.key, v)} onKeyDown={onKeyDown} />
      <Box className="composer-row">
        {pick ? <Pick label={ui(pick.label)} ids={row.children} picked={values[pick.key]} onPick={(v) => set(pick.key, v)} /> : null}
        {form.folder && folders.can ? (
          <>
            <Button size="sm" onClick={async () => { const chosen = await folders.pick(); if (chosen) set("path", chosen); }}>{ui("composer.choose-folder")}</Button>
            {values["path"] ? <Text tone="faint">{values["path"]}</Text> : null}
          </>
        ) : null}
        <Box className="composer-send">{first ? <ActButton act={first} primary press={() => send(first)} /> : null}</Box>
      </Box>
      <Note tone="fail">{refusal}</Note>
    </Box>
  );
}
