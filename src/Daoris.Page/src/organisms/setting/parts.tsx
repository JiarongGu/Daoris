import type { ReactNode } from "react";
import { Badge, Button, Empty, Loading, Text } from "@daoris/ui/foundation";
import { Switch } from "@daoris/ui/forms";
import { SettingsChoice, SettingsDraft, SettingsOrigins, SettingsRow, SettingsValue } from "@daoris/ui/preferences";
import type { Draft } from "../../core/press.ts";
import { change, choiceJson, draftState, heldBy, lockOf, plainJson, unfinished, valueLabel, type Editing, type SettingItem } from "../../core/settings.ts";
import type { Store } from "../../core/store.ts";
import { ui } from "../../core/translate.ts";
import { Box } from "../../atoms/box.tsx";
import { OperationFeedback, Outcome, Underway } from "../../molecules/press.tsx";
import { Value } from "./values.tsx";

/// What the page draws with its own controls, standing inside a component. Its sheets reach in here again, as they do in a document that is being read.
export function PageOwn({ children }: { children: ReactNode }) {
  return <Box data-page-slot="" layout="stack">{children}</Box>;
}

/// The last save, when it was of this setting in the scope that is open or in the one named. A save of the whole file names no setting.
type Saving = Editing & { setting?: string; scope?: string };
function lastSave({ store, view, setting, scope = view.selected.id }: Saving) {
  const operation = store.actions.operation("settings", "write"), sent = operation?.request.payload as Draft | undefined;
  return operation && sent?.key === setting && sent?.scope === scope ? operation : undefined;
}

/// What became of the last save of one setting, beside the setting itself.
export function Saved(saving: Saving) {
  if (saving.store.editor.pending(saving.setting, saving.scope)) return <Underway>{ui("settings.saving")}</Underway>;
  const words = lastSave(saving)?.reply?.outcome;
  return words && <Outcome words={words} />;
}

/// Why the last save of one setting was refused, under the setting.
export function Unsaved(saving: Saving) {
  const operation = lastSave(saving);
  return operation?.reply?.refusal && <OperationFeedback actions={saving.store.actions} operation={operation} />;
}

/// The one open draft, inside the setting it changes. `save` is for a draft whose save goes on to something, and says so on its button.
/// `removing` adds what else a reset takes along.
export function Editor({ store, view, blocked, save, removing, children }: Editing & { blocked?: string; save?: { label: string; run: () => void }; removing?: string; children: ReactNode }) {
  const { editor } = store, { draft, saving, now, reason } = draftState({ store, view }, blocked);
  return <SettingsDraft data-row="draft" busy={saving} blocked={reason} dirty={editor.dirty() && !draft.reset}
    onSave={save?.run ?? (() => void editor.save())} onDiscard={editor.discard}
    conflict={now === undefined ? undefined : { title: ui("settings.conflict"), now, onKeep: view.repairAtSource ? undefined : editor.keep }}
    labels={{ save: save?.label ?? ui("save"), saving: ui("settings.saving"), discard: ui(draft.reset ? "press.cancel" : "discard"), keep: ui("settings.keep"), now: ui("settings.now") }}>
    {draft.reset ? <Text>{ui("settings.remove", { file: view.selected.file })} {removing}</Text> : children}
  </SettingsDraft>;
}

export const weight: Record<string, "success" | "warning" | "danger" | undefined> = { allow: "success", ask: "warning", false: "danger" };

/// One setting where it is read. A choice applies at the press. Anything longer opens beside its own value. `form` edits it together with what belongs to it.
export function SettingRow({ store, view, item, raw, label = item.title, note, form, children }: Editing & {
  item: SettingItem; raw?: boolean; label?: string; note?: ReactNode; form?: { draft: Draft; reset: Draft; removing?: string; blocked?: string; body: ReactNode }; children?: ReactNode;
}) {
  const { editor, actions } = store, { row, leaf, choices, current, contributions, target } = item;
  const draft = actions.draft("settings"), opened = draft.scope === view.selected.id && draft.key === row.key && (draft.kind === "handing") === !!form;
  const lock = lockOf({ store, view }), held = heldBy({ store, view });
  const sent = editor.pending(row.key), chosen = sent && !sent.reset ? String(JSON.parse(sent.text)) : row.effective.value;
  const toggles = choices?.length === 2 && choices.every(c => c === "true" || c === "false");
  const reset = () => choices ? void editor.choose(row) : editor.begin(form?.reset ?? { ...change(view, row), reset: true });
  return <SettingsRow title={label} data-command={target} locked={choices && lock} from={!raw && item.group !== "general" && current.from}
    note={raw ? <Text mono size="xs" tone="faint">{row.key} · {current.origin}</Text> : note}
    state={<Saved store={store} view={view} setting={row.key} />}
    control={<>
      {!opened && row.path && row.modified && <Button size="sm" variant="ghost" disabledReason={choices ? lock : held}
        aria-label={ui("settings.reset") + " " + label} onClick={reset}>{ui("settings.reset")}</Button>}
      {!row.path ? <Badge icon="lock" variant="outline">{ui("settings.readOnly")}</Badge>
        : toggles ? <Switch aria-label={label} checked={chosen === "true"} disabled={!!lock} onCheckedChange={on => void editor.choose(row, String(on))} />
        : choices ? <SettingsChoice label={label} value={chosen} locked={lock} onChange={value => void editor.choose(row, choiceJson(value))}
          options={choices.map(value => ({ value, label: valueLabel(leaf, value), tone: leaf.includes("doors.") ? weight[value] : undefined }))} />
        : !opened && <Button size="sm" disabledReason={held} aria-label={ui("settings.edit") + " " + label}
          onClick={() => editor.begin(form?.draft ?? change(view, row, row.json == null ? undefined : plainJson(row.json)))}>{ui("settings.edit")}</Button>}
    </>}>
    {opened ? form ? <Editor store={store} view={view} blocked={form.blocked} removing={form.removing}>{form.body}</Editor> : <Editor store={store} view={view} blocked={unfinished(leaf, draft.text)}>
      <Value store={store} view={view} leaf={leaf} title={label} text={draft.text} edit={text => editor.edit({ text })} />
    </Editor> : (!choices || !row.path) && <SettingsValue lines={raw ? undefined : 3}>{current.value}</SettingsValue>}
    <Unsaved store={store} view={view} setting={row.key} />
    {children}
    {raw && <SettingsOrigins items={contributions} />}
  </SettingsRow>;
}

export const Waiting = () => <Loading label={ui("loading")} />;

/// Nothing here, and whether that is because of the words being looked for.
export function Nothing({ store, query, children }: { store: Store; query: string; children?: string }) {
  return query.trim() ? <Empty art="search" title={ui("noResults")} actions={<Button size="sm" onClick={() => store.actions.edit("settingsSearch", { text: "" })}>{ui("settings.clear")}</Button>} />
    : <Empty size="line" title={children ?? ui("noResults")} />;
}
