import { useMemo, useState } from "react";
import type { RoleCast, SettingsView } from "../gen/views.ts";
import type { Draft } from "../core/press.ts";
import type { Store } from "../core/store.ts";
import { change, choiceJson, matching, optionLabel, scopeLabel, scopeName, sourceText, type Setting } from "../core/settings.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Tabs } from "../molecules/tabs.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Casting, SavedCast, useCasting } from "../molecules/casting.tsx";
import { PermissionDraft } from "../molecules/permission-editor.tsx";

export function Roles({ view, store, start, query }: {
  view: SettingsView; store: Store; start?: (draft: Draft) => void; query: string;
}) {
  const [name, rename] = useState("");
  const matches = matching(query);
  const edit = (item: RoleCast) => start?.({ ...change(view), kind: "cast", key: item.role ?? ui("settings.defaults"),
    path: item.role ? ["roles", item.role, "cast"] : ["defaults", "cast"], text: JSON.stringify(item) });
  return <>
    <Box layout="toolbar">
      <Field label={ui("roles.new")} value={name} edit={rename} />
      <Button disabled={!start || !name.trim() || view.casts.some(c => c.role === name.trim())}
        onClick={() => edit({ ...view.casts[0]!, role: name.trim() })}>{ui("roles.cast")}</Button>
    </Box>
    {view.casts.map(item => {
      const label = item.role ?? ui("settings.defaults");
      if (!matches(ui("settings.roles"), label, ...[item.cast, ...item.next].flatMap(c => Object.values(c)))) return null;
      return <Box key={item.role ?? ""} layout="panel">
        <Box layout="split">
          <Text tone="strong">{label}</Text>
          <Button disabled={!start} onClick={() => edit(item)}>{ui("roles.cast")}</Button>
        </Box>
        <SavedCast value={item} store={store} />
      </Box>;
    })}
  </>;
}

export function ScopeTabs({ store, view, children }: {
  store: Store; view: SettingsView; children: React.ReactNode;
}) {
  const [creating, create] = useState<string>();
  const [name, rename] = useState("");
  const { selected, scopes, workspaces } = view;
  const kind = creating ?? selected.kind;
  const group = (id: string) => scopes.find(g => g.kind === id)!;
  const { choices, canCreate } = group(kind);
  const choose = (scope: string) => {
    create(undefined);
    rename("");
    void store.inspect(scope);
  };
  const open = () => {
    if (!name.trim()) return;
    create(undefined);
    void store.inspect({ scopeKind: kind, name: name.trim() });
  };
  return <>
    <Tabs panel="scope" label={ui("settings.scope")} value={kind} options={scopes.map(g => g.kind)} display={scopeLabel}
      choose={tab => {
        const first = group(tab).choices[0];
        rename("");
        if (first) choose(first.id); else create(tab);
      }} />
    <Box role="tabpanel" id="scope" aria-labelledby={"scope-" + kind} layout="stack">
      <Box layout="toolbar">
        {!creating && (canCreate || choices.length > 1) &&
          <Choice label={ui("settings.scope")} options={choices.map(c => c.id)}
            display={id => scopeName(choices.find(c => c.id === id)!)} value={selected.id} edit={choose} />}
        {!creating && workspaces.length > 0 &&
          <Choice label={ui("workspace")} options={["", ...workspaces]}
            display={s => s || ui("settings.automatic")} value={view.workspace ?? ""}
            edit={s => void store.inspect(selected.id, s || undefined)} />}
        {!creating && canCreate &&
          <Button onClick={() => { rename(""); create(kind); }}>{ui("settings.new")}</Button>}
      </Box>
      {creating ? <Box layout="toolbar">
        <Field label={ui("settings.name")} value={name} edit={rename} submit={open} />
        <Button disabled={!name.trim()} onClick={open}>{ui("settings.open")}</Button>
        <Button onClick={() => create(undefined)}>{ui("discard")}</Button>
      </Box> : children}
    </Box>
  </>;
}

