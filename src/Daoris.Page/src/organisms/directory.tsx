import { useState } from "react";
import { Segmented } from "@daoris/ui/forms";
import { Button, TextButton } from "@daoris/ui/foundation";
import { Dialog } from "@daoris/ui/navigation";
import { RecipientParts, RecipientPicker, RecipientSeats, type Recipient } from "@daoris/ui/prompt";
import type { Visit } from "../core/navigation.ts";
import { address, assign, everyone, gather, siteAt } from "../core/opening.ts";
import { groundAt, scopeFor } from "../core/regulars.ts";
import { rolesHere } from "../core/roles.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Browser, Results, useSearch } from "../molecules/directory.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Preview } from "../molecules/preview.tsx";
import { chosenIn, matesOf, namedRole, roleId, rolesOf } from "../molecules/who.tsx";

type Group = "all" | "mates" | "roles" | "here";

function roster(store: Store, browsing = false) {
  const screen = store.read(), draft = store.actions.draft("home"), called = chosenIn(store);
  const mates = browsing || called.length ? matesOf(screen, groundAt(siteAt(store)), called) : [];
  const roles = browsing || called.length || draft.role ? rolesOf(store) : [];
  const chosen = called.flatMap(({ companion, role }) => {
    const mate = mates.find(one => one.id === companion);
    return mate ? [{ who: mate.who, part: role, id: mate.id }] : [];
  });
  const value = chosen.map(({ who }) => who.id);
  const named = !chosen.length && (!!draft.direct || !!draft.role?.trim());
  const current = named ? draft.role?.trim() || ui("home.direct") : "";
  return { mates, roles, chosen, value, current };
}

/// The two names beside Send, and the whole directory that both of them open.
export function useDirectory(store: Store, visit: Visit, done: () => void) {
  const [group, open] = useState<Group | undefined>(() => store.actions.operation("home", "preview") ? "roles" : undefined);
  const { mates, roles, chosen, value, current } = roster(store);
  const people: Recipient[] = [...mates, ...roles];
  if (current && !roles.some(item => item.who.name === current))
    people.push(namedRole(current));
  const finish = () => { open(undefined); requestAnimationFrame(done); };
  return {
    to: <RecipientPicker people={people} value={current ? [roleId(current)] : value} everyone={ui("directory.title")}
      browse={() => open("all")} />,
    as: chosen.length > 0 && <RecipientParts people={chosen} parts={roles} browse={() => open("roles")} />,
    directory: <Dialog open={!!group} width="lg" title={ui("directory.title")} onOpenChange={() => open(undefined)}
      footerStart={<TextButton tone="neutral" data-command="everyone" onClick={() => { everyone(store); finish(); }}>{ui("directory.team")}</TextButton>}
      footer={<Button data-command="directory-done" variant="solid" onClick={finish}>{ui("directory.done")}</Button>}>
      {group && <Directory store={store} visit={visit} initial={group} done={finish} />}
    </Dialog>,
  };
}

// A card has one short line under the name. What stops a role comes first in it, and what the role is for keeps its own place below.
const card = ({ unavailable, note, ...role }: Recipient): Recipient => ({ ...role, note: [unavailable, note].filter(Boolean).join(" · ") });

