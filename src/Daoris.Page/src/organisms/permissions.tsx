import { useState, type ReactNode } from "react";
import { Combobox, Field, Select, TextField } from "@daoris/ui/forms";
import { Badge, Button, Disclosure, Facts, InlineMessage, Row, Stack, Text } from "@daoris/ui/foundation";
import { TabStrip } from "@daoris/ui/navigation";
import { SettingsConfirm, SettingsEntry, SettingsPart, SettingsRow, SettingsRows } from "@daoris/ui/preferences";
import type { Declaration, PermissionDoor, RolePermissions, SettingsView } from "../gen/views.ts";
import type { Draft } from "../core/press.ts";
import type { Store } from "../core/store.ts";
import { actionName, cellLabel, change, heldBy, lockOf, matching, scopeName, settingsRows, type SettingItem } from "../core/settings.ts";
import { say, ui } from "../core/translate.ts";
import { useNewName } from "../core/typing.ts";
import { Box } from "../atoms/box.tsx";
import { RoleField } from "../molecules/directory.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { DeclarationDraft, Decision, typeLabel } from "./setting/declaration.tsx";
import { Editor, Nothing, PageOwn, Saved, SettingRow, Unsaved, Waiting } from "./setting/parts.tsx";
import { ScopeBar } from "./setting/scope.tsx";

type Part = { store: Store; view: SettingsView; query: string };
type Sheet = Part & { sheet: RolePermissions; rows: Map<string, SettingItem> };

function History({ store, query }: { store: Store; query: string }) {
  const earlier = store.read().rows.get("place/settings/earlier");
  const matches = matching(query);
  const receipts = store.receipts().filter(r => {
    const c = r.card;
    return matches("#" + c.seq, c.kind, say(c.action), c.session, c.role, c.input, ...c.doors, say(r.outcome),
      r.author && say(r.author), r.choice && say(r.choice), r.grant && say(r.grant),
      ...r.retained.flatMap(g => [ui("permissions.retained"), g.door, g.session, g.reason]),
      r.revocations.length ? ui("permissions.revoked") : "", r.text);
  });
  return <SettingsPart title={ui("permissions.history")} description={ui("permissions.allScopes")}>
    {!receipts.length ? <Nothing store={store} query={query}>{ui("permissions.emptyHistory")}</Nothing>
      : <SettingsRows>{receipts.map(receipt => <SettingsRow key={receipt.card.seq} title={"#" + receipt.card.seq}
        from={[receipt.card.role, ui("sessionId") + " " + receipt.card.session].filter(Boolean).join(" · ")}>
        <PageOwn><Receipt receipt={receipt} /></PageOwn>
      </SettingsRow>)}</SettingsRows>}
    {earlier && <Row justify="center"><Button size="sm" onClick={() => void store.more()}>{say(earlier.words)}</Button></Row>}
  </SettingsPart>;
}

const described = ({ declaration: { kind, is } }: PermissionDoor) => kind + " · " + typeLabel(is);

/// One action: a choice of its own, the stricter rule when another decides, and its declaration on request.
function Action({ store, view, rows, door, item, label }: Omit<Sheet, "query" | "sheet"> & { door: PermissionDoor; item: SettingItem; label?: string }) {
  const { actions, editor } = store, { name, declaration, source, decision, description, input, cell } = door;
  const row = rows.get("doors." + name)?.row, draft = actions.draft("settings");
  const opened = !!row && draft.scope === view.selected.id && draft.key === row.key, held = heldBy({ store, view });
  return <SettingRow store={store} view={view} item={item} label={label ?? actionName(name, declaration.kind)}>
    {decision && decision.verdict !== cell && <Decision value={decision} differs />}
    {opened ? <Editor store={store} view={view}><DeclarationDraft text={draft.text} edit={text => editor.edit({ text })} /></Editor>
      : <Disclosure lazy title={ui("permissions.details")}>
        <Stack gap={3}>
          <Facts items={[
            { term: ui("permissions.door"), value: name },
            { term: ui("permissions.covers"), value: described(door) },
            { term: ui("permissions.declared"), value: source.file ? source.file + " · " + source.path : ui("settings.default") },
            ...description ? [{ term: ui("permissions.description"), value: description }] : [],
          ]} />
          {decision && decision.verdict === cell && <Decision value={decision} />}
          {row?.path && <Row wrap>
            <Button size="sm" disabledReason={held} onClick={() => editor.begin({ ...change(view, row, JSON.stringify({ ...declaration, description, input })), kind: "declaration" })}>
              {ui("permissions.edit")}</Button>
            {row.modified && <Button size="sm" variant="ghost" disabledReason={held} onClick={() => editor.begin({ ...change(view, row), reset: true })}>{ui("settings.reset")}</Button>}
          </Row>}
        </Stack>
      </Disclosure>}
    <Saved store={store} view={view} setting={"doors." + name} />
    <Unsaved store={store} view={view} setting={"doors." + name} />
  </SettingRow>;
}

