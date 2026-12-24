import { useEffect } from "react";
import { Field, RadioGroup, Select, Switch, TextField } from "@daoris/ui/forms";
import { Button, Disclosure, Empty, Facts, IconButton, InlineMessage, Row, Stack, Text } from "@daoris/ui/foundation";
import { Menu, MenuItem } from "@daoris/ui/navigation";
import { SettingsConfirm, SettingsRow, SettingsRows } from "@daoris/ui/preferences";
import type { AccountView, ProviderView, SettingsView } from "../gen/views.ts";
import { begun, canKeepApart, isAbsent, isConnected, keep, keepingOf, moved, pressAccount, refreshable, refreshAll, saveAccount, signsInNext, spelling, twinOf, withVariable,
  type Definition, type Keeping } from "../core/accounts.ts";
import { change, heldBy, matching, reorder, type Setting } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { pressLabel, say, ui } from "../core/translate.ts";
import { Age, Time } from "../atoms/time.tsx";
import { Allowances, siteName, standingOf } from "../molecules/account.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Editor, Nothing, PageOwn, Saved, Unsaved, Waiting } from "./setting/parts.tsx";
import { SignIn } from "./setting/sign-in.tsx";
import { Fields } from "./setting/values.tsx";
import { Maker } from "./setting/casting.tsx";

const placeName = (provider: ProviderView | undefined, site?: string) => site ? siteName(provider, site) : ui("accounts.here");

/// Whose sign-in the account uses, as a choice and not as a folder. The folder of one kept apart is Daoris's to name.
function Kept({ provider, items, index, choose }: { provider: ProviderView; items: Definition[]; index: number; choose: (keeping: Keeping) => void }) {
  const item = items[index]!, now = keepingOf(provider, item), words = { provider: provider.provider, place: placeName(provider, item.site) };
  const user = items.find((other, i) => i !== index && other.site === item.site && keepingOf(provider, other) === "local");
  return <RadioGroup look="cards" aria-label={ui("accounts.whose")} value={now} onValueChange={choose} options={[
    ...canKeepApart(provider, item.site) ? [{ value: "apart" as const, label: ui("accounts.apart"), description: ui("accounts.apartHelp", words) }] : [],
    { value: "local" as const, label: ui("accounts.shared", words), description: user ? ui("accounts.sharedTaken", { name: user.name }) : ui("accounts.sharedHelp", words) },
    ...now === "chosen" ? [{ value: "chosen" as const, label: ui("accounts.chosen"), description: item.env[spelling(provider, item, provider.homeVariable!)] }] : [],
  ]} />;
}

/// One account of the provider's list. The rest of the list goes back as it came.
export function AccountDraft({ provider, index, text, edit, pick, submit }: {
  provider?: ProviderView; index: number; text: string; edit: (text: string) => void; pick?: () => Promise<string | undefined>; submit?: () => void;
}) {
  const items: Definition[] = JSON.parse(text), item = items[index] ?? { name: "", env: {} }, home = provider?.homeVariable;
  const put = (next: Definition) => edit(JSON.stringify(items.with(index, next)));
  const set = (key: string, value: string) => put(withVariable(provider, item, key, value));
  const read = (key: string) => item.env[spelling(provider, item, key)] ?? "";
  const input = (key: string) => <TextField spellCheck={false} value={read(key)} onValueChange={value => set(key, value)} />;
  const { site = "" } = item, sites = provider?.sites.map(s => s.id) ?? [];
  const others = provider?.variables.filter(key => key !== home) ?? [];
  return <>
    <Fields>
      <Field label={ui("accounts.name")}><TextField value={item.name} onValueChange={name => put({ ...item, name })}
        onKeyDown={event => { if (submit && event.key === "Enter" && !event.ctrlKey && !event.metaKey && !event.nativeEvent.isComposing) { event.preventDefault(); submit(); } }} /></Field>
      {(site || sites.length > 1) && <Field label={ui("accounts.site")} hint={ui("accounts.siteHelp")}><Select value={site} onValueChange={id => put(moved(provider!, item, id ?? ""))}
        options={[...new Set(["", ...sites, site])].map(id => ({ value: id, label: siteName(provider, id) }))} /></Field>}
    </Fields>
    {home && <Kept provider={provider!} items={items} index={index} choose={keeping => put(keep(provider!, item, keeping))} />}
    {(home || others.length > 0) && <Disclosure title={ui("accounts.options")} defaultOpen={!!home && keepingOf(provider!, item) === "chosen" || others.some(key => !!read(key))}><Stack gap={4}>
      {home && <Field label={ui("accounts.home") + " · " + home}
        hint={site && provider?.siteHome ? ui("accounts.siteHomeHelp", { home: provider.siteHome }) : ui("accounts.homeHelp")}
        action={pick && !site && <Button size="xs" variant="ghost" icon="folderOpen" onClick={() => void pick().then(folder => { if (folder) set(home, folder); })}>{pressLabel("folder")}</Button>}>
        {input(home)}</Field>}
      {others.map(key => <Field key={key} label={key === "PATH" ? ui("accounts.tools") : key}
        hint={key === "PATH" && ui(site ? "accounts.siteToolsHelp" : "accounts.toolsHelp")}>{input(key)}</Field>)}
    </Stack></Disclosure>}
  </>;
}

