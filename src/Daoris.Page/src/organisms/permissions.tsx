import { useState } from "react";
import type { PermissionDoor, SettingsView } from "../gen/views.ts";
import type { Draft } from "../core/press.ts";
import type { Store } from "../core/store.ts";
import { change, matching, settingsRows, type Setting } from "../core/settings.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { cellLabel, Decision, typeLabel } from "../molecules/permission-editor.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { SettingItem } from "../molecules/setting.tsx";

function History({ store, query }: { store: Store; query: string }) {
  const { rows } = store.read();
  const earlier = rows.get("place/settings/earlier");
  const matches = matching(query);
  const receipts = [...rows.values()].filter(r => r.receipt).sort((a, b) => b.evidence.seq - a.evidence.seq)
    .flatMap(r => r.receipt ? [r.receipt] : []).filter(r => {
      const c = r.card;
      return matches("#" + c.seq, c.kind, say(c.action), c.session, c.role, c.input, ...c.doors, say(r.outcome),
        r.author && say(r.author), r.choice && say(r.choice), r.grant && say(r.grant),
        ...r.retained.flatMap(g => [ui("permissions.retained"), g.door, g.session, g.reason]),
        r.revocations.length ? ui("permissions.revoked") : "", r.text);
    });
  return <>
    <Text tone="muted">{ui("permissions.allScopes")}</Text>
    {!receipts.length && <Paragraph tone="soft">{ui(query ? "noResults" : "permissions.emptyHistory")}</Paragraph>}
    {receipts.map(receipt => <Box key={receipt.card.seq} edge="top" padding="compact" layout="stack">
      <Text tone="muted">{receipt.card.role && receipt.card.role + " · "}{ui("sessionId")} {receipt.card.session}</Text>
      <Receipt receipt={receipt} />
    </Box>)}
    {earlier && <Button onClick={() => void store.more()}>{say(earlier.words)}</Button>}
  </>;
}

