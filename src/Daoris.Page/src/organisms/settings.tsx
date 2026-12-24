import { useMemo } from "react";
import { Field, TextArea, TextField } from "@daoris/ui/forms";
import { Badge, Button, Callout, InlineMessage, Row, Stack, Text, ToggleButton } from "@daoris/ui/foundation";
import { SettingsConfirm, SettingsEntry, SettingsPart, SettingsRow, SettingsRows, SettingsValue, type SettingsPage } from "@daoris/ui/preferences";
import type { RoleCast, SettingsView } from "../gen/views.ts";
import { canTry, castDraft, change, draftTitle, groupTitle, heldBy, lockOf, matching, needsPerson, sections, sectionTitle, settingsRows, type SettingItem } from "../core/settings.ts";
import { troubled } from "../core/extensions.ts";
import type { Store } from "../core/store.ts";
import { cast, say, ui } from "../core/translate.ts";
import { useNewName } from "../core/typing.ts";
import { Feedback, OperationFeedback } from "../molecules/press.tsx";
import { Casting, castProblem, Maker, useCasting } from "./setting/casting.tsx";
import { Editor, Nothing, Saved, SettingRow, Unsaved } from "./setting/parts.tsx";
import { RegularsHere } from "./setting/regulars.tsx";
import { ScopeBar } from "./setting/scope.tsx";
import { RoleAssist } from "./role-assist.tsx";

export { ScopeBar };

type Part = { store: Store; view: SettingsView; query: string };

const looks = { general: ["sliders", "own"], accounts: ["key", "own"], companions: ["heart", "own"], roles: ["people", "team"], permissions: ["shieldCheck", "team"],
  extensions: ["puzzle", "files"], all: ["list", "files"] } as const;
const about: Partial<Record<string, () => string>> = { general: () => ui("settings.about.general"), accounts: () => ui("accounts.intro"), companions: () => ui("settings.about.companions"), roles: () => ui("roles.intro"),
  permissions: () => ui("settings.about.permissions"), all: () => ui("settings.about.all") };

/// The sections, and how much waits in each for the person: a sign-in, or something added that does not work.
export function pagesOf(store: Store): SettingsPage[] {
  const { rows } = store.read(), number = (count: number) => ({ number: String(count) });
  const signIns = rows.get("accounts")?.providers?.flatMap(p => p.accounts).filter(needsPerson).length ?? 0, broken = troubled(rows);
  return sections.map(id => ({ id, title: sectionTitle(id), description: about[id]?.(), icon: looks[id][0], group: looks[id][1],
    ...id === "accounts" && signIns ? { waiting: signIns, waitingLabel: ui("settings.signIns", number(signIns)) } : {},
    ...id === "extensions" && broken ? { waiting: broken, waitingLabel: ui("settings.broken", number(broken)) } : {} }));
}

/// Language, theme, width and notifications, and the way to a first account while there is none to work with.
export function General({ store, view, query }: Part) {
  const accounts = store.read().rows.get("accounts")?.providers?.flatMap(p => p.accounts);
  const items = settingsRows(view, query).filter(i => i.group === "general"), alerts = items.filter(i => i.leaf === "notifications");
  const list = (title: string, items: SettingItem[]) => items.length > 0 && <SettingsPart title={title}><SettingsRows>{items.map(item =>
    <SettingRow key={item.target} store={store} view={view} item={item} note={item.leaf === "layout" ? ui("settings.help.layout") : undefined} />)}</SettingsRows></SettingsPart>;
  return <>
    {!query && accounts && !accounts.some(a => a.busy || canTry(a)) && <Callout tone="accent" icon="key"
      title={ui(accounts.length ? "accounts.noneReady" : "accounts.none")}
      actions={<Button size="sm" variant="solid" onClick={() => void store.editor.visit("accounts")}>{ui("settings.openAccounts")}</Button>}>
      {ui(accounts.length ? "accounts.noneReadyHelp" : "accounts.noneHelp")}</Callout>}
    {list(ui("settings.looks"), items.filter(i => !alerts.includes(i)))}
    {list(ui("settings.alerts"), alerts)}
    {!items.length && <Nothing store={store} query={query} />}
  </>;
}