/// The provider's whole list is one setting, so every change to an account saves the list.
function listOf(view: SettingsView, provider: string): Setting {
  const path = ["accounts", provider], key = path.join(".");
  return view.settings.find(r => r.key === key) ?? { key, path, json: "[]", effective: { file: "", path: key }, modified: false };
}
const definitions = (list: Setting): Definition[] => JSON.parse(list.json ?? "[]");

function AccountEditor({ store, view, provider, index }: { store: Store; view: SettingsView; provider: ProviderView; index: number }) {
  const { actions, editor } = store, { text } = actions.draft("settings");
  const items: Definition[] = JSON.parse(text), item = items[index]!, name = item.name.trim(), saved = definitions(listOf(view, provider.provider))[index];
  const blocked = !name ? ui("accounts.unnamed") : items.some((a, i) => i !== index && a.name === name) ? ui("accounts.taken") : undefined;
  const run = () => void saveAccount(store, provider, index, saved), next = signsInNext(provider, item, saved);
  return <Editor store={store} view={view} blocked={blocked} save={{ run, label: saved ? ui(next ? "accounts.saveAndSignIn" : "save") : ui(next ? "accounts.addAndSignIn" : "accounts.add") }}>
    <AccountDraft provider={provider} index={index} text={text} edit={text => editor.edit({ text })} submit={saved || blocked ? undefined : run}
      pick={async () => (await actions.query("home", 0, "folder")).folder} />
  </Editor>;
}

const tones = { ok: "success", attention: "warning", muted: "neutral" } as const;
const marks = { check: "success", alert: "alert", clock: "clock", idle: "circleDashed" } as const;

