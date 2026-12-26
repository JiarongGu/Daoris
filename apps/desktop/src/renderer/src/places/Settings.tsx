// The person's own window, their accounts, and who works here on what.
import { useEffect, useRef, useState, type ReactNode } from "react";
import { Field, Segmented, Select, Switch, TextArea, TextField } from "@daoris/ui/forms";
import { Badge, Button, Empty, IconButton, InlineMessage, Row, Stack, Text, Timestamp, useTheme } from "@daoris/ui/foundation";
import { AccountList, type Account as Listed } from "@daoris/ui/identity";
import { ParticipantMark } from "@daoris/ui/conversation";
import { LimitMeter } from "@daoris/ui/operations";
import { SettingsDraft, SettingsEntry, SettingsPart, SettingsRow, SettingsRows, SettingsShell } from "@daoris/ui/preferences";
import { leaveSignIn, signIn, useSigningIn, windowsOf } from "../core/accounts.ts";
import { useDesk } from "../core/desk.ts";
import { useKept } from "../core/kept.ts";
import { makerName, usePeople, type Companion, type Project, type Role } from "../core/people.ts";
import { bridge, call, readCast, useStore } from "../core/store.ts";
import type { Result } from "../../../bridge.ts";
import { useSay } from "../core/words.ts";

function General() {
  const say = useSay().settings, { mode, density, textSize, set } = useTheme(), [language, speak] = useKept("language"), [reminds, remind] = useKept("reminds");
  return <Stack gap={8}>
    <SettingsPart title={say.look}><SettingsRows label={say.look}>
      <SettingsRow title={say.language} control={<Segmented size="sm" aria-label={say.language} value={language} onChange={speak} options={[{ value: "system", label: say.system }, { value: "en", label: "English" }, { value: "zh-CN", label: "简体中文" }]} />} />
      <SettingsRow title={say.theme} control={<Segmented size="sm" aria-label={say.theme} value={mode} onChange={mode => set({ mode })} options={[{ value: "system", label: say.system }, { value: "light", label: say.light }, { value: "dark", label: say.dark }]} />} />
      <SettingsRow title={say.density} control={<Segmented size="sm" aria-label={say.density} value={density} onChange={density => set({ density })} options={[{ value: "comfortable", label: say.comfortable }, { value: "compact", label: say.compact }]} />} />
      <SettingsRow title={say.textSize} control={<Segmented size="sm" aria-label={say.textSize} value={textSize} onChange={textSize => set({ textSize })} options={[{ value: "sm", label: say.small }, { value: "md", label: say.medium }, { value: "lg", label: say.large }]} />} />
    </SettingsRows></SettingsPart>
    <SettingsPart title={say.alerts}><SettingsRows label={say.alerts}><SettingsRow title={say.remind} control={<Switch aria-label={say.remind} checked={reminds} onChange={remind} />} /></SettingsRows></SettingsPart>
  </Stack>;
}

function Accounts() {
  const say = useSay().accounts, makers = useStore(state => state.makers), accounts = useStore(state => state.accounts), under = useSigningIn();
  const agentOf = (id: string) => accounts.find(({ accounts }) => accounts.some(({ accountId }) => accountId === id))!.agent;
  const listed = accounts.flatMap(({ agent, accounts }) => accounts.map((one): Listed => ({
    id: one.accountId, provider: agent, name: one.name ?? one.email, handle: one.name ? one.email : undefined, plan: one.limits?.planType ?? undefined, owner: one.workspace ?? undefined,
    state: under?.accountId === one.accountId ? "signing-in" : one.needsSignIn ? "expired" : one.usedUp ? "limited" : "ready", freeAt: one.usedUp?.until ?? undefined, checkedAt: one.limits?.updatedAt,
  })));
  const find = (id: string) => accounts.flatMap(({ accounts }) => accounts).find(({ accountId }) => accountId === id)!;
  return <Stack gap={4}>
    {under && <InlineMessage tone="info"><Row>{say.signingIn}<Button size="xs" onClick={() => void leaveSignIn()}>{say.cancel}</Button></Row></InlineMessage>}
    <Row wrap>{accounts.map(({ agent, accounts }) => <Button key={agent} size="sm" variant={accounts.length ? "outline" : "solid"} icon="plus" busy={under?.agent === agent && !under.accountId} action={() => signIn(agent)}>{`${accounts.length ? say.more : say.add} · ${makerName(makers, agent)}`}</Button>)}
      <IconButton size="sm" icon="refresh" label={say.refresh} action={() => call("accounts.refresh")} /></Row>
    {listed.length > 0 && <AccountList title="" description="" providers={accounts.map(({ agent }) => ({ id: agent, name: makerName(makers, agent), methods: [{ id: "browser", kind: "browser", title: say.add }] }))} accounts={listed}
      onSignIn={id => signIn(agentOf(id), id)} onRename={(id, name) => call("accounts.rename", { agent: agentOf(id), accountId: id, name })} onRemove={id => call("accounts.remove", { agent: agentOf(id), accountId: id })}
      onMove={(id, to) => { const agent = agentOf(id), ids = accounts.find(one => one.agent === agent)!.accounts.map(({ accountId }) => accountId).filter(other => other !== id); return call("accounts.order", { agent, accountIds: ids.toSpliced(to, 0, id) }); }}>
      {({ id }) => { const one = find(id), windows = windowsOf(one, say); return <Stack gap={3}>
        <Row wrap>{one.selected ? <Badge tone="success" icon="check">{say.using}</Badge> : !one.needsSignIn && <Button size="xs" action={() => call("accounts.select", { agent: agentOf(id), accountId: id })}>{say.use}</Button>}{!windows.length && <Text size="sm" tone="faint" title={one.limits?.error ?? undefined}>{say.unread}</Text>}</Row>
        {windows.map(window => <LimitMeter key={window.id} window={window} />)}
      </Stack>; }}
    </AccountList>}
  </Stack>;
}

