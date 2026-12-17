import { Fragment, useLayoutEffect, useRef } from "react";
import { change, settingsRows, type Setting } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Requests } from "../molecules/permissions.tsx";
import { Feedback } from "../molecules/press.tsx";
import { SettingItem } from "../molecules/setting.tsx";
import { ScopeTabs, SettingDraft } from "../organisms/settings.tsx";

export function Settings({ store }: { store: Store }) {
  const { actions } = store;
  const { settings: view, status, rows } = store.read();
  const search = useRef<HTMLInputElement>(null);
  const query = actions.draft("settingsSearch").text;
  const filter = (text: string) => actions.edit("settingsSearch", { text });
  const draft = actions.draft("settings");
  const editing = !!draft.scope;
  const focus = useRef<string>(undefined);
  const area = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    if (editing && draft.scope === view?.selected.id) {
      area.current?.querySelector<HTMLElement>('[data-row=draft] :is(textarea,select,button)')?.focus();
    } else if (!editing && focus.current) {
      (area.current?.querySelector<HTMLElement>(`[data-command="${CSS.escape(focus.current)}"]`) ?? search.current)?.focus();
      focus.current = undefined;
    }
  }, [editing, draft.scope, view?.selected.id]);
  const edit = (item?: Setting, reset = false) => {
    if (!view || editing) return;
    focus.current = item?.target ?? "file";
    actions.edit("settings", change(view, item?.row, reset));
  };
  const items = settingsRows(view, query);
  const stale = !!view && view.hash !== view.activeHash;
  const problems = Object.entries(view?.problems ?? {});
  const notice = rows.get("settings")?.text;
  return <Box scroll reference={area} onKeyDown={event => {
    if (event.key === "Escape" && !event.nativeEvent.isComposing && event.keyCode !== 229 && event.target === search.current) filter("");
  }}>
    <Box column="regular" layout="stack">
      <Box layout="split">
        <Heading level={1}>{ui("views.settings")}</Heading>
        <Button onClick={() => void store.inspect()}>{ui("press.read")}</Button>
      </Box>
      <Requests actions={actions} cards={status?.asks ?? []} />
      <Field search={search} label={ui("settings.search")} value={query} edit={filter} />
      <Feedback actions={actions} row="settings" names={["read"]} />
      {notice && !problems.some(([, why]) => why === notice) && <Text tone="warning">{notice}</Text>}
      {problems.map(([file, why]) => <Box key={file} fill="warning" role="alert" padding="compact">
        <Text tone="notice">{ui("settings.rejected")} · {file} · {why}</Text>
      </Box>)}
      {!view ? !actions.operation("settings", "read") && <Text tone="soft">{ui("loading")}</Text>
        : <ScopeTabs store={store} view={view}>
          <Box layout="split">
            <Text tone="muted">{view.selected.file}</Text>
            <Button command="file" disabled={editing} onClick={() => edit()}>{ui("settings.file")}</Button>
          </Box>
          {stale && <Text tone="warning">{ui("settings.stale")} {ui("settings.repair")}</Text>}
          <SettingDraft store={store} view={view} item={editing ? settingsRows(view, "").find(i => i.row.key === draft.key) : undefined}
            close={() => actions.discardSetting()} />
          {!editing && actions.operation("settings", "write")?.draft.scope === view.selected.id &&
            <Feedback actions={actions} row="settings" names={["write"]} />}
          {!items.length && <Paragraph tone="soft">{ui("noResults")}</Paragraph>}
          {items.map((item, index) => <Fragment key={item.target}>
            {item.group !== items[index - 1]?.group && <Heading>{item.group}</Heading>}
            <SettingItem item={item} locked={editing || stale} edit={reset => edit(item, reset)} />
          </Fragment>)}
        </ScopeTabs>}
    </Box>
  </Box>;
}
