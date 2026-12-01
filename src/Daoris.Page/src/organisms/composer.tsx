import { useState } from "react";
import type { Key } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { useFolderPicker } from "../core/dialogs.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { RowActs } from "../molecules/row-acts.tsx";

/// What each composer row takes: the one of its children to pick (named by the payload key it fills), the words to type, and whether a folder is chosen in
/// Shenora's dialog. The host's row says which acts it offers and judges every press; this only lays out where the owner's words are written.
const forms: Record<string, { pick?: { key: string; label: Key }; fields: { key: string; label: Key; lines?: number }[]; folder?: boolean }> = {
  "composer/ask": { pick: { key: "repo", label: "composer.repository" }, fields: [{ key: "words", label: "composer.words", lines: 5 }] },
  "composer/repository": { folder: true, fields: [{ key: "name", label: "composer.name" }] },
  "composer/account": { pick: { key: "agent", label: "composer.agent" }, fields: [{ key: "name", label: "composer.name" }] },
};

/// One choice among a composer's children, a button that stays pressed while it is the pick.
function Choice({ id, current, onPick }: { id: string; current: string | undefined; onPick: (value: string) => void }) {
  const row = useRow(id);
  if (!row) return null;
  const picked = current === id;   // the pick is the row's id; its title is only what is shown
  return <Button kind={picked ? "primary" : "quiet"} aria-pressed={picked} onClick={() => onPick(id)}>{show(row.title)}</Button>;
}

/// A composer: a heading from its row, what to pick from, the words to write and the row's act, which sends them as the press's payload.
export function Composer({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  const folders = useFolderPicker();
  const [values, setValues] = useState<Record<string, string>>({});
  const form = forms[id];
  if (!row || !form) return null;
  const set = (key: string, value: string) => setValues((was) => ({ ...was, [key]: value }));
  return (
    <Box as="section" className="composer" label={show(row.title)}>
      <Heading level={3}>{show(row.title)}</Heading>
      {form.pick ? (
        <Box className="choices" label={ui(form.pick.label)}>
          {row.children.length === 0 ? <Text tone="muted">{ui("composer.nothing-to-pick")}</Text> : null}
          {row.children.map((child) => <Choice key={child} id={child} current={values[form.pick!.key]} onPick={(v) => set(form.pick!.key, v)} />)}
        </Box>
      ) : null}
      {form.folder && folders.can ? (
        <Box className="choices">
          <Button onClick={async () => { const chosen = await folders.pick(); if (chosen) set("path", chosen); }}>{ui("composer.choose-folder")}</Button>
          {values["path"] ? <Text tone="muted">{values["path"]}</Text> : null}
        </Box>
      ) : null}
      {form.fields.map((f) => <Field key={f.key} label={ui(f.label)} value={values[f.key] ?? ""} lines={f.lines} onChange={(v) => set(f.key, v)} />)}
      <RowActs row={row} press={press} payload={() => values} done={() => setValues({})} />
    </Box>
  );
}