const natives = ["read", "write", "run", "fetch", "door", "helper", "other"];

/// Name an action before deciding on it. A new one starts allowed, so adding it changes nothing until a role is told otherwise.
function Adding({ store, view, sheet, rows }: Omit<Sheet, "query">) {
  const [name, rename] = useNewName(store, "action"), [open, show] = useState(!!name);
  const { actions, editor } = store, draft = actions.draft("settings"), taken = new Set(sheet.doors.map(d => d.name)), held = heldBy({ store, view });
  const row = (name: string) => ({ key: "doors." + name, path: ["doors", name], effective: { file: "", path: "" }, modified: false });
  const declare = (name: string, value: Declaration) => ({ ...change(view, row(name), JSON.stringify(value)), kind: "declaration" });
  const opened = draft.kind === "declaration" && draft.scope === view.selected.id && !rows.has(draft.key ?? "");
  const kindOf = (native: string) => `act.own.${native}@1`;
  const left = natives.filter(n => !sheet.doors.some(d => d.declaration.kind === kindOf(n)));
  const add = () => { if (name.trim() && !taken.has(name.trim()) && !held) editor.begin(declare(name.trim(), { kind: `act.${name.trim()}@1`, is: "tool" })); };
  return <SettingsEntry data-command="addAction" title={ui("permissions.add")} open={open || opened} onOpenChange={opened ? undefined : show}>
    {opened ? <SettingsRow title={draft.path?.[1]}>
      <Editor store={store} view={view}><DeclarationDraft text={draft.text} edit={text => editor.edit({ text })} /></Editor>
    </SettingsRow> : <SettingsRow title={ui("permissions.define")} note={ui("permissions.nativeHelp")}>
      <Row wrap align="end">
        {left.length > 0 && <Field label={ui("permissions.native")}><Select value={null} placeholder={ui("roles.choose")} disabled={!!held}
          options={left.map(n => ({ value: n, label: actionName(n, kindOf(n)), disabled: taken.has(n) }))}
          onValueChange={n => { if (n) void editor.choose(row(n), JSON.stringify({ kind: kindOf(n), is: "own" }), "declaration"); }} /></Field>}
        <Field label={ui("permissions.name")}><TextField value={name} onValueChange={rename} onKeyDown={event => { if (event.key === "Enter" && !event.nativeEvent.isComposing) add(); }}
          end={<Button size="xs" variant="ghost" disabled={!name.trim() || taken.has(name.trim())} disabledReason={name.trim() ? held : undefined} onClick={add}>{ui("permissions.define")}</Button>} /></Field>
      </Row>
    </SettingsRow>}
  </SettingsEntry>;
}

function Checking({ store, sheet }: { store: Store; sheet: RolePermissions }) {
  const [typed, enter] = useState<string>(), [open, show] = useState(!!sheet.request);
  const kind = typed ?? sheet.request?.kind ?? "", kinds = [...new Set(sheet.doors.map(d => d.declaration.kind))].filter(k => !k.includes("*"));
  const check = (kind: string) => { if (kind.trim()) void store.editor.inspect(undefined, undefined, { permissionRole: sheet.role, requestKind: kind.trim() }); };
  return <SettingsEntry title={ui("permissions.explain")} open={open} onOpenChange={show}>
    <SettingsRow title={ui("kind")}>
      <Row wrap>
        <Combobox aria-label={ui("kind")} value={kind} options={kinds.map(value => ({ value, label: value }))} onValueChange={enter} onPick={option => check(option.value)} onCommit={check} />
        <Button size="sm" disabled={!kind.trim()} onClick={() => check(kind)}>{ui("permissions.check")}</Button>
      </Row>
      {sheet.request && sheet.request.kind === kind.trim() && <Decision value={sheet.request} />}
    </SettingsRow>
  </SettingsEntry>;
}