type Draft<What> = { was: What | undefined; draft: What; set: (change: Partial<What>) => void; dirty: boolean };
function useDraft<What extends object>(was: What | undefined, blank: What): Draft<What> {
  const [draft, change] = useState<What>(was ?? blank), set = (next: Partial<What>) => change(before => ({ ...before, ...next }));
  return { was, draft, set, dirty: JSON.stringify(draft) !== JSON.stringify(was ?? blank) };
}

/** One of a kind while it is written, saved whole. */
function Editor<What extends object>({ of: { was, draft, dirty }, blocked, save, done, children, below }: { of: Draft<What>; blocked: boolean; save: (draft: What) => Promise<unknown>; done: () => void; children: ReactNode; below?: ReactNode }) {
  const say = useSay(), [busy, work] = useState(false), [error, fail] = useState<string>();
  const run = async () => {
    work(true);
    fail(undefined);
    try { await save(draft); await readCast(); done(); } catch (why) { fail((why as Error).message); } finally { work(false); }
  };
  return <Stack gap={5}>
    <SettingsDraft dirty={dirty} busy={busy} blocked={blocked ? say.cast.name : !dirty && was ? "" : undefined} onSave={() => void run()} onDiscard={done}><Stack gap={4}>{children}{error && <InlineMessage tone="danger">{error}</InlineMessage>}</Stack></SettingsDraft>
    {below}
  </Stack>;
}

/** What somebody, or everybody in a project, has learned: from whom, and what no longer holds. */
function Learned({ owner }: { owner: { companion: number } | { project: number } }) {
  const say = useSay().cast, [memories, read] = useState<Result<"memory.history">["memories"]>(), key = JSON.stringify(owner);
  useEffect(() => { void call("memory.history", JSON.parse(key)).then(({ memories }) => read(memories)); }, [key]);
  return <SettingsPart title={say.learned}>{!memories?.length ? <Text tone="subtle">{say.learnedNone}</Text> : <SettingsRows label={say.learned}>{memories.toReversed().map(({ id, text, always, heardFrom, by, since, until }) =>
    <SettingsRow key={id} title={text} state={until ? <Badge>{say.replaced}</Badge> : always && <Badge tone="accent">{say.always}</Badge>} description={<>{say.heardFrom(String(heardFrom), String(by))}{since && <> · <Timestamp at={since} /></>}</>} />)}</SettingsRows>}</SettingsPart>;
}

type Kind<What> = { was?: What & { id: number }; done: () => void };
const plain = <What extends { id: number }>(what: What | undefined): Omit<What, "id"> | undefined => { if (!what) return; const { id: _, ...rest } = what; return rest; };
/** What it is to be now, with what it was and is no longer taken away. */
const whole = <What extends { id: number }, Now extends object>(was: What, now: Now) => ({ ...Object.fromEntries(Object.keys(was).filter(name => (now as Record<string, unknown>)[name] === undefined).map(name => [name, null])), ...now, id: was.id });

