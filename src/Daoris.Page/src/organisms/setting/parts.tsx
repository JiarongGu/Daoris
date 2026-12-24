import type { ReactNode } from "react";
import { Badge, Button, Callout, Empty, InlineMessage, Loading, Spinner, Text } from "@daoris/ui/foundation";
import { Switch } from "@daoris/ui/forms";
import { SettingsChoice, SettingsDraft, SettingsOrigins, SettingsRow, SettingsValue } from "@daoris/ui/preferences";
import { canRetry, type Actions, type Draft, type Operation } from "../../core/press.ts";
import { change, choiceJson, draftState, heldBy, lockOf, plainJson, unfinished, valueLabel, type Editing, type SettingItem } from "../../core/settings.ts";
import type { Store } from "../../core/store.ts";
import { pressLabel, say, ui } from "../../core/translate.ts";
import { Box } from "../../atoms/box.tsx";
import { Value } from "./values.tsx";

/// What the page draws with its own controls, standing inside a component. Its sheets reach in here again, as they do in a document that is being read.
export function PageOwn({ children }: { children: ReactNode }) {
  return <Box data-page-slot="" layout="stack">{children}</Box>;
}

/// What the host said to a press that did not simply go through, with what can still be done about it. Nothing is said of one that did.
export function Told({ actions, operation }: { actions: Actions; operation?: Operation }) {
  if (!operation || operation.reply && !operation.reply.refusal && !operation.reply.outcome) return null;
  const { reply, request: { verb, operationId } } = operation;
  if (!reply) return <InlineMessage icon={<Spinner size={14} />}>{pressLabel(verb)} · {ui("views.pending")}</InlineMessage>;
  if (!reply.refusal) return <InlineMessage>{say(reply.outcome!)}</InlineMessage>;
  return <Callout live tone="warning" title={pressLabel(verb)} actions={canRetry(operation) && <>
    <Button size="sm" onClick={() => void actions.retry(operationId)}>{ui("retry")}</Button>
    <Button size="sm" variant="ghost" onClick={() => actions.discard(operationId)}>{ui("discard")}</Button>
  </>}>{say(reply.refusal.words)} {reply.refusal.text}</Callout>;
}

export const Heard = ({ actions, row, names }: { actions: Actions; row: string; names: string[] }) =>
  <>{names.map(name => <Told key={name} actions={actions} operation={actions.operation(row, name)} />)}</>;

/// The last save, when it was of this setting in the scope that is open or in the one named. A save of the whole file names no setting.
type Saving = Editing & { setting?: string; scope?: string };
function lastSave({ store, view, setting, scope = view.selected.id }: Saving) {
  const operation = store.actions.operation("settings", "write"), sent = operation?.request.payload as Draft | undefined;
  return operation && sent?.key === setting && sent?.scope === scope ? operation : undefined;
}

/// What became of the last save of one setting, beside the setting itself.
export function Saved(saving: Saving) {
  if (saving.store.editor.pending(saving.setting, saving.scope)) return <InlineMessage icon={<Spinner size={13} />}>{ui("settings.saving")}</InlineMessage>;
  const words = lastSave(saving)?.reply?.outcome;
  return words && <InlineMessage tone={words.key === "settings.saved" ? "success" : "warning"}>{say(words)}</InlineMessage>;
}

/// Why the last save of one setting was refused, under the setting.
export function Unsaved(saving: Saving) {
  const operation = lastSave(saving);
  return operation?.reply?.refusal && <Told actions={saving.store.actions} operation={operation} />;
}

/// The one open draft, inside the setting it changes. `save` is for a draft whose save goes on to something, and says so on its button.
export function Editor({ store, view, blocked, save, children }: Editing & { blocked?: string; save?: { label: string; run: () => void }; children: ReactNode }) {
  const { editor } = store, { draft, saving, now, reason } = draftState({ store, view }, blocked);
  return <SettingsDraft data-row="draft" busy={saving} blocked={reason} dirty={editor.dirty() && !draft.reset}
    onSave={save?.run ?? (() => void editor.save())} onDiscard={editor.discard}
    conflict={now === undefined ? undefined : { title: ui("settings.conflict"), now, onKeep: view.repairAtSource ? undefined : editor.keep }}
    labels={{ save: save?.label ?? ui("save"), saving: ui("settings.saving"), discard: ui(draft.reset ? "press.cancel" : "discard"), keep: ui("settings.keep"), now: ui("settings.now") }}>
    {draft.reset ? <Text>{ui("settings.remove", { file: view.selected.file })}</Text> : children}
  </SettingsDraft>;
}

const weight: Record<string, "success" | "warning" | "danger" | undefined> = { allow: "success", ask: "warning", false: "danger" };

/// One setting where it is read. A choice applies at the press. Anything longer opens beside its own value.
export function SettingRow({ store, view, item, raw, label = item.title, note, children }: Editing & {
  item: SettingItem; raw?: boolean; label?: string; note?: string; children?: ReactNode;
}) {
  const { editor, actions } = store, { row, leaf, choices, current, contributions, target } = item;
  const draft = actions.draft("settings"), opened = draft.scope === view.selected.id && draft.key === row.key;
  const lock = lockOf({ store, view }), held = heldBy({ store, view });
  const sent = editor.pending(row.key), chosen = sent && !sent.reset ? String(JSON.parse(sent.text)) : row.effective.value;
  const toggles = choices?.length === 2 && choices.every(c => c === "true" || c === "false");
  const reset = () => choices ? void editor.choose(row) : editor.begin({ ...change(view, row), reset: true });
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
          onClick={() => editor.begin({ ...change(view, row, row.json == null ? undefined : plainJson(row.json)) })}>{ui("settings.edit")}</Button>}
    </>}>
    {opened ? <Editor store={store} view={view} blocked={unfinished(leaf, draft.text)}>
      <Value view={view} leaf={leaf} title={label} text={draft.text} edit={text => editor.edit({ text })} />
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
