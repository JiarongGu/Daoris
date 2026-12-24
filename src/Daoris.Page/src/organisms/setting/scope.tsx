import { useState, type ReactNode } from "react";
import { Combobox, Field, Select, TextField } from "@daoris/ui/forms";
import { Button, Grid, Row } from "@daoris/ui/foundation";
import type { SettingsView } from "../../gen/views.ts";
import { scopeLabel, scopeName, scopePlace } from "../../core/settings.ts";
import type { Store } from "../../core/store.ts";
import { ui } from "../../core/translate.ts";

const plain = (id: string) => id.replace(/\.grants$/, "");

/// Where the settings below take effect. Approval files belong to their scope and are reached from Permissions.
export function ScopeBar({ store, view, children }: { store: Store; view: SettingsView; children?: ReactNode }) {
  const [open, show] = useState(false), [chosen, create] = useState<string>(), [name, rename] = useState(""), [parent, parentTo] = useState("");
  const { editor } = store, { selected, scopes, workspaces, workspace } = view, suffix = selected.grants ? ".grants" : "";
  // In the list a scope stands under its kind, so its name is enough there. Chosen, it says both.
  const known = new Map(scopes.flatMap(({ kind, choices }) => choices.map(c => [plain(c.id), { value: plain(c.id), full: scopeName({ ...c, grants: false }),
    label: scopePlace(c) || scopeLabel(kind), group: c.name ? scopeLabel(kind) : undefined }] as const)));
  const creating = scopes.filter(g => g.canCreate).map(g => g.kind), kind = open ? creating.find(one => one === chosen) ?? creating[0] : undefined;
  // One that was put away with a name in it goes on from there.
  const begin = () => {
    if (!name.trim()) parentTo(selected.workspace ?? (selected.kind === "workspace" ? selected.name : workspace) ?? "");
    show(true);
  };
  const end = () => {
    show(false);
    create(undefined);
    rename("");
  };
  const locations = kind === "room" ? new Set([
    ...scopes.flatMap(g => g.choices.flatMap(c => (g.kind === "workspace" ? c.name : c.workspace) || [])),
    ...store.list("repository").flatMap(row => row.repository?.workspace || []),
    ...[...store.read().rows.values()].flatMap(row => row.groups?.workspace || []),
  ]) : undefined;
  const ready = name.trim() && (kind !== "room" || parent.trim());
  const make = () => {
    if (!ready || !kind) return;
    end();
    void editor.inspect({ scopeKind: kind, name: name.trim(), workspace: kind === "room" ? parent.trim() : undefined });
  };
  return <>
    <Grid min={196} align="end" gap={3}>
      <Field label={ui("settings.scope")}><Select value={plain(selected.id)} options={[...known.values()]} listWidth={280} renderValue={({ value }) => known.get(value)?.full}
        onValueChange={id => { if (id) void editor.inspect(id + suffix); }}
        footer={creating.length > 0 && (close => <Button size="sm" variant="ghost" icon="plus" block onClick={() => { close(); begin(); }}>{ui("settings.new")}</Button>)} /></Field>
      {workspaces.length > 0 && !selected.workspace && <Field label={ui("workspace")}><Select value={workspace ?? ""}
        options={["", ...workspaces].map(id => ({ value: id, label: id || ui("settings.automatic") }))} onValueChange={id => void editor.inspect(selected.id, id || undefined)} /></Field>}
      {children}
    </Grid>
    {kind && <Grid min={196} align="end" gap={3} role="group" aria-label={ui("settings.new")} onKeyDown={event => {
      if (event.key !== "Escape" || event.nativeEvent.isComposing) return;
      event.stopPropagation();
      show(false);
    }}>
      <Field label={ui("settings.kind")}><Select value={kind} options={creating.map(id => ({ value: id, label: scopeLabel(id) }))} onValueChange={id => { if (id) create(id); }} /></Field>
      {locations && <Field label={ui("workspace")}><Combobox value={parent} onValueChange={parentTo}
        options={[...locations].sort().map(value => ({ value, label: value }))} /></Field>}
      <Field label={ui("settings.name")}><TextField autoFocus value={name} onValueChange={rename} onKeyDown={event => { if (event.key === "Enter" && !event.nativeEvent.isComposing) make(); }} /></Field>
      <Row wrap>
        <Button variant="ghost" onClick={end}>{ui("press.cancel")}</Button>
        <Button variant="solid" disabled={!ready} onClick={make}>{ui("settings.open")}</Button>
      </Row>
    </Grid>}
  </>;
}