export function Permissions({ store, view, query, start }: {
  store: Store; view: SettingsView; query: string; start?: (draft: Draft, target?: string) => void;
}) {
  const sheet = view.permissions;
  const [name, rename] = useState("");
  const [newRole, setRole] = useState("");
  const [request, enter] = useState<string>();
  const history = store.actions.draft("settingsSearch").key === "history";
  const switchTo = (key: string) => store.actions.edit("settingsSearch", { key, text: "" });
  if (history) return <>
    <Box layout="split">
      <Heading>{ui("permissions.history")}</Heading>
      <Button onClick={() => switchTo("")}>{ui("permissions.rules")}</Button>
    </Box>
    <History store={store} query={query} />
  </>;
  if (!sheet) return <Text tone="soft">{ui("loading")}</Text>;
  const { role, doors, companion } = sheet;
  const grants = view.selected.grants;
  const kind = request ?? sheet.request?.kind ?? "";
  const inspect = (permissionRole: string, requestKind = sheet.request?.kind) =>
    void store.editor.inspect(undefined, undefined, { permissionRole, requestKind });
  const roleNames = view.casts.map(c => c.role ?? "");
  const prefix = role ? ["roles", role] : ["defaults"];
  const settings = settingsRows(view, "");
  const byPath = new Map(settings.map(i => [JSON.stringify(i.row.path), i]));
  const at = (...keys: string[]) => byPath.get(JSON.stringify(keys));
  const wait = at(...prefix, "askSeconds");
  const matches = matching(query);
  const visible = new Set(settingsRows(view, query).map(i => i.row.key));
  const begin = (kind: string, item: Setting, reset: boolean, text?: string) => {
    const draft = change(view, item.row, reset);
    start?.({ ...draft, kind, text: text ?? draft.text }, item.target);
  };
  const declare = (door?: PermissionDoor, reset = false) => {
    const key = door?.name ?? name.trim();
    const value = door ? { ...door.declaration, description: door.description, input: door.input } : { kind: "", is: "tool" };
    start?.({ ...change(view), kind: "declaration", key, path: ["doors", key], reset,
      text: JSON.stringify(value) }, door ? "declaration/" + key : "addDoor");
  };
  const items = doors.filter(d => {
    const row = at(...prefix, "doors", d.name);
    return matches(role, d.name, d.declaration.kind, typeLabel(d.declaration.is), d.source.file, d.source.path,
      cellLabel(d.cell), d.decision && cellLabel(d.decision.verdict), d.description, d.constraint ? ui("permissions.outside") : "")
      || !!row && visible.has(row.row.key) || visible.has("doors." + d.name);
  });
  return <>
    <Box layout="split">
      <Heading>{ui(grants ? "permissions.standing" : "permissions.rules")}</Heading>
      <Box layout="actions">
        <Button command="companion" onClick={() => void store.editor.inspect(companion, view.workspace)}>
          {ui(grants ? "permissions.rules" : "permissions.standing")}
        </Button>
        <Button command="history" onClick={() => switchTo("history")}>{ui("permissions.history")}</Button>
      </Box>
    </Box>
    <Box layout="toolbar">
      <Choice label={ui("role")} options={roleNames} value={role} display={v => v || ui("settings.defaults")} edit={v => inspect(v)} />
      <Field label={ui("roles.new")} value={newRole} edit={setRole} />
      <Button disabled={!newRole.trim()} onClick={() => { inspect(newRole.trim()); setRole(""); }}>{ui("settings.open")}</Button>
    </Box>
    <Box layout="toolbar">
      <Field label={ui("kind")} value={kind} edit={enter} submit={() => inspect(role, kind)} />
      <Button command="explain" onClick={() => inspect(role, kind)}>{ui("permissions.explain")}</Button>
    </Box>
    {sheet.request && sheet.request.kind === kind && <Box layout="panel"><Decision value={sheet.request} /></Box>}
    {grants && !role && <Text tone="warning">{ui("permissions.selectRole")}</Text>}
    {wait && (visible.has(wait.row.key) || matches(ui("permissions.wait"))) &&
      <SettingItem item={{ ...wait, title: ui("permissions.wait") }} locked={!start} edit={reset => begin("seconds", wait, reset)} />}
    {!grants && <Box layout="toolbar">
      <Field label={ui("permissions.door")} value={name} edit={rename} />
      <Button command="addDoor" disabled={!start || !name.trim() || doors.some(d => d.name === name.trim())}
        onClick={() => declare()}>{ui("permissions.add")}</Button>
    </Box>}
    {!items.length && <Paragraph tone="soft">{ui(query ? "noResults" : "permissions.empty")}</Paragraph>}
    {items.map(door => {
      const { name, declaration, source, decision, constraint } = door;
      const cell = at(...prefix, "doors", name);
      const declarationRow = at("doors", name);
      const summary = <Box layout="stack">
        <Box layout="split">
          <Text tone="strong">{constraint ? ui("permissions.outside") : name} · {typeLabel(declaration.is)} · {declaration.kind}</Text>
          {declarationRow && !constraint ? <Box layout="actions">
            {declarationRow.row.modified && <Button variant="ghost" disabled={!start} onClick={() => declare(door, true)}>
              {ui("settings.reset")}
            </Button>}
            <Button command={"declaration/" + name} disabled={!start} onClick={() => declare(door)}>{ui("permissions.edit")}</Button>
          </Box> : <Text tone="caption">{ui("settings.readOnly")}</Text>}
        </Box>
        <Text tone="muted">{source.file} · {source.path}</Text>
        {decision && <Decision value={decision} />}
      </Box>;
      if (constraint || !cell) return <Box key={name} layout="panel" data={constraint ? "constraint" : "rule"}>
        {summary}
        <Text tone="warning">{cellLabel(door.cell)}</Text>
      </Box>;
      const item = { ...cell, title: ui("permissions.cell") + " · " + name,
        current: { ...cell.current, value: cellLabel(door.cell) } };
      return <Box key={name} layout="panel" data="rule">
        {summary}
        <SettingItem item={item} locked={!start} action={grants ? ui("permissions.grant") : undefined}
          reset={grants ? ui("permissions.revoke") : undefined}
          edit={reset => begin(grants ? "grant" : "cell", item, reset,
            grants && !reset ? JSON.stringify(declaration) : undefined)}>
          {grants && cell.row.modified && <Text tone="strong">{cell.row.json}</Text>}
        </SettingItem>
      </Box>;
    })}
    {grants && settings.filter(i => i.row.modified && i.row.path?.[1] === role &&
      !doors.some(d => d.name === i.row.path?.[3]) && visible.has(i.row.key)).map(item =>
      <Box key={item.target} layout="panel">
        <Text>{item.title} · {item.row.json}</Text>
        <Button disabled={!start} onClick={() => begin("grant", item, true)}>{ui("permissions.revoke")}</Button>
      </Box>)}
  </>;
}