function CompanionForm({ was, done }: Kind<Companion>) {
  const say = useSay().cast, of = useDraft(plain(was), { name: "", nature: "" }), { draft, set } = of;
  return <Editor of={of} blocked={!draft.name.trim()} done={done} save={draft => was ? call("companion.change", whole(was, draft)) : call("companion.add", draft)} below={was && <Learned owner={{ companion: was.id }} />}>
    <Field label={say.name}><TextField value={draft.name} onChange={name => set({ name })} /></Field>
    <Field label={say.nature} description={say.natureHelp}><TextArea value={draft.nature} onChange={nature => set({ nature })} /></Field>
  </Editor>;
}

function RoleForm({ was, done }: Kind<Role>) {
  const say = useSay().cast, cast = useStore(state => state.cast)!, makers = useStore(state => state.makers), of = useDraft<Omit<Role, "id">>(plain(was), { name: "", work: "", maker: "claude" }), { draft, set } = of;
  const maker = makers.find(({ agent }) => agent === draft.maker), [models, list] = useState<Result<"agentSession.modelCatalog">["models"]>();
  // The maker's program is asked for them, which takes a moment.
  useEffect(() => { let here = true; list(undefined); void call("agentSession.modelCatalog", { agent: draft.maker }).then(({ models }) => { if (here) list(models); }, () => { if (here) list([]); }); return () => { here = false; }; }, [draft.maker]);
  const permissions = maker?.permissions.length ? maker.permissions : ["full-access"], others = [...cast.roles.filter(({ id }) => id !== was?.id), ...cast.companions];
  return <Editor of={of} blocked={!draft.name.trim()} done={done} save={draft => was ? call("role.change", whole(was, draft)) : call("role.add", draft)}>
    <Field label={say.name}><TextField value={draft.name} onChange={name => set({ name })} /></Field>
    <Field label={say.work} description={say.workHelp}><TextArea minRows={5} maxRows={20} value={draft.work} onChange={work => set({ work })} /></Field>
    <Field label={say.maker}><Select value={draft.maker} onChange={maker => { if (maker) set({ maker, model: undefined, permissions: undefined }); }} options={makers.map(({ agent, name }) => ({ value: agent, label: name }))} /></Field>
    <Field label={say.model} busy={!models}><Select clearable placeholder={say.modelDefault} value={draft.model ?? null} onChange={model => set({ model: model ?? undefined })} options={(models ?? []).map(({ id, label, description }) => ({ value: id, label, description }))} selected={draft.model ? { value: draft.model, label: draft.model } : undefined} /></Field>
    <Field label={say.permission} help={maker?.permissions.length ? undefined : say.never}><Select value={(draft.permissions as string | undefined) ?? (maker?.permissions.length ? "ask" : null)} onChange={permissions => set({ permissions: permissions ?? undefined })} options={permissions.map(id => ({ value: id, label: say.permissions[id]?.[0] ?? id, description: say.permissions[id]?.[1] }))} /></Field>
    <Field label={say.askFirst} description={say.askFirstHelp}><Select clearable placeholder={say.nobody} value={draft.askFirst === undefined ? null : String(draft.askFirst)} onChange={id => set({ askFirst: id ? Number(id) : undefined })} options={others.map(({ id, name }) => ({ value: String(id), label: name }))} /></Field>
  </Editor>;
}

function ProjectForm({ was, done }: Kind<Project>) {
  const say = useSay().cast, cast = useStore(state => state.cast)!, of = useDraft<Omit<Project, "id">>(plain(was), { name: "" }), { draft, set } = of, usual = draft.companions ?? [];
  const pick = async () => { const folder = await bridge.chooseFolder(); if (folder) set({ folder }); };
  return <Editor of={of} blocked={!draft.name.trim()} done={done} save={draft => was ? call("project.change", whole(was, draft)) : call("project.add", draft)} below={was && draft.memory !== "documents" && <Learned owner={{ project: was.id }} />}>
    <Field label={say.name}><TextField value={draft.name} onChange={name => set({ name })} /></Field>
    <Field label={say.folder}><TextField value={draft.folder ?? ""} placeholder={say.noFolder} onChange={folder => set({ folder: folder || undefined })} end={<Button size="xs" variant="ghost" icon="folderOpen" onClick={() => void pick()}>{say.pick}</Button>} /></Field>
    <Field label={say.rules} description={say.rulesHelp}><TextArea value={draft.rules ?? ""} onChange={rules => set({ rules })} /></Field>
    <Field label={say.usual} group>{cast.companions.length ? <Stack gap={2}>{cast.companions.map(({ id, name }) => { const as = usual.find(one => one.companion === id)?.role; return <Row key={id} justify="between"><Text>{name}</Text>
      <Select size="sm" clearable placeholder={say.usualNone} listWidth={220} value={as === undefined ? null : String(as)} onChange={role => set({ companions: [...usual.filter(one => one.companion !== id), ...role ? [{ companion: id, role: Number(role) }] : []] })} options={cast.roles.map(role => ({ value: String(role.id), label: role.name }))} /></Row>; })}</Stack> : <Text tone="subtle">{say.usualNone}</Text>}</Field>
    <Field label={say.memory} help={draft.memory === "documents" ? say.documentsHelp : undefined}><Segmented value={draft.memory ?? "daoris"} onChange={memory => set({ memory })} options={(["daoris", "documents", "none"] as const).map(value => ({ value, label: say.memories[value] }))} /></Field>
  </Editor>;
}