export function SettingDraft({ store, view, item, close, children }: {
  store: Store; view: SettingsView; item?: Setting; close: () => void; children?: React.ReactNode;
}) {
  const { actions } = store;
  const draft = actions.draft("settings");
  const busy = actions.busy("settings", "write");
  const conflict = draft.replaces !== view.hash;
  const changed = draft.revision !== view.revision;
  const edit = (text: string) => actions.edit("settings", { text });
  const role: RoleCast | undefined = useMemo(() => draft.kind === "cast" ? JSON.parse(draft.text) : undefined, [draft.kind, draft.text]);
  const missing = role && [role.cast, ...role.next].some(c => !c.provider || !c.model?.trim());
  const verdicts = useCasting(store, role);
  const conflictPin = verdicts?.some(v => v.problem === "roles.pinned");
  if (!draft.scope) return null;
  if (draft.scope !== view.selected.id) return <Box layout="toolbar">
    <Text tone="warning">{ui("settings.draft")}</Text>
    <Button onClick={() => void store.inspect(draft.scope, draft.workspace)}>{draft.scope}</Button>
  </Box>;
  return <Box layout="panel" tone="accent" data="draft">
    <Text tone="strong">{ui("settings.draft")} · {item?.title ?? draft.key ?? scopeName(view.selected)}</Text>
    {children ?? (role ? <Casting value={role} store={store} verdicts={verdicts}
      edit={value => edit(JSON.stringify(value))} /> : draft.kind ? <PermissionDraft draft={draft} edit={edit} />
      : draft.reset ? <Text>{ui("settings.remove")}</Text>
      : item?.choices ? <Choice label={item.title} options={item.choices} display={optionLabel}
        value={String(JSON.parse(draft.text))} edit={value => edit(choiceJson(item.row.key, value))} />
      : <>
        <Text tone="muted">{ui(draft.path ? "settings.json" : "settings.file")}</Text>
        {!draft.path && view.excluded.length > 0 && <Box layout="stack">
          <Text tone="warning">{ui("settings.excluded")}</Text>
          {view.excluded.map(({ file, path, value }) => <Box key={path}>
            <Text tone="caption">{file} · {path}</Text>
            <Paragraph lines>{value}</Paragraph>
          </Box>)}
        </Box>}
        <Field multiline lines={draft.path ? 3 : 9} label={draft.path ? ui("settings.json") : ui("settings.file")} value={draft.text} edit={edit} />
      </>)}
    {missing && <Text tone="warning">{ui("roles.resolve")}</Text>}
    {conflict && <Box layout="stack" fill="warning" padding="compact" role="alert">
      <Text tone="notice">{ui("settings.conflict")}</Text>
      <Text tone="strong">{ui(view.hash ? "settings.disk" : "settings.missing")}</Text>
      <Paragraph lines>{view.text}</Paragraph>
      {!changed && !view.repairAtSource && <Button disabled={busy} onClick={() => actions.edit("settings", { replaces: view.hash, source: sourceText(view) })}>
        {ui(draft.path ? "settings.rebase" : "settings.replace")}
      </Button>}
    </Box>}
    {changed && actions.operation("settings", "write")?.reply?.refusal?.words.key !== "permissions.changed" &&
      <Box role="alert" fill="warning" padding="compact"><Text tone="notice">{ui("permissions.changed")}</Text></Box>}
    <Box layout="actions">
      <Button disabled={busy} onClick={close}>{ui("discard")}</Button>
      <Button variant="primary" disabled={busy || conflict || changed || !!missing || !!role && !verdicts || !!conflictPin || !store.read().status?.ready}
        onClick={() => void actions.run("settings", store.read().rows.get("settings")!.version, "write")}>{ui("save")}</Button>
    </Box>
    <Feedback actions={actions} row="settings" names={["write"]} />
  </Box>;
}
