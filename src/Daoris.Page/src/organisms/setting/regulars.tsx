import { useState, type ReactNode } from "react";
import { Select, TextField } from "@daoris/ui/forms";
import { OptionPicker } from "@daoris/ui/prompt";
import { Button, Icon, IconButton, InlineMessage, Row, StatusDot, Text, TextButton, Truncate } from "@daoris/ui/foundation";
import { SettingsConfirm, SettingsPart, SettingsRow, SettingsRows } from "@daoris/ui/preferences";
import type { Companion, Row as Line, SettingsView } from "../../gen/views.ts";
import { canName, grounds, groundOf, type Ground } from "../../core/handing.ts";
import type { Visit } from "../../core/navigation.ts";
import { assignTo, kindOf, lastPlace, postsOf, retire, standing, type Post, type Standing } from "../../core/posts.ts";
import { agentName } from "../../core/branches.ts";
import { alike, groundIn, regularsAt, scopeFor, usualIn } from "../../core/regulars.ts";
import { rolesIn, useRolesAt } from "../../core/roles.ts";
import { heldBy, lockOf, placeWords, regularOf, scopeLabel } from "../../core/settings.ts";
import type { Store } from "../../core/store.ts";
import { label, listed, ui } from "../../core/translate.ts";
import { CompanionAvatar } from "../../atoms/CompanionAvatar.tsx";
import { toneOf } from "../rail.tsx";
import { UnfinishedHere } from "../unfinished.tsx";
import { Editor, Saved, Unsaved } from "./parts.tsx";

type Part = { store: Store; view: SettingsView };
const icons = { workspace: "layers", repository: "folder", room: "hash" } as const;

/// What one companion usually does at one place, with every press that changes it. A project tells of its people this way, and a companion of their projects.
/// What the workspace says holds in its rooms and repositories until something else is said there. `name` tells the row from the others in the list.
function Entry({ store, view, person, one, command, title, name, kind, children }: Part & { person: Pick<Companion, "id" | "name">; one: Standing; command: string; title: ReactNode; name: string; kind?: string; children?: ReactNode }) {
  const { editor, actions } = store, { at, scope, usual, above } = one, key = "regulars." + person.id, workspace = at.workspace ?? "";
  const lock = lockOf({ store, view }, false, scope), held = heldBy({ store, view }, scope), draft = actions.draft("settings"), opened = draft.scope === scope && draft.key === key;
  // The roles are those of the place this line is of, which can have some that the settings on screen know nothing about.
  const { roles: there = rolesIn(view) } = useRolesAt(store, at);
  const same = alike(usual, above), roles = there.map(({ name, cast }) => ({ value: name, label: name, description: agentName(cast) || undefined })), shown = opened ? regularOf(draft.text) : undefined;
  if (usual?.role && !roles.some(({ value }) => value === usual.role)) roles.push({ value: usual.role, label: usual.role, description: undefined });
  return <SettingsRow data-command={command} title={title} locked={lock} from={[kind, usual && above && ui(same ? "regulars.follows" : "regulars.differs", { workspace })].filter(Boolean).join(" · ")}
    note={!usual ? ui("regulars.left") : opened ? undefined : usual.for} state={<Saved store={store} view={view} setting={key} scope={scope} />}
    control={!usual ? <Button size="sm" disabledReason={lock} aria-label={ui("regulars.back") + " " + name} onClick={() => void editor.post(person.id, at, above)}>{ui("regulars.back")}</Button> : !opened && <>
      <Select look="quiet" aria-label={ui("regulars.role") + " " + name} value={usual.role ?? ""} disabled={!!lock} listWidth={220}
        options={[{ value: "", label: ui("regulars.anyRole") }, ...roles]} onValueChange={role => void editor.post(person.id, at, { ...usual, role: role || undefined })} />
      <Button size="sm" disabledReason={held} aria-label={ui("regulars.for") + " " + name} onClick={() => editor.beginPost(person.id, at)}>{ui("regulars.for")}</Button>
      {above && !same && <Button size="sm" variant="ghost" disabledReason={lock} aria-label={ui("regulars.follow", { workspace }) + " " + name} onClick={() => void editor.post(person.id, at, above)}>{ui("regulars.follow", { workspace })}</Button>}
      {above ? <Button size="sm" variant="ghost" disabledReason={lock} aria-label={ui("regulars.leave") + " " + name} onClick={() => void editor.post(person.id, at)}>{ui("regulars.leave")}</Button>
        : <SettingsConfirm tone="accent" label={ui("regulars.leave") + " " + name} words={ui("regulars.leaving", { name: person.name, place: placeWords(at) })} confirm={ui("regulars.leave")} cancel={ui("press.cancel")}
          locked={lock} onConfirm={() => void editor.post(person.id, at)}>{ui("regulars.leave")}</SettingsConfirm>}
    </>}>
    {opened && <Editor store={store} view={view}><TextField autoFocus aria-label={ui("regulars.for") + " " + name} placeholder={ui("regulars.for.example")} value={shown?.for ?? ""}
      onValueChange={words => editor.edit({ text: JSON.stringify({ ...shown, for: words || undefined }) })} /></Editor>}
    <Unsaved store={store} view={view} setting={key} scope={scope} />
    {children}
  </SettingsRow>;
}