/// A setting a role may hold but no file sets yet still has its place.
function rowsOf(view: SettingsView, role?: string) {
  const path = role ? ["roles", role] : ["defaults"], prefix = path.join(".") + ".";
  const settings = [...view.settings], effective = { file: "", path: "" };
  if (!settings.some(r => r.key === prefix + "description")) settings.push({ key: prefix + "description", path: [...path, "description"], effective,
    additive: false, modified: false, declarations: [] });
  if (role && !settings.some(r => r.key === prefix + "delegates")) settings.push({ key: prefix + "delegates", path: [...path, "delegates"], effective,
    additive: false, modified: false, declarations: [], json: "[]" });
  const rows = settingsRows({ ...view, settings }).filter(i => i.group === path.join("."));
  return (leaf: string) => rows.find(i => i.leaf === leaf);
}

// What a role is told and may use, then whom it works with and what happens when its room runs out.
const alone = ["instructions", "harness", "setup.personal", "setup.project"], together = ["description", "delegates", "reviseOnce", "onLimit"], roleSettings = [...alone, ...together];

/// The two actions have separate permissions. Neither adding a colleague nor asking for advice grants the other action.
function Collaboration({ at }: { at: (leaf: string) => SettingItem | undefined }) {
  return <Row gap={2} wrap>{(["ask", "split"] as const).map(action => {
    const cell = at("doors." + action)?.row.effective.value;
    const state = cell === undefined ? ui("roles.unavailable") : say({ key: "status." + (cell === "false" ? "refused" : cell) });
    return <Badge key={action} variant="outline">{ui(action === "ask" ? "roles.consult" : "roles.assign")} · {state}</Badge>;
  })}</Row>;
}

function Agents({ store, view, item, from }: { store: Store; view: SettingsView; item: RoleCast; from?: string }) {
  const { actions, editor } = store, draft = actions.draft("settings"), prepared = castDraft(view, item);
  const opened = draft.scope === view.selected.id && draft.key === prepared.key;
  // The query repeats whenever the value it asks about is another object, so a draft is one object for as long as its text stays.
  const edited = useMemo((): RoleCast | undefined => opened ? JSON.parse(draft.text) : undefined, [opened && draft.text]), value = edited ?? item;
  const verdicts = useCasting(store, value), held = heldBy({ store, view });
  const own = view.settings.some(r => r.modified && r.path && prepared.path!.every((key, i) => r.path![i] === key));
  return <SettingsRow data-command={"setting/" + prepared.key} title={ui("settings.cast")} from={from} state={<Saved store={store} view={view} setting={prepared.key} />}
    note={item.cast.provider && ui(item.next.length ? "roles.takeover" : "roles.alone")}
    control={!opened && <>
      {own && <Button size="sm" variant="ghost" disabledReason={held} aria-label={ui("settings.reset") + " " + ui("settings.cast")}
        onClick={() => editor.begin({ ...prepared, reset: true })}>{ui("settings.reset")}</Button>}
      <Button size="sm" disabledReason={held} aria-label={ui("settings.edit") + " " + ui("settings.cast")} onClick={() => editor.begin(prepared)}>{ui("settings.edit")}</Button>
    </>}>
    {opened ? <Editor store={store} view={view} blocked={castProblem(value, verdicts)}>
      <Casting value={value} store={store} verdicts={verdicts} edit={value => editor.edit({ text: JSON.stringify(value) })} />
    </Editor> : <Casting value={item} store={store} verdicts={verdicts} />}
    <Unsaved store={store} view={view} setting={prepared.key} />
  </SettingsRow>;
}