function Rules({ store, view, query, sheet, rows }: Sheet) {
  const { role, doors } = sheet, prefix = role ? "roles." + role : "defaults", wait = rows.get(prefix + ".askSeconds");
  const { editor } = store, [shown, show] = useState<string>(), matches = matching(query);
  const found = doors.filter(d => matches(d.name, actionName(d.name, d.declaration.kind), described(d), d.source.file, d.source.path, cellLabel(d.cell),
    d.decision && cellLabel(d.decision.verdict), d.description, d.constraint ? ui("permissions.outside") : ui("permissions.action")));
  const native = (d: PermissionDoor) => d.declaration.is === "own", limits = found.filter(d => d.constraint);
  // A plugin's tools stand together under its name, by the names their author gave them.
  const plugins = new Map((store.read().rows.get("plugins")?.plugins ?? []).map(p => [p.id, p])), brought = new Map<string, PermissionDoor[]>();
  const origin = (d: PermissionDoor) => d.declaration.is === "plugin" ? d.name.split(".")[1] : undefined;
  for (const door of found) {
    const id = !door.constraint && origin(door);
    if (id) brought.set(id, [...brought.get(id) ?? [], door]);
  }
  // Show a choice overridden by another rule first, with the reason beside it. Keep the supplied order within each group.
  const overridden = (door: PermissionDoor) => Number(!!door.decision && door.decision.verdict !== door.cell);
  const list = (own: PermissionDoor[]) => own.toSorted((a, b) => overridden(b) - overridden(a)).map(door => {
    const item = rows.get(prefix + ".doors." + door.name);
    return item && <Action key={door.name} store={store} view={view} rows={rows} door={door} item={item}
      label={plugins.get(origin(door) ?? "")?.offers.find(o => o.door === door.name)?.title} />;
  });
  const tools = found.filter(d => !d.constraint && !native(d) && !origin(d)), own = found.filter(d => !d.constraint && native(d));
  return <>
    {!found.length && <Nothing store={store} query={query}>{ui("permissions.empty")}</Nothing>}
    {tools.length > 0 && <SettingsRows label={ui("settings.doors")}>{list(tools)}</SettingsRows>}
    {brought.size > 0 && <SettingsPart title={ui("plugins.title")}><SettingsRows>{[...brought].map(([id, doors]) => {
      const open = !!query.trim() || shown === id;
      return <SettingsEntry key={id} title={plugins.get(id)?.title ?? id} summary={ui("settings.count", { number: String(doors.length) })} open={open}
        onOpenChange={query.trim() ? undefined : open => show(open ? id : undefined)}
        aside={<Button size="sm" variant="ghost" onClick={() => void editor.reach("plugin/" + id)}>{ui("plugins.open")}</Button>}>{list(doors)}</SettingsEntry>;
    })}</SettingsRows></SettingsPart>}
    {own.length > 0 && <SettingsPart title={ui("permissions.natives")} description={ui("permissions.recorded")}><SettingsRows>{list(own)}</SettingsRows></SettingsPart>}
    {limits.length > 0 && <SettingsPart title={ui("permissions.outside")} description={ui("permissions.outsideHelp")}>
      <SettingsRows>{limits.map((door, i) => <SettingsRow key={i} data-row="constraint" title={actionName(door.name, door.declaration.kind)}
        note={described(door) + " · " + door.source.file + " · " + door.source.path} control={<Badge icon="lock" variant="outline">{cellLabel(door.cell)}</Badge>} />)}</SettingsRows>
    </SettingsPart>}
    {!query && <SettingsPart title={ui("settings.other")}><SettingsRows>
      {wait && <SettingRow store={store} view={view} item={wait} note={ui("permissions.waitHelp")} />}
      <Checking key={role + view.selected.id} store={store} sheet={sheet} />
      <Adding store={store} view={view} sheet={sheet} rows={rows} />
    </SettingsRows></SettingsPart>}
  </>;
}