function Account({ item, index, provider, store, view, editing, add }: {
  item: AccountView; index: number; provider: ProviderView; store: Store; view: SettingsView; editing: boolean; add?: () => void;
}) {
  const { actions, editor } = store, { busy, canConnect, enabled, expires, home, identity, limit, local, models, name, phase, problem, readAt, site, step, usage, was } = item;
  const list = listOf(view, provider.provider), items = definitions(list);
  const setting = provider.provider + "/" + name, key = provider.provider + "/" + index;
  const press = (verb: string, more?: { method?: string; address?: string }) =>
    void pressAccount(store, verb, { provider: provider.provider, account: name, operation: item.operation, ...more });
  const lock = list.path ? heldBy({ store, view }) : ui("loading");
  const save = (items: Definition[]) => {
    actions.edit("settingsSearch", { key });
    void editor.choose(list, items.length ? JSON.stringify(items) : undefined);
  };
  const connected = isConnected(item), standing = standingOf(item), idle = canConnect && enabled && !busy, absent = isAbsent(item);
  const twin = connected ? twinOf(provider, item) : undefined, words = { provider: provider.provider, place: placeName(provider, site) };
  const code = provider.byCode && <Button size="sm" variant="ghost" onClick={() => press("login", { method: "code" })}>{ui("accounts.byCode")}</Button>;
  const kept = !canConnect && !home ? undefined : local ? ui("accounts.shared", words) : home && [ui("accounts.separate"), site && siteName(provider, site)].filter(Boolean).join(" · ");
  const last = actions.draft("settingsSearch").key === key;
  return <SettingsRow data-row="account" data-command={"account/" + setting} data-open={editing || !!step || undefined}
    title={<Row as="span" gap={2}><Maker name={provider.provider} size={22} />{provider.provider}</Row>} locked={lock}
    note={<Row as="span" gap={2} wrap><Text weight="medium">{name}</Text>{[identity, kept].filter(Boolean).join(" · ")}</Row>}
    state={<><InlineMessage live={false} tone={tones[standing.tone]} icon={marks[standing.icon]}>{standing.words}</InlineMessage>{last && <Saved store={store} view={view} setting={list.key} />}</>}
    control={<>
      {busy && !step && <Button size="sm" onClick={() => press("cancel")}>{pressLabel("cancel")}</Button>}
      {idle && <IconButton size="sm" icon="refresh" label={pressLabel("refresh") + " " + name} hint={pressLabel("refresh")} onClick={() => press("refresh")} />}
      {!editing && <Button size="sm" disabledReason={lock} aria-label={ui("settings.edit") + " " + name}
        onClick={() => editor.begin(change(view, list), key)}>{ui("settings.edit")}</Button>}
      <Switch aria-label={ui("accounts.use") + " " + name} checked={enabled} disabled={!!lock}
        onCheckedChange={on => save(items.with(index, { ...items[index]!, enabled: on }))} />
    </>}>
    {step && <SignIn key={item.operation} item={item} provider={provider} press={press} />}
    {problem && <InlineMessage tone="warning">{say(problem)}</InlineMessage>}
    {connected && was && <InlineMessage tone="warning">{ui("accounts.changed", { was, now: identity ?? "" })}</InlineMessage>}
    {twin && !busy && <InlineMessage tone="warning">{ui("accounts.twin", { name: twin.name })}</InlineMessage>}
    {editing ? <AccountEditor store={store} view={view} provider={provider} index={index} /> : <>
      {idle && !connected && phase !== "noSignIn" && <Stack gap={2}>
        {was && <Text size="sm" tone="subtle">{ui("accounts.lastTime", { was })}</Text>}
        {!absent && <Text size="sm" tone="subtle">{ui(local ? "accounts.localNext" : "accounts.apartHelp", words)}</Text>}
        <Row wrap>{absent ? <Button size="sm" variant="solid" icon="refresh" onClick={() => press("refresh")}>{ui("accounts.lookAgain")}</Button>
          : <><Button size="sm" variant="solid" onClick={() => press("login")}>{problem ? ui("retry") : pressLabel("login")}</Button>{code}</>}</Row>
      </Stack>}
      {(connected || phase === "noSignIn" || usage.length > 0 || limit) && !step && <PageOwn><Allowances account={item} /></PageOwn>}
      <Disclosure lazy title={ui("accounts.more")}>
        <Stack gap={3}>
          <Facts items={[
            ...models ? [{ term: ui("accounts.models"), value: models.join(", ") || ui("settings.none") }] : [],
            ...expires ? [{ term: ui("accounts.expires"), value: <Time iso={expires} /> }] : [],
            ...readAt ? [{ term: ui(problem ? "accounts.stale" : "accounts.readAt"), value: <Age iso={readAt} /> }] : [],
            ...home ? [{ term: ui("accounts.home"), value: <Text mono size="xs">{home}</Text>, copy: home }] : [],
          ]} />
          <Row wrap>
            {items.length > 1 && <>
              <Button size="sm" icon="arrowUp" disabled={!index} disabledReason={index ? lock : undefined} onClick={() => save(reorder(items, index, index - 1))}>{ui("roles.earlier")}</Button>
              <Button size="sm" icon="arrowDown" disabled={index + 1 === items.length} disabledReason={index + 1 < items.length ? lock : undefined}
                onClick={() => save(reorder(items, index, index + 1))}>{ui("roles.later")}</Button>
            </>}
            {idle && connected && (local
              // The maker's own program goes on with whoever signs in here, which a person after a second account does not expect.
              ? <SettingsConfirm label={ui("accounts.again") + " " + name} tone="accent" confirm={ui("accounts.replace")} cancel={pressLabel("cancel")} onConfirm={() => press("login")}
                words={<>{ui("accounts.replacing", words)}{add && <> <Button size="xs" variant="outline" icon="plus" onClick={add}>{ui("accounts.apart")}</Button></>}</>}>{ui("accounts.again")}</SettingsConfirm>
              : <><Button size="sm" variant="ghost" onClick={() => press("login")}>{ui("accounts.again")}</Button>{code}</>)}
            <SettingsConfirm label={ui("accounts.remove") + " " + name} words={local || !home ? ui("accounts.removingLocal", { name, ...words }) : ui("accounts.removing", { name, home })}
              confirm={ui("roles.remove")} cancel={pressLabel("cancel")} locked={lock} onConfirm={() => save(reorder(items, index, -1))}>{ui("accounts.remove")}</SettingsConfirm>
          </Row>
        </Stack>
      </Disclosure>
    </>}
    {last && <Unsaved store={store} view={view} setting={list.key} />}
  </SettingsRow>;
}

