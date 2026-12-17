import { useState } from "react";
import type { SettingsView } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { choiceJson, diskValue, optionLabel, scopeKind, scopeKinds, scopeName, sourceText, type Setting } from "../core/settings.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Tabs } from "../molecules/tabs.tsx";
import { Feedback } from "../molecules/press.tsx";

export function ScopeTabs({ store, view, children }: {
  store: Store; view: SettingsView; children: React.ReactNode;
}) {
  const [creating, create] = useState<string>();
  const [name, rename] = useState("");
  const kind = creating ?? scopeKind(view.scope);
  const members = (at: string) => view.scopes.filter(s => scopeKind(s) === at);
  const scopes = members(kind);
  const workspaces = members("workspaces").filter(s => !s.endsWith(".grants"));
  const choose = (scope: string) => {
    create(undefined);
    rename("");
    void store.inspect(scope);
  };
  const open = () => { if (name.trim()) choose(kind + "/" + name.trim()); };
  return <>
    <Tabs panel="scope" label={ui("settings.scope")} value={kind} options={scopeKinds} display={scopeName}
      choose={tab => {
        const first = members(tab)[0];
        rename("");
        if (first) choose(first); else create(tab);
      }} />
    <Box role="tabpanel" id="scope" aria-labelledby={"scope-" + kind} layout="stack">
      <Box layout="toolbar">
        {!creating && scopes.length > 0 && (kind !== "machine" || scopes.length > 1) &&
          <Choice label={ui("settings.scope")} options={scopes} display={scopeName}
            value={view.scope} edit={choose} />}
        {!creating && (kind === "repositories" || kind === "rooms") && workspaces.length > 0 &&
          <Choice label={ui("workspace")} options={["", ...workspaces]}
            display={s => s ? s.slice(11) : ui("settings.automatic")}
            value={view.workspace ? "workspaces/" + view.workspace : ""}
            edit={s => void store.inspect(view.scope, s ? s.slice(11) : undefined)} />}
        {!creating && kind !== "machine" &&
          <Button onClick={() => create(kind)}>{ui("settings.new")}</Button>}
      </Box>
      {creating ? <Box layout="toolbar">
        <Field label={ui("settings.name")} value={name} edit={rename} submit={open} />
        <Button disabled={!name.trim()} onClick={open}>{ui("settings.open")}</Button>
        <Button onClick={() => create(undefined)}>{ui("discard")}</Button>
      </Box> : children}
    </Box>
  </>;
}

export function SettingDraft({ store, view, item, close }: {
  store: Store; view: SettingsView; item?: Setting; close: () => void;
}) {
  const { actions } = store;
  const draft = actions.draft("settings");
  const busy = actions.busy("settings", "write");
  const conflict = draft.replaces !== view.hash;
  const newer = conflict && diskValue(view, draft.path);
  const edit = (text: string) => actions.edit("settings", { text });
  if (!draft.scope) return null;
  if (draft.scope !== view.scope) return <Box layout="toolbar">
    <Text tone="warning">{ui("settings.draft")}</Text>
    <Button onClick={() => void store.inspect(draft.scope)}>{scopeName(draft.scope)}</Button>
  </Box>;
  return <Box layout="panel" tone="accent" data="draft">
    <Text tone="strong">{ui("settings.draft")} · {item?.title ?? draft.key ?? scopeName(view.scope)}</Text>
    {draft.reset ? <Text>{ui("settings.remove")}</Text>
      : item?.choices ? <Choice label={item.title} options={item.choices} display={optionLabel}
        value={String(JSON.parse(draft.text))} edit={value => edit(choiceJson(item.row.key, value))} />
      : <>
        <Text tone="muted">{ui(draft.path ? "settings.json" : "settings.file")}</Text>
        <Field multiline lines={draft.path ? 3 : 9} label={draft.path ? ui("settings.json") : ui("settings.file")} value={draft.text} edit={edit} />
      </>}
    {conflict && <Box layout="stack" fill="warning" padding="compact" role="alert">
      <Text tone="notice">{ui("settings.conflict")}</Text>
      {newer && <Text tone="strong">{ui("settings.currentValue")} · {newer}</Text>}
      <Text tone="strong">{ui(view.hash ? "settings.disk" : "settings.missing")}</Text>
      <Paragraph lines>{view.text}</Paragraph>
      <Button disabled={busy} onClick={() => actions.edit("settings", { replaces: view.hash, source: sourceText(view) })}>
        {ui(draft.path ? "settings.rebase" : "settings.replace")}
      </Button>
    </Box>}
    <Box layout="actions">
      <Button disabled={busy} onClick={close}>{ui("discard")}</Button>
      <Button variant="primary" disabled={busy || conflict || !store.read().status?.ready}
        onClick={() => void actions.run("settings", store.read().rows.get("settings")!.version, "write")}>{ui("save")}</Button>
    </Box>
    <Feedback actions={actions} row="settings" names={["write"]} />
  </Box>;
}