function Role({ store, view, item, open, toggle }: { store: Store; view: SettingsView; item: RoleCast; open: boolean; toggle: () => void }) {
  const { role } = item, { editor } = store;
  // A role no file holds yet has only its agent to choose. The rest follows once it is saved.
  const at = view.casts.includes(item) ? rowsOf(view, role) : undefined;
  const own = role && view.settings.some(r => r.modified && r.path?.[0] === "roles" && r.path[1] === role);
  const path = ["roles", role!], casts = [item.cast, ...item.next].map(c => cast(c)).filter(Boolean);
  const list = (leaves: string[]) => leaves.map(leaf => at?.(leaf)).filter(i => !!i).map(i => <SettingRow key={i.target} store={store} view={view} item={i}
    note={say({ key: "roles.help." + i.leaf })}>
    {i.leaf === "delegates" && at && <Collaboration at={at} />}
  </SettingRow>);
  return <SettingsEntry data-command={"role/" + (role ?? "")} title={role ?? ui("settings.defaults")} mark={<Maker name={role ?? "*"} size={28} />}
    open={open} onOpenChange={toggle} summary={!role ? ui("roles.everyHelp") : !open && (casts.join(" → ") || ui("settings.none"))}>
    <Agents store={store} view={view} item={item} from={at?.("cast.provider")?.current.from} />
    {at && <>
      <SettingsPart title={ui("roles.how")}><SettingsRows>{list(alone)}</SettingsRows></SettingsPart>
      <SettingsPart title={ui("roles.together")}><SettingsRows>{list(together)}</SettingsRows></SettingsPart>
      <SettingsRow title={ui("settings.permissions")} note={ui("roles.help.permissions")} control={<>
        <Button size="sm" icon="shieldCheck" onClick={() => void editor.visit("permissions", { role: role ?? "" })}>{ui("roles.permissions")}</Button>
        <Button size="sm" variant="ghost" onClick={() => void editor.visit("all", { key: role ? "roles." + role : "defaults" })}>{ui("roles.more")}</Button>
        {own && <SettingsConfirm label={ui("roles.delete") + " " + role} words={ui("roles.removing", { role, file: view.selected.file })} confirm={ui("roles.remove")} cancel={ui("press.cancel")}
          locked={lockOf({ store, view })} onConfirm={() => void editor.choose({ key: path.join("."), path, modified: true, effective: { file: "", path: "" } })}>{ui("roles.delete")}</SettingsConfirm>}
      </>} />
    </>}
    {role && <Unsaved store={store} view={view} setting={path.join(".")} />}
  </SettingsEntry>;
}

export function Roles({ store, view, query }: Part) {
  const [name, rename] = useNewName(store, "role");
  const { actions, editor } = store, at = actions.draft("settingsSearch"), draft = actions.draft("settings");
  const matches = matching(query);
  // A role being added has its card before any file knows it.
  const [root, added, leaf] = draft.scope === view.selected.id && draft.path || [];
  const casts = root === "roles" && leaf === "cast" && !view.casts.some(c => c.role === added)
    ? [...view.casts, { ...JSON.parse(draft.text) as RoleCast, role: added }] : view.casts;
  const held = heldBy({ store, view }), taken = casts.some(c => c.role === name.trim());
  const add = () => {
    const role = name.trim();
    if (!role || held || taken) return;
    rename("");
    editor.begin(castDraft(view, { ...view.casts[0]!, role }), role);
  };
  const shown = casts.filter(({ role, cast, next }) => matches(ui("settings.roles"), role ?? ui("settings.defaults"), ...[cast, ...next].flatMap(c => Object.values(c)),
    ...settingsRows(view).filter(i => i.group === (role ? "roles." + role : "defaults") && roleSettings.includes(i.leaf)).map(i => i.title + " " + i.current.value)));
  return <>
    <ScopeBar store={store} view={view} />
    {!query && view.selected.kind !== "person" && <RegularsHere store={store} view={view} />}
    {!query && <RoleAssist store={store} view={view} />}
    {!shown.length && <Nothing store={store} query={query} />}
    {!casts.some(c => c.role) && !query && <Callout icon="people" title={ui("roles.none")}>{ui("roles.noneHelp")}</Callout>}
    <SettingsRows layout="cards" label={ui("settings.roles")}>
      {shown.map(item => <Role key={item.role ?? ""} store={store} view={view} item={item} open={at.key === (item.role ?? "*")}
        toggle={() => actions.edit("settingsSearch", { key: at.key === (item.role ?? "*") ? "" : item.role ?? "*" })} />)}
      {!query && <SettingsRow data-open="" data-command="addRole" title={ui("roles.new")} note={taken ? ui("roles.taken") : ui("roles.newHelp")} control={
        <TextField aria-label={ui("roles.new")} value={name} invalid={taken} onValueChange={rename} onKeyDown={event => { if (event.key === "Enter" && !event.nativeEvent.isComposing) add(); }}
          end={<Button size="xs" variant="ghost" icon="plus" disabled={!name.trim() || taken} disabledReason={name.trim() && !taken ? held : undefined} onClick={add}>{ui("roles.create")}</Button>} />} />}
    </SettingsRows>
  </>;
}

/// The exact text of one file, with the rules that Settings may show but not change here.
function File({ store, view }: { store: Store; view: SettingsView }) {
  const { actions, editor } = store;
  return <Editor store={store} view={view}>
    {view.excluded.length > 0 && <Callout tone="warning" title={ui("settings.excluded")}><Stack gap={2}>
      {view.excluded.map(({ file, path, value }) => <Stack key={path} gap={0}><Text size="xs" tone="subtle">{file} · {path}</Text><SettingsValue>{value}</SettingsValue></Stack>)}
    </Stack></Callout>}
    <Field label={ui("settings.file")}><TextArea code minRows={12} maxRows={28} spellCheck={false} value={actions.draft("settings").text} onValueChange={text => editor.edit({ text })} /></Field>
  </Editor>;
}