export function Accounts({ store, view, query }: { store: Store; view: SettingsView; query: string }) {
  const { actions, editor } = store, { rows, status } = store.read();
  const row = rows.get("accounts"), version = rows.get("settings")?.version;
  useEffect(() => {
    if (status?.ready) void pressAccount(store, "inspect");
  }, [version, status?.stream, status?.ready, store]);
  const matches = matching(query), draft = actions.draft("settings");
  const all = row?.providers ?? [], picked = actions.draft("settingsSearch").provider;
  const selected = all.some(g => g.provider === picked) ? picked : undefined;
  const found = all.flatMap(group => {
    const { provider, accounts } = group;
    if (selected && selected !== provider) return [];
    const visible = accounts.flatMap((item, index) =>
      matches(provider, ui("accounts.title"), item.identity, item.name, item.site && siteName(group, item.site), ...item.models ?? [])
        ? [{ item, index }] : []);
    return visible.length || matches(provider, ui("accounts.title")) ? [{ group, visible }] : [];
  });
  const filter = (label: string, count: number, provider?: string) =>
    <Button key={provider ?? ""} size="sm" variant={selected === provider ? "soft" : "ghost"} tone={selected === provider ? "accent" : "neutral"}
      aria-pressed={selected === provider} onClick={() => actions.edit("settingsSearch", { provider })}>{label} · {count}</Button>;
  const allowed = all.filter(group => (!selected || group.provider === selected) && !group.problem);
  // The form opens with everything filled in, so adding is one more press unless the person wants it otherwise.
  const add = (provider: ProviderView) => {
    const list = listOf(view, provider.provider), items = definitions(list);
    actions.edit("settingsSearch", { text: "" });
    editor.begin(change(view, list, JSON.stringify([...items, begun(provider, items)])), provider.provider + "/" + items.length);
  };
  const lock = heldBy({ store, view });
  // A first visit from the composer picks the same form as Add. begin replaces the one-shot key with the new account.
  useEffect(() => {
    if (actions.draft("settingsSearch").key !== "connect" || view.selected.id !== "machine" || actions.busy("settings", "read") || lock) return;
    const group = allowed.find(g => g.provider === selected);
    if (group && !group.accounts.length) add(group);
  });
  const register = <Button variant="solid" size="sm" icon="plus" disabledReason={lock}
    onClick={allowed.length === 1 ? () => add(allowed[0]!) : undefined}>{ui("accounts.register")}</Button>;
  const cards = found.flatMap(({ group, visible }) => {
    const { provider, accounts } = group, list = listOf(view, provider);
    const open = draft.scope === "machine" && draft.key === list.key ? Number(draft.home?.key?.slice(provider.length + 1)) : -1;
    const items = visible.map(({ item, index }) => <Account key={JSON.stringify([provider, item.name])} item={item} index={index}
      provider={group} store={store} view={view} editing={open === index} add={lock ? undefined : () => add(group)} />);
    // It stands where the account will, so nothing moves away when it is added.
    if (open >= accounts.length) items.push(<SettingsRow key={provider} data-open="" data-command={"account/" + provider}
      title={<Row as="span" gap={2}><Maker name={provider} size={22} />{ui("accounts.register") + " · " + provider}</Row>}>
      <AccountEditor store={store} view={view} provider={group} index={open} />
      <Unsaved store={store} view={view} setting={list.key} />
    </SettingsRow>);
    return items;
  });
  return <>
    <Feedback actions={actions} row="accounts" names={["inspect", "login", "return", "cancel", "refresh"]} />
    {!row && <Waiting />}
    <Row wrap justify="between">
      <Row wrap gap={1} role="group" aria-label={ui("accounts.providers")}>
        {all.length > 1 && filter(ui("accounts.all"), all.reduce((count, group) => count + group.accounts.length, 0))}
        {all.map(({ provider, accounts }) => filter(provider, accounts.length, provider))}
      </Row>
      <Row gap={2}>
        {all.some(group => group.accounts.length > 0) && <IconButton size="sm" icon="refresh" label={ui("accounts.refreshAll")} disabled={!refreshable(all).length} onClick={() => void refreshAll(store)} />}
        {allowed.length > 1 && !lock ? <Menu trigger={register} align="end" label={ui("accounts.register")}>
          {allowed.map(group => <MenuItem key={group.provider} onSelect={() => add(group)}>
            <Row><Maker name={group.provider} />{group.provider}</Row>
          </MenuItem>)}
        </Menu> : allowed.length > 0 && register}
      </Row>
    </Row>
    {found.map(({ group }) => group.problem && <InlineMessage key={group.provider} tone="warning">{group.provider} · {say(group.problem)}</InlineMessage>)}
    {row && (cards.length ? <SettingsRows layout="cards" label={ui("accounts.title")}>{cards}</SettingsRows>
      : query.trim() || !allowed.length ? <Nothing store={store} query={query}>{ui("accounts.empty")}</Nothing>
      : <Empty art="plug" title={ui("accounts.empty")} description={ui("accounts.emptyHelp")} actions={allowed.map(group =>
        <Button key={group.provider} variant="outline" disabledReason={lock} onClick={() => add(group)}><Row as="span" gap={2}><Maker name={group.provider} />{group.provider}</Row></Button>)} />)}
  </>;
}