type One = { id: number; name: string };
/** All of one kind, each opened where it stands. `id` 0 is the one being made. */
function Kept<What extends One>({ all, open, make, summary, mark, form }: { all: readonly What[]; open: number | undefined; make: string; summary: (one: What) => ReactNode; mark: (one: What) => ReactNode; form: (one: What | undefined, done: () => void) => ReactNode }) {
  const { at, go } = useDesk(), show = (id?: number) => { if (at.to === "settings") go({ ...at, id }); };
  return <Stack gap={4}>
    <Row justify="end"><Button size="sm" variant={all.length ? "outline" : "solid"} icon="plus" onClick={() => show(0)}>{make}</Button></Row>
    {open === 0 && <SettingsRows label={make}><SettingsEntry title={make} open onOpenChange={() => show()}>{form(undefined, () => show())}</SettingsEntry></SettingsRows>}
    {all.length > 0 && <SettingsRows label={make}>{all.map(one => <SettingsEntry key={one.id} title={one.name} mark={mark(one)} summary={summary(one)} open={open === one.id} onOpenChange={on => show(on ? one.id : undefined)}>{form(one, () => show())}</SettingsEntry>)}</SettingsRows>}
    {!all.length && open !== 0 && <Empty title={make} art="folder" />}
  </Stack>;
}

export function Settings({ section = "general", id }: { section?: string; id?: number }) {
  const say = useSay(), words = say.settings, { go, back } = useDesk(), people = usePeople(), cast = useStore(state => state.cast)!, makers = useStore(state => state.makers), accounts = useStore(state => state.accounts);
  const lapsed = accounts.flatMap(({ accounts }) => accounts).filter(({ needsSignIn }) => needsSignIn).length;
  const pages = [
    { id: "general", title: words.general, description: words.generalNote, icon: "sliders" as const }, { id: "accounts", title: words.accounts, description: words.accountsNote, icon: "key" as const, waiting: lapsed, waitingLabel: say.accounts.needsSignIn },
    { id: "companions", title: words.companions, description: words.companionsNote, icon: "heart" as const, group: "cast" }, { id: "roles", title: words.roles, description: words.rolesNote, icon: "people" as const, group: "cast" }, { id: "projects", title: words.projects, description: words.projectsNote, icon: "folder" as const, group: "cast" },
  ];
  // The keys begin at the page that is open.
  const shell = useRef<HTMLDivElement>(null);
  useEffect(() => { shell.current?.querySelector<HTMLElement>("[role=tab][aria-selected=true]")?.focus({ preventScroll: true }); }, []);
  return <SettingsShell ref={shell} title={words.title} back={{ label: words.back, onBack: () => back ? back() : go({ to: "home" }), keys: "Escape" }} pages={pages} page={section} onPageChange={section => go({ to: "settings", section })}>
    {section === "general" ? <General /> : section === "accounts" ? <Accounts />
      : section === "companions" ? <Kept<Companion> all={cast.companions} open={id} make={say.people.addCompanion} summary={one => one.nature} mark={one => <ParticipantMark who={people.companion(one)} size="md" />} form={(was, done) => <CompanionForm was={was} done={done} />} />
      : section === "roles" ? <Kept<Role> all={cast.roles} open={id} make={say.people.addRole} summary={one => [makerName(makers, one.maker), one.model].filter(Boolean).join(" · ")} mark={one => <ParticipantMark who={people.role(one)} size="md" />} form={(was, done) => <RoleForm was={was} done={done} />} />
      : <Kept<Project> all={cast.projects} open={id} make={say.find.projects} summary={one => one.folder} mark={() => null} form={(was, done) => <ProjectForm was={was} done={done} />} />}
  </SettingsShell>;
}