/// Whom the words go to, looked through and changed at once. Everything chosen here is already in the draft, so leaving it loses nothing.
export function Directory({ store, visit, done, initial = "all" }: { store: Store; visit: Visit; done: () => void; initial?: Group }) {
  const screen = store.read(), { actions } = store, draft = actions.draft("home");
  const { mates, roles, chosen, value } = roster(store, true);
  const [group, show] = useState<Group>(initial), [person, select] = useState<string>();
  const state = useSearch(), { search, write, visible, field, list } = state;
  const target = chosen.find(({ id }) => id === person) ?? chosen[0], role = target?.part ?? draft.role?.trim();
  const preview = actions.operation("home", "preview");
  const forget = () => { if (preview) actions.forget("home", "preview"); };
  const chooseRole = (name: string) => {
    forget();
    if (target) assign(store, target.id, name);
    else if (!draft.direct && role) everyone(store, name);
    else address(store, name);
  };
  const choose = (ids: string[]) => {
    const picked = roles.find(item => item.who.id === ids[0]);
    if (picked) return chooseRole(picked.who.name);
    const friends = ids.flatMap(id => mates.find(mate => mate.who.id === id)?.id ?? []);
    forget();
    gather(store, friends);
    select(friends.at(-1));
  };
  const friends = mates.filter(visible), parts = roles.filter(visible).map(card);
  const scoped = parts.filter(part => part.scope);
  const shown = group === "mates" ? friends : group === "roles" ? parts : group === "here" && roles.some(part => part.scope) ? scoped : [...friends, ...parts];
  const book = rolesHere(store), scope = book.at && scopeFor(book.at);
  const term = search.trim(), custom = term && group !== "mates" && !roles.some(item => item.who.name === term) && !book.reading;
  const newMate = !mates.length || group === "mates", newRole = !roles.length || group === "roles";
  const manage = () => {
    if (group === "mates") return visit("settings", "companions");
    if (!scope) return visit("settings", "roles");
    void store.editor.visit("roles", { ...scope, workspace: scope.workspace });
    visit("settings");
  };
  function filter(next: Group) {
    show(next);
    list.current?.scrollTo(0, 0);
    field.current?.focus();
  }
  return <Browser state={state} count={mates.length + roles.length} submit={custom ? () => role === term ? done() : chooseRole(term) : undefined} done={done}>
      <Box layout="split">
        <Segmented size="sm" aria-label={ui("start.who")} value={group} onValueChange={filter}
          options={([["all", friends.length + parts.length], ["mates", friends.length], ["roles", parts.length], ["here", scoped.length]] as const)
            .filter(([value]) => value !== "here" || roles.some(part => part.scope))
            .map(([value, count]) => ({ value, label: ui(`directory.${value}`) + " " + count }))} />
        <Button size="sm" variant="ghost" icon="sliders" onClick={manage}>{ui("directory.manage")}</Button>
      </Box>
      {book.refusal && <Box layout="split"><Text tone="warning">{say(book.refusal.words)}</Text><TextButton onClick={() => book.at && void store.roles.ask(book.at)}>{ui("retry")}</TextButton></Box>}
      {(target || role || preview) && <Box layout="split" region="directory-choice" fill="sunken" padding="compact">
        <Box layout="toolbar">
          {chosen.length > 1 && chosen.map(({ id, who }) => <Button key={id} size="xs" variant={id === target?.id ? "soft" : "ghost"}
            aria-pressed={id === target?.id} onClick={() => { forget(); select(id); write(""); filter("roles"); }}>{who.name}</Button>)}
          {target && <Text tone="muted">{ui("directory.assign", { who: target.who.name })}</Text>}
          <Text tone="strong">{role || ui("start.roleHint")}</Text>
        </Box>
        {role && <TextButton data-command="preview" busy={actions.busy("home", "preview")} aria-expanded={!!preview?.reply?.preview}
          onClick={() => {
            if (preview?.reply?.preview) return forget();
            const { folder, workspace, repository, room } = draft;
            void actions.run("home", screen.rows.get("place/home")!.version, "preview", { role, companion: target?.id, folder, workspace, repository, room });
            list.current?.scrollTo(0, 0);
          }}>{ui(preview?.reply?.preview ? "show.less" : "press.preview")}</TextButton>}
      </Box>}
      <Results state={state}>
        {preview && draft.folder && <Text tone="muted">{draft.folder}</Text>}
        {preview?.reply?.preview ? <Preview preview={preview.reply.preview} /> : preview && <Feedback actions={actions} row="home" names={["preview"]} />}
        {shown.length ? <RecipientSeats grid label={ui("start.who")} people={shown} value={value} activePart={role} onChange={choose} />
          : <Text tone="muted">{ui(book.reading ? "loading" : term ? "directory.none" : "directory.empty")}</Text>}
        {(custom || newMate || newRole) && <Box layout="toolbar">
          {custom && <TextButton tone="neutral" onClick={() => chooseRole(term)}>{ui("directory.use", { role: term })}</TextButton>}
          {newMate && <TextButton icon="personAdd" onClick={() => visit("settings", "companions")}>{ui("companions.add")}</TextButton>}
          {newRole && <TextButton icon="plus" onClick={manage}>{ui("roles.create")}</TextButton>}
        </Box>}
      </Results>
  </Browser>;
}