/// Approvals the person gave for good. Revoking takes one press, giving one takes two. One just revoked stays in sight to be given back.
function Approvals({ store, view, query, sheet, rows }: Sheet) {
  const [picked, pick] = useState("");
  const { role, doors } = sheet, { actions, editor } = store, matches = matching(query), lock = lockOf({ store, view });
  const scope = scopeName({ ...view.selected, grants: false }), sent = (actions.operation("settings", "write")?.request.payload as Draft | undefined)?.key;
  const items = [...rows.values()].filter(i => i.row.path?.[1] === role && i.leaf.startsWith("doors.")).map(({ row, leaf, target }) => {
    const name = leaf.slice(6), door = doors.find(d => !d.constraint && d.name === name);
    return { row, target, name, door, label: actionName(name, door?.declaration.kind) };
  }).filter(({ door, label, name }) => matches(label, name, door && described(door)));
  const shown = items.filter(({ row, name }) => row.modified || row.key === sent || name === picked);
  const asking = items.filter(i => i.door?.cell === "ask" && !shown.includes(i));
  if (!role) return <Nothing store={store} query="">{ui("permissions.noRoles")}</Nothing>;
  return <SettingsPart title={ui("permissions.grants")} description={ui("permissions.grantsHelp")}
    actions={asking.length > 0 && <Select aria-label={ui("permissions.grant")} value={null} placeholder={ui("permissions.grant")}
      options={asking.map(({ name, label, door }) => ({ value: name, label, description: door && described(door) }))} onValueChange={name => pick(name ?? "")} />}>
    {!shown.length ? <Nothing store={store} query={query}>{ui("permissions.noGrants")}</Nothing> : <SettingsRows>{shown.map(({ row, target, name, door, label }) => {
      const kept: Declaration | undefined = row.modified && row.json ? JSON.parse(row.json) : undefined, now = door?.declaration;
      return <SettingsRow key={name} data-row="rule" data-command={target} title={label} note={kept ? kept.kind + " · " + typeLabel(kept.is) : door && described(door)}
        state={<Saved store={store} view={view} setting={row.key} />}
        control={kept ? <Button size="sm" disabledReason={lock} aria-label={ui("permissions.revoke") + " " + label} onClick={() => void editor.choose(row)}>{ui("permissions.revoke")}</Button>
          : now && <SettingsConfirm asking={name === picked} label={ui("permissions.grant") + " " + label} words={ui("permissions.granting", { role, action: label, kind: now.kind, scope })}
            confirm={ui("permissions.confirm")} cancel={ui("press.cancel")} tone="accent" locked={lock} onConfirm={() => void editor.choose(row, JSON.stringify(now), "grant")}>{ui("permissions.grant")}</SettingsConfirm>}>
        {kept && (kept.kind !== now?.kind || kept.is !== now.is) && <InlineMessage tone="warning" live={false}>{ui("permissions.superseded")}</InlineMessage>}
        <Unsaved store={store} view={view} setting={row.key} />
      </SettingsRow>;
    })}</SettingsRows>}
  </SettingsPart>;
}

const parts = ["rules", "grants", "history"];
export function Permissions({ store, view, query }: Part) {
  const { actions, editor } = store, { permissions: sheet, selected } = view, at = actions.draft("settingsSearch"), part = at.key || "rules";
  const roles = view.casts.map(c => c.role ?? "").filter(name => part !== "grants" || name);
  const rows = new Map(settingsRows(view).map(i => [i.row.key, i]));
  let content: ReactNode;
  if (part === "history") content = <History store={store} query={query} />;
  else if (!sheet || selected.grants !== (part === "grants")) content = <Waiting />;
  else content = <>
    <ScopeBar store={store} view={view}>
      {roles.length > 0 && <Field label={ui("role")}><RoleField source={{ view, defaults: part !== "grants" }} value={sheet.role} custom={false}
        edit={role => void editor.visit("permissions", { key: at.key, role })} /></Field>}
    </ScopeBar>
    {part === "grants" ? <Approvals key={selected.id + " " + sheet.role} store={store} view={view} query={query} sheet={sheet} rows={rows} />
      : <Rules store={store} view={view} query={query} sheet={sheet} rows={rows} />}
  </>;
  return <>
    <TabStrip label={ui("settings.permissions")} items={parts.map(id => ({ id, label: say({ key: "permissions." + id }) }))} value={part}
      tabId={id => "permissions-" + id} panelId={() => "permissions"} onValueChange={key => void editor.visit("permissions", { key: key === "rules" ? "" : key })} />
    <Box role="tabpanel" id="permissions" aria-labelledby={"permissions-" + part}><Stack gap={5}>{content}</Stack></Box>
  </>;
}