/// Whom the person usually works with at the project whose settings are open. Each press is saved at once, and an agent at work there finds it where it looks.
export function RegularsHere({ store, view }: Part) {
  const own = groundIn(view.selected.id, view.workspace), at: Ground = own.repository && !own.workspace ? grounds(store).find(({ repository }) => repository === own.repository) ?? own : own;
  const named = at.workspace && kindOf(at) !== "workspace" ? regularsAt(view, { workspace: at.workspace }) : [], everyone = new Set([...named, ...regularsAt(view, at)].map(({ companion }) => companion).concat(view.companions.map(({ id }) => id)));
  const here = [...everyone].map(id => ({ person: view.companions.find(one => one.id === id) ?? { id, name: ui("companion.gone") }, one: standing(store, id, at) })).filter(({ one }) => one.usual || one.above);
  const rest = view.companions.filter(({ id }) => !here.some(({ person }) => person.id === id)), lock = lockOf({ store, view });
  return <SettingsPart title={ui("regulars.title")} description={ui("regulars.help")} actions={<Button size="sm" variant="ghost" icon="heart" onClick={() => void store.editor.visit("companions")}>{ui("companion.manage")}</Button>}>
    <SettingsRows label={ui("regulars.title")}>
      {here.map(({ person, one }) => <Entry key={person.id} store={store} view={view} person={person} one={one} name={person.name} command={"setting/regulars." + person.id}
        title={<Row as="span" gap={2}><CompanionAvatar person={person} size={24} />{person.name}<IconButton size="xs" icon="arrowUpRight" label={ui("regulars.card", { name: person.name })} onClick={() => void store.editor.visit("companions", { key: person.id })} /></Row>} />)}
      {!view.companions.length ? <SettingsRow title={ui("companions.empty")} note={ui("regulars.noCompanions")} />
        : rest.length > 0 && <SettingsRow data-open="" data-command="addRegular" title={ui("regulars.add")} locked={lock} control={
          <Select aria-label={ui("regulars.add")} placeholder={ui("companion")} value={null} disabled={!!lock} listWidth={260} options={rest.map(({ id, name, instructions }) => ({ value: id, label: name, description: instructions.split("\n", 1)[0] || undefined }))}
            onValueChange={id => { if (id) void store.editor.post(id, at, {}); }} />} />}
    </SettingsRows>
    {!here.length && view.companions.length > 0 && <InlineMessage live={false}>{ui("regulars.none")}</InlineMessage>}
  </SettingsPart>;
}

const going = (work: Line[]) => work.filter(({ section }) => section !== "earlier");

/// What they are at, each line leading to its conversation. With nothing going on it is the last thing they did there.
function Work({ work, visit, place }: { work: Line[]; visit: Visit; /** Where a line is, unless that goes without saying. */ place: (row: Line) => string | undefined }) {
  const now = going(work), shown = now.length ? now.slice(0, 3) : work.slice(0, 1);
  return <>{shown.map(row => <Row key={row.id} gap={2}>
    <StatusDot tone={toneOf(row) ?? "neutral"} />
    <Row grow><TextButton tone="neutral" data-command={"at/" + row.id} onClick={() => visit(row.id)}><Truncate>{row.text?.split("\n", 1)[0] || row.id}</Truncate></TextButton></Row>
    <Text size="xs" tone="subtle">{[now.length ? label(row.detail) : ui("regulars.last"), place(row)].filter(Boolean).join(" · ")}</Text>
  </Row>)}
    {now.length > shown.length && <Text size="xs" tone="subtle">{ui("rail.more", { number: String(now.length - shown.length) })}</Text>}
  </>;
}

const some = 3;
const insideOf = (within: readonly Standing[]) => {
  const places = listed(within.slice(0, some).map(({ at }) => at.repository ?? at.room ?? ""));
  return within.length > some ? ui("regulars.within.more", { places, number: String(within.length) }) : ui("regulars.within", { places });
};

