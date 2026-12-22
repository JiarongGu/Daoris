import { Fragment, useEffect, useLayoutEffect, useRef } from "react";
import type { Draft } from "../core/press.ts";
import { change, settingsRows } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Requests } from "../molecules/permissions.tsx";
import { Feedback } from "../molecules/press.tsx";
import { SettingItem } from "../molecules/setting.tsx";
import { Roles, ScopeTabs, SettingDraft } from "../organisms/settings.tsx";
import { AccountDraft, Accounts } from "../organisms/accounts.tsx";
import { Permissions } from "../organisms/permissions.tsx";

export function Settings({ store }: { store: Store }) {
  const { actions } = store;
  const { settings: view, status, rows } = store.read();
  const search = useRef<HTMLInputElement>(null);
  const { text: query, kind: panel } = actions.draft("settingsSearch");
  const filter = (text: string) => actions.edit("settingsSearch", { text });
  const providers = rows.get("accounts")?.providers ?? [];
  const version = rows.get("settings")?.version;
  useEffect(() => {
    if (panel === "permissions" && !view?.permissions && status?.ready) void store.editor.inspect();
  }, [panel, status?.ready, !!view?.permissions, store]);
  useEffect(() => {
    if (panel === "accounts" && status?.ready) void actions.run("accounts", version ?? 0, "inspect");
  }, [panel, version, status?.stream, status?.ready, actions]);
  const draft = actions.draft("settings");
  const editing = !!draft.scope;
  const focus = useRef<string>(undefined);
  const area = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    if (editing && draft.scope === view?.selected.id) {
      area.current?.querySelector<HTMLElement>('[data-row=draft] :is(input,textarea,select,button)')?.focus();
    } else if (!editing && focus.current) {
      (area.current?.querySelector<HTMLElement>(`[data-command="${CSS.escape(focus.current)}"]`) ?? search.current)?.focus();
      focus.current = undefined;
    }
  }, [editing, draft.scope, view?.selected.id]);
  const edit = (draft: Draft, target?: string) => {
    focus.current = target ?? panel;
    store.editor.edit(draft);
  };
  const items = panel === "permissions" ? [] : settingsRows(view, query).filter(i => !panel ||
    (panel === "accounts" ? i.row.key.startsWith("accounts.") : /^(roles|defaults)\./.test(i.row.key)));
  const stale = !!view && view.hash !== view.activeHash;
  const start = editing || stale || (view?.selected.grants && panel !== "permissions") ? undefined : edit;
  const problems = Object.entries(view?.problems ?? {});
  const notice = rows.get("settings")?.text;
  return <Box scroll reference={area} onKeyDown={event => {
    if (event.key === "Escape" && !event.nativeEvent.isComposing && event.keyCode !== 229 && event.target === search.current) filter("");
  }}>
    <Box column="regular" layout="stack">
      <Box layout="split">
        <Heading level={1}>{ui("views.settings")}</Heading>
        <Button onClick={() => void store.editor.inspect()}>{ui("press.read")}</Button>
      </Box>
      <Requests actions={actions} cards={status?.asks ?? []} />
      <Field search={search} label={ui("settings.search")} value={query} edit={filter} />
      <Box layout="toolbar">
        {["", "accounts", "roles", "permissions"].map(kind => <Button key={kind} command={kind || "all"}
          aria-current={kind === (panel ?? "") ? "page" : undefined} onClick={() => {
            actions.edit("settingsSearch", { kind, text: "" });
            if (kind === "accounts" && view?.selected.id !== "machine") void store.editor.inspect("machine");
          }}>{ui(kind === "accounts" ? "accounts.title" : kind === "roles" ? "settings.roles"
            : kind === "permissions" ? "settings.permissions" : "settings.all")}</Button>)}
      </Box>
      <Feedback actions={actions} row="settings" names={["read"]} />
      {notice && !problems.some(([, why]) => why === notice) && <Text tone="warning">{notice}</Text>}
      {problems.map(([file, why]) => <Box key={file} fill="warning" role="alert" padding="compact">
        <Text tone="notice">{ui("settings.rejected")} · {file} · {why}</Text>
      </Box>)}
      {!view ? !actions.operation("settings", "read") && <Text tone="soft">{ui("loading")}</Text>
        : <ScopeTabs store={store} view={view}>
          <Box layout="split">
            <Text tone="muted">{view.selected.file}</Text>
            <Button command="file" disabled={editing || view.repairAtSource} onClick={() => edit(change(view), "file")}>{ui("settings.file")}</Button>
          </Box>
          {view.repairAtSource ? <Text tone="warning">{ui("settings.repairAtSource")}</Text>
            : stale && <Text tone="warning">{ui("settings.stale")} {ui("settings.repair")}</Text>}
          <SettingDraft store={store} view={view} item={editing && !draft.kind ? settingsRows(view, "").find(i => i.row.key === draft.key) : undefined}
            close={store.editor.discard}>
            {draft.kind === "accounts" ? <AccountDraft provider={providers.find(p => p.provider === draft.key)} text={draft.text}
              edit={text => store.editor.edit({ text })} /> : undefined}
          </SettingDraft>
          {!editing && actions.operation("settings", "write")?.draft.scope === view.selected.id &&
            <Feedback actions={actions} row="settings" names={["write"]} />}
          {panel === "accounts" && <Accounts store={store} view={view} providers={providers} query={query} start={start} />}
          {panel === "roles" && <Roles view={view} store={store} query={query} start={start} />}
          {panel === "permissions" && <Permissions store={store} view={view} query={query} start={start} />}
          {!items.length && !panel && <Paragraph tone="soft">{ui("noResults")}</Paragraph>}
          {items.map((item, index) => <Fragment key={item.target}>
            {item.group !== items[index - 1]?.group && <Heading>{item.group}</Heading>}
            <SettingItem item={item} locked={editing || stale} edit={reset => edit(change(view, item.row, reset), item.target)} />
          </Fragment>)}
        </ScopeTabs>}
    </Box>
  </Box>;
}
