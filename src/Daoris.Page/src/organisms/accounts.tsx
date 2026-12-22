import type { AccountView, ProviderView, SettingsView } from "../gen/views.ts";
import type { Draft } from "../core/press.ts";
import { change, matching } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { AccountSummary, Resets } from "../molecules/account.tsx";
import { Order, reorder } from "../molecules/casting.tsx";
import { Feedback } from "../molecules/press.tsx";

type Definition = { name: string; env: Record<string, string>; enabled?: boolean };

export function AccountDraft({ provider, text, edit }: {
  provider?: ProviderView; text: string; edit: (text: string) => void;
}) {
  const home = provider?.homeVariable;
  const items: Definition[] = JSON.parse(text);
  const save = (items: Definition[]) => edit(JSON.stringify(items));
  return <>
    {items.map((item, index) => {
      const update = (patch: Partial<Definition>) => save(items.with(index, { ...item, ...patch }));
      const variable = (key: string, label: string) => {
        // Settings reads account variables in ordinal key order, including aliases of the same name.
        const spelling = provider?.ignoreCase
          ? Object.keys(item.env).sort().findLast(k => k.toUpperCase() === key.toUpperCase()) ?? key : key;
        return <Field key={key} label={label} value={item.env[spelling]} edit={value => {
          const env = { ...item.env, [spelling]: value };
          if (!value) delete env[spelling];
          update({ env });
        }} />;
      };
      return <Box key={index} layout="stack" edge="top" padding="compact">
        <Box layout="toolbar">
          <Field label={ui("accounts.name")} value={item.name} edit={name => update({ name })} />
          <Choice label={ui("state")} options={["enabled", "disabled"]} value={item.enabled === false ? "disabled" : "enabled"}
            display={v => ui(v === "enabled" ? "accounts.enabled" : "accounts.disabled")} edit={v => update({ enabled: v === "enabled" })} />
        </Box>
        {home && variable(home, ui("accounts.home") + " · " + home)}
        {provider?.variables.filter(key => key !== home).map(key => variable(key, key === "PATH" ? ui("accounts.tools") : key))}
        <Order index={index} count={items.length} move={to => save(reorder(items, index, to))} />
      </Box>;
    })}
    <Button onClick={() => save([...items, { name: "", env: {} }])}>{ui("accounts.register")}</Button>
  </>;
}

function Account({ item, order, provider, store }: { item: AccountView; order: number; provider: ProviderView; store: Store }) {
  const press = (verb: string) => void store.actions.run("accounts", store.read().rows.get("accounts")!.version, verb,
    { provider: provider.provider, account: item.name, operation: item.operation });
  return <Box layout="panel" data="account">
    <AccountSummary item={item} order={order} shared={provider.sharedResets} />
    {item.expires && <Text tone="muted">{ui("accounts.expires")} <Time iso={item.expires} /></Text>}
    <Text tone="muted">{ui("accounts.models")} · {item.models?.join(", ") || ui(item.models ? "settings.none" : "views.unreported")}</Text>
    {item.prompt && <Box layout="stack" fill="warning" padding="compact" role="status">
      <Text tone="strong">{ui("accounts.link")}</Text>
      <Text>{item.prompt.link}</Text>
      {item.prompt.code && <Text tone="strong">{ui("accounts.code")} · {item.prompt.code}</Text>}
    </Box>}
    <Box layout="actions">
      {item.busy ? <Button onClick={() => press("cancel")}>{ui("press.cancel")}</Button> : <>
        <Button disabled={!item.canConnect} onClick={() => press("refresh")}>{ui("press.refresh")}</Button>
        <Button disabled={!item.canConnect} variant="primary" onClick={() => press("login")}>{ui("press.login")}</Button>
      </>}
    </Box>
  </Box>;
}

export function Accounts({ store, view, providers, start, query }: {
  store: Store; view: SettingsView; providers: ProviderView[]; start?: (draft: Draft) => void; query: string;
}) {
  const personal = view.selected.kind === "person" && !view.selected.grants;
  const matches = matching(query);
  return <>
    <Feedback actions={store.actions} row="accounts" names={["inspect", "login", "cancel", "refresh"]} />
    {!personal && <Button onClick={() => void store.editor.inspect("machine")}>{ui("settings.person")}</Button>}
    {providers.map(group => {
      const { provider, accounts, problem } = group;
      const edit = () => {
        const row = view.settings.find(r => r.path?.[0] === "accounts" && r.path[1] === provider);
        start?.({ ...change(view, row), path: ["accounts", provider], key: provider, kind: "accounts",
          text: row?.json ?? '[{"name":"","env":{}}]' });
      };
      if (!matches(provider, ui("accounts.title"), ...accounts.flatMap(a => [a.identity, a.name, ...a.models ?? []]))) return null;
      return <Box key={provider} layout="stack">
        <Box layout="split">
          <Heading>{provider}</Heading>
          {personal && !problem && <Button disabled={!start} onClick={edit}>
            {ui(accounts.length ? "accounts.order" : "accounts.register")}
          </Button>}
        </Box>
        {problem && <Text tone="warning">{say(problem)}</Text>}
        {!accounts.length && <Text tone="soft">{ui("accounts.empty")}</Text>}
        <Resets shared={group.sharedResets} />
        {accounts.map((item, index) => <Account key={item.name} item={item} provider={group} order={index + 1} store={store} />)}
      </Box>;
    })}
  </>;
}