/// Where one companion works, told and changed from their own card: a new place, the role and the purpose at each, a room or a repository that differs from its
/// workspace, and the way out of one place or of all. Each press writes the settings of the place it is about.
export function Posts({ store, view, person, visit }: Part & { person: Companion; visit: Visit }) {
  const [apart, set] = useState<string[]>([]), { posts, free, loose } = postsOf(store, person.id), { editor } = store;
  const last = lastPlace(store, person.id), away = last && scopeFor(last)?.scope, usual = posts.filter(({ usual }) => usual).length;
  const entry = (one: Standing, children?: ReactNode) => <Entry key={one.scope} store={store} view={view} person={person} one={one} name={placeWords(one.at)} kind={scopeLabel(kindOf(one.at))} command={"post/" + one.scope}
    title={<Row as="span" gap={2}><Icon name={icons[kindOf(one.at)]} size={15} />{placeWords(one.at)}<IconButton size="xs" icon="arrowUpRight" label={ui("regulars.place", { place: placeWords(one.at) })} onClick={() => void editor.visit("roles", { ...scopeFor(one.at)!, workspace: one.at.workspace })} /></Row>}>{children}</Entry>;
  const inside = ({ within, scope }: Post) => {
    const rest = within.filter(one => !apart.includes(one.scope));
    return rest.length > 0 && <Row gap={2} wrap><Text size="sm" tone="subtle">{insideOf(rest)}</Text>
      <Select look="quiet" size="sm" aria-label={ui("regulars.apart") + " " + scope} placeholder={ui("regulars.apart")} value={null} listWidth={240} options={rest.map(({ scope, at }) => ({ value: scope, label: placeWords(at), icon: <Icon name={icons[kindOf(at)]} size={14} />, group: scopeLabel(kindOf(at)) }))}
        onValueChange={scope => { if (scope) set([...apart, scope]); }} /></Row>;
  };
  return <SettingsPart data-command="posts" title={ui("regulars.where")} description={ui(usual ? "regulars.where.help" : "regulars.where.none")} actions={
    <OptionPicker label={ui("regulars.assign") + " " + person.name} empty={ui("regulars.assign")} icon="plus" value={null} side="bottom" search={ui("regulars.assign.search")}
      options={free.map(({ scope, at, work }) => ({ id: scope, name: placeWords(at), icon: icons[kindOf(at)], group: work.length ? ui("regulars.worked") : scopeLabel(kindOf(at)),
        detail: kindOf(at) === "workspace" ? ui("regulars.whole") : at.repository ? at.workspace : undefined, unavailable: lockOf({ store, view }, false, scope) }))}
      creates={name => canName(name) && !posts.some(({ scope }) => scope === "workspaces/" + name) && !lockOf({ store, view }, false, "workspaces/" + name)}
      createLabel={name => ui("where.new", { name })} onCreate={workspace => void editor.post(person.id, { workspace }, {})}
      onChange={scope => { const one = free.find(one => one.scope === scope); if (one) void assignTo(store, person.id, one); }} />}>
    {away && !posts.some(({ scope }) => scope === away) && <Unsaved store={store} view={view} setting={"regulars." + person.id} scope={away} />}
    {(posts.length > 0 || loose.length > 0) && <SettingsRows label={ui("regulars.where") + " " + person.name}>
      {posts.flatMap(post => [
        entry(post, post.usual && <>{inside(post)}<Work work={post.work} visit={visit} place={row => { const at = groundOf(row); return scopeFor(at)?.scope === post.scope ? undefined : placeWords(at); }} />
          <UnfinishedHere store={store} visit={visit} places={[post, ...post.within].map(({ at }) => at)} name={person.name} hands={{ companion: person.id }} /></>),
        ...post.within.filter(({ scope }) => apart.includes(scope)).map(one => entry(one))])}
      {loose.length > 0 && <SettingsRow data-command="loose" title={ui("regulars.loose")} note={ui("regulars.loose.help")}><Work work={loose} visit={visit} place={row => placeWords(groundOf(row)) || ui("nav.assistant")} /></SettingsRow>}
    </SettingsRows>}
    {posts.length > 1 && <Row justify="end"><SettingsConfirm tone="accent" label={ui("regulars.retire") + " " + person.name} words={ui("regulars.retiring", { name: person.name, number: String(usual) })} confirm={ui("regulars.retire")} cancel={ui("press.cancel")}
      locked={lockOf({ store, view }, true)} onConfirm={() => void retire(store, person.id)}>{ui("regulars.retire")}</SettingsConfirm></Row>}
  </SettingsPart>;
}

/// Where they work, in the one line a closed card has for it.
export function placesLine(view: SettingsView, id: string, now: number) {
  const here = usualIn(view, id);
  return { now, words: [here.length ? listed(here) : ui("regulars.only"), now > 0 && ui("regulars.going", { number: String(now) })].filter(Boolean).join(" · ") };
}
