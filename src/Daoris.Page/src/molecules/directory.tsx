import { useMemo, useRef, useState, type ReactNode } from "react";
import { FormsProvider, SearchField, en, zh } from "@daoris/ui/forms";
import { Button, TextButton } from "@daoris/ui/foundation";
import { Dialog } from "@daoris/ui/navigation";
import { RecipientPicker, RecipientSeats, type Recipient } from "@daoris/ui/prompt";
import type { SettingsView } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import type { Ground } from "../core/handing.ts";
import { matching } from "../core/settings.ts";
import { rolesIn, useRolesAt, type PlacedRole } from "../core/roles.ts";
import type { Store } from "../core/store.ts";
import { lang, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { matesOf, roleId } from "./who.tsx";
import "./directory.css";

/// The one list of companions and roles, wherever somebody is chosen: a search on top, and cards that the keys reach from it. Only the cards scroll.

export function useSearch() {
  const [search, write] = useState(""), field = useRef<HTMLInputElement>(null), list = useRef<HTMLElement>(null);
  const fits = matching(search);
  const visible = (item: Recipient) => fits(item.who.name, item.who.role, item.duty, item.scope, item.note);
  return { search, write, field, list, visible };
}

/// Enter in the search takes the first match, or the name as it is written where nothing matches. On whoever stands already, and with nothing searched for, it
/// is `done`: a second press never takes back what the first one chose.
export function Browser({ state, count, submit, done, children }: {
  /** How many there are before the search. */ count: number; state: ReturnType<typeof useSearch>; submit?: () => void; done: () => void; children: ReactNode;
}) {
  const { search, write, list, field } = state;
  return <FormsProvider words={lang === "zh-Hans" ? zh : en}>
    <Box data-page-slot="" data-directory={count > 6 ? "long" : ""} onKeyDown={event => {
      if (event.nativeEvent.isComposing || event.altKey || event.metaKey) return;
      const input = event.target === field.current;
      if (input && event.key === "Escape" && search) { event.stopPropagation(); write(""); return; }
      if (!event.key.startsWith("Arrow") && event.key !== "Enter") return;
      const buttons = [...list.current?.querySelectorAll<HTMLButtonElement>(".du-prompt-seat-open:enabled") ?? []];
      const index = buttons.indexOf(event.target as HTMLButtonElement);
      if (input && event.key === "Enter") {
        event.preventDefault();
        const [first] = buttons;
        if (!search.trim() || first?.ariaPressed === "true") done();
        else if (first) first.click();
        else submit?.();
        return;
      }
      if (!buttons.length || (input ? event.key !== "ArrowDown" : index < 0)) return;
      const columns = buttons.findIndex(one => one.getBoundingClientRect().y > buttons[0]!.getBoundingClientRect().y + 2);
      const step = columns > 0 ? columns : buttons.length;
      const offset = ({ ArrowRight: 1, ArrowLeft: -1, ArrowDown: step, ArrowUp: -step } as Record<string, number>)[event.key];
      if (!offset) return;
      event.preventDefault();
      const next = input ? 0 : index + offset;
      if (next < 0) field.current?.focus();
      else buttons[Math.min(next, buttons.length - 1)]?.focus();
    }}>
      <SearchField ref={field} aria-label={ui("directory.search")} placeholder={ui("directory.search")} value={search}
        onValueChange={text => { write(text); list.current?.scrollTo(0, 0); }} />
      {children}
    </Box>
  </FormsProvider>;
}

/// What the search leaves, under everything that stays in place above it.
export const Results = ({ state, children }: { state: ReturnType<typeof useSearch>; children: ReactNode }) =>
  <Box data-directory-results="" layout="stack" reference={state.list}>{children}</Box>;

type RoleSource = { view: SettingsView; defaults?: boolean } | { store: Store; at: Ground };

/// In Settings the list is the one being edited. A task has its own destination, which can be different for each part.
export function RoleField({ source, value, edit, custom = true }: {
  source: RoleSource; value?: string; edit: (name: string) => void; custom?: boolean;
}) {
  const [open, show] = useState(false);
  const current = value || ("defaults" in source && source.defaults ? ui("settings.defaults") : ui("start.roleHint"));
  const choose = (name: string) => { edit(name); show(false); };
  return <>
    <Button variant="outline" icon="people" data-command="choose-role" aria-haspopup="dialog" aria-label={ui("role") + " · " + current}
      onClick={() => show(true)}>{current}</Button>
    <Dialog width="lg" title={ui("directory.roles")} open={open} onOpenChange={show}
      footerStart={custom && value ? <TextButton onClick={() => choose("")}>{ui("directory.clear")}</TextButton> : undefined}>
      {open && ("view" in source
        ? <RoleList roles={rolesIn(source.view)} value={value} defaults={source.defaults} custom={custom} choose={choose} done={() => show(false)} />
        : <TaskRoles store={source.store} at={source.at} value={value} choose={choose} done={() => show(false)} />)}
    </Dialog>
  </>;
}

type Single = { value?: string; choose: (name: string) => void; /** Leaves what stands. */ done: () => void };

function TaskRoles({ store, at, value, choose, done }: Single & { store: Store; at: Ground }) {
  const { roles, reading, refusal, again } = useRolesAt(store, at);
  return <>
    {refusal && <TextButton onClick={again}>{say(refusal.words)} · {ui("retry")}</TextButton>}
    <RoleList roles={roles ?? []} value={value} custom choose={choose} done={done} reading={reading} />
  </>;
}

function RoleList({ roles, value, choose, done, custom, defaults, reading }: Single & {
  roles: readonly PlacedRole[]; custom: boolean; defaults?: boolean; reading?: boolean;
}) {
  const people = useMemo<Recipient[]>(() => roles.map(({ name, cast, duty }) => ({
    who: { id: roleId(name), kind: "agent", name, maker: cast.provider, model: cast.model }, note: agentName(cast), duty, alone: true,
  })), [roles]);
  return <One label={ui("role")} people={people} value={value === undefined ? undefined : roleId(value)}
    custom={custom} defaults={defaults} reading={reading} choose={id => choose(id.slice(roleId("").length))} done={done} />;
}

function One({ label, people, value, choose, done, custom, defaults, reading }: Single & {
  label: string; people: Recipient[]; custom?: boolean; defaults?: boolean; reading?: boolean;
}) {
  const state = useSearch(), term = state.search.trim();
  const matches = people.filter(state.visible);
  if (defaults && !term) matches.unshift({ who: { id: roleId(""), name: ui("settings.defaults"), kind: "agent" }, alone: true });
  const submit = custom && term && !reading && !people.some(item => item.who.name === term) ? () => choose(roleId(term)) : undefined;
  return <Browser state={state} count={people.length} submit={submit} done={done}>
    <Results state={state}>
      {matches.length ? <RecipientSeats grid label={label} people={matches} value={value === undefined ? [] : [value]}
        onChange={ids => choose(ids[0]!)} />
        : <Text tone="muted">{ui(reading ? "loading" : term ? "directory.none" : "directory.empty")}</Text>}
      {submit && <Box layout="toolbar"><TextButton tone="neutral" onClick={submit}>{ui("directory.use", { role: term })}</TextButton></Box>}
    </Results>
  </Browser>;
}

/// Who takes a part of the work up. The role says what they do there and may do, so either is changed without the other. Until the person has named someone in
/// Settings nobody in particular does, and there is nothing to choose.
export function Who({ store, at, companion, choose }: { store: Store; /** Where the work goes. */ at: Ground; companion?: string; choose: (id?: string) => void }) {
  const [open, show] = useState(false);
  const mates = matesOf(store.read(), at, companion ? [{ companion, role: "" }] : []);
  if (!mates.length) return null;
  const selected = mates.find(mate => mate.id === companion)?.who.id;
  const pick = (id?: string) => { choose(mates.find(mate => mate.who.id === id)?.id); show(false); };
  return <>
    <RecipientPicker browse={() => show(true)} label={ui("companion")} people={mates} value={selected ? [selected] : []}
      everyone={ui("companion")} everyoneIcon="person" />
    <Dialog width="lg" title={ui("companion")} open={open} onOpenChange={show}
      footerStart={companion && <TextButton tone="neutral" onClick={() => pick()}>{ui("companion.none")}</TextButton>}>
      {open && <One label={ui("companion")} people={mates.map(mate => ({ ...mate, alone: true }))} value={selected} choose={pick} done={() => show(false)} />}
    </Dialog>
  </>;
}