/// Every key as its file spells it, with where each value comes from and what it replaced.
export function AllSettings({ store, view, query }: Part) {
  const { actions, editor } = store, draft = actions.draft("settings"), open = actions.draft("settingsSearch").key;
  const whole = draft.scope === view.selected.id && !draft.path, changed = query.includes("@modified"), searching = !!query.trim();
  const groups = new Map<string, SettingItem[]>();
  for (const item of settingsRows(view, query)) groups.set(item.group, [...groups.get(item.group) ?? [], item]);
  return <>
    <ScopeBar store={store} view={view}>
      <ToggleButton size="sm" icon="filter" pressed={changed}
        onPressedChange={() => actions.edit("settingsSearch", { text: changed ? query.replace("@modified", "").trim() : ("@modified " + query).trim() })}>{ui("settings.changed")}</ToggleButton>
    </ScopeBar>
    <SettingsRows>
      <SettingsRow data-command="file" title={<Text mono size="sm">{view.selected.file}</Text>} state={<Saved store={store} view={view} />} control={<>
        <Button size="sm" variant="ghost" icon="refresh" onClick={() => void editor.inspect()}>{ui("press.read")}</Button>
        {!whole && <Button size="sm" icon="fileEdit" disabledReason={view.repairAtSource ? ui("settings.repairAtSource") : editor.dirty() ? ui("settings.finish") : undefined}
          onClick={() => editor.begin(change(view))}>{ui("settings.file")}</Button>}
      </>}>
        {view.repairAtSource && <InlineMessage tone="warning">{ui("settings.repairAtSource")}</InlineMessage>}
        {whole && <File store={store} view={view} />}
        <Unsaved store={store} view={view} />
      </SettingsRow>
    </SettingsRows>
    {!groups.size ? <Nothing store={store} query={query} /> : <SettingsRows label={ui("settings.all")}>{[...groups].map(([group, items]) =>
      <SettingsEntry key={group} title={groupTitle(group)} summary={count(items)} open={searching || open === group}
        onOpenChange={searching ? undefined : show => actions.edit("settingsSearch", { key: show ? group : "" })}>
        {items.map(item => <SettingRow key={item.target} store={store} view={view} item={item} raw />)}
      </SettingsEntry>)}</SettingsRows>}
  </>;
}

const count = (items: SettingItem[]) => {
  const own = items.filter(i => i.row.modified).length;
  return ui("settings.count", { number: String(items.length) }) + (own ? " · " + ui("settings.countOwn", { number: String(own) }) : "");
};

/// What needs saying before any section: a refused file, a change left unfinished, or a save whose setting is out of sight.
export function Notices({ store }: { store: Store }) {
  const { actions, editor } = store, { settings: view, rows } = store.read(), draft = actions.draft("settings");
  const problems = Object.entries(view?.problems ?? {}), notice = rows.get("settings")?.text;
  const scopes = view?.scopes.flatMap(g => g.choices) ?? [];
  const operation = actions.operation("settings", "write"), sent = operation?.request.payload as typeof draft | undefined;
  return <>
    <Feedback actions={actions} row="settings" names={["read"]} />
    {notice && !problems.some(([, why]) => why === notice) && <Callout live tone="warning">{notice}</Callout>}
    {problems.map(([file, why]) => {
      const scope = scopes.find(c => c.file === file);
      return <Callout key={file} live tone="danger" title={ui("settings.rejected", { file })}
        actions={scope && !(draft.scope === scope.id && !draft.path) && <Button size="sm" onClick={() => void editor.fix(scope.id)}>{ui("settings.fix")}</Button>}>{why}</Callout>;
    })}
    {view && editor.left(draft) && editor.dirty() && <Callout live tone="warning" icon="edit" title={ui("settings.unfinished", { setting: draftTitle(view, draft) })} actions={<>
      <Button size="sm" onClick={() => void editor.resume()}>{ui("settings.continue")}</Button>
      <Button size="sm" variant="ghost" onClick={editor.discard}>{ui("discard")}</Button>
    </>} />}
    {view && sent && operation?.reply?.refusal && editor.left(sent) && <Stack gap={1}><Text weight="medium">{draftTitle(view, sent)}</Text><OperationFeedback actions={actions} operation={operation} /></Stack>}
  </>;
}
