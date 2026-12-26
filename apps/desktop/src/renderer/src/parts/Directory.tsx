// Whom new work is with: companions and roles in one place, looked through and chosen at once. And the way in for somebody who
// has not signed in anywhere yet.
import { useState, type KeyboardEvent, type ReactNode } from "react";
import { SearchField } from "@daoris/ui/forms";
import { Avatar, Button, Row, Segments, Stack, Text, TextButton, useToast } from "@daoris/ui/foundation";
import { Dialog } from "@daoris/ui/navigation";
import { RecipientParts, RecipientSeats, type Recipient } from "@daoris/ui/prompt";
import { leaveSignIn, signIn, useSigningIn } from "../core/accounts.ts";
import { useDesk, type Chosen } from "../core/desk.ts";
import { makerName, usePeople } from "../core/people.ts";
import { useStore } from "../core/store.ts";
import { useSay } from "../core/words.ts";

/** What stands under the box until there is an account, and whether the team can be given anything. */
export function useSignIn(): { offers: ReactNode; ready: boolean } {
  const say = useSay(), { go } = useDesk(), accounts = useStore(state => state.accounts), makers = useStore(state => state.makers), under = useSigningIn(), toast = useToast();
  if (accounts.some(({ accounts }) => accounts.some(({ needsSignIn }) => !needsSignIn))) return { offers: undefined, ready: true };
  const begin = (agent: string) => void signIn(agent).catch((error: Error) => toast.show({ title: error.message, tone: "danger" }));
  return { ready: false, offers: under ? <Row justify="center"><Text tone="subtle">{say.accounts.signingIn}</Text><Button size="sm" onClick={() => void leaveSignIn()}>{say.accounts.cancel}</Button></Row>
    : <Row justify="center" wrap><Text tone="subtle">{say.start.connect}</Text>
      {accounts.map(({ agent }) => <Button key={agent} icon={<Avatar name={makerName(makers, agent)} size="xs" kind="agent" decorative />} onClick={() => begin(agent)}>{makerName(makers, agent)}</Button>)}
      <TextButton onClick={() => go({ to: "settings", section: "accounts" })}>{say.start.manage}</TextButton></Row> };
}

/** Everybody there is, as the lists that offer them want it. */
export function useRecipients() {
  const people = usePeople(), cast = useStore(state => state.cast)!, makers = useStore(state => state.makers), say = useSay();
  const runs = (id: number) => { const role = cast.roles.find(one => one.id === id); return role && [makerName(makers, role.maker), role.model].filter(Boolean).join(" · "); };
  const companions = cast.companions.map((one): Recipient & { companion: number } => ({ who: people.companion(one), duty: one.nature, note: say.people.companion, companion: one.id }));
  const roles = cast.roles.map((one): Recipient & { role: number } => ({ who: people.role(one), duty: one.work.split("\n")[0], note: runs(one.id), alone: true, role: one.id }));
  return { companions, roles };
}

export function Directory({ open, onClose }: { open: boolean; onClose: () => void }) {
  const say = useSay(), { start, setStart, go } = useDesk(), { companions, roles } = useRecipients(), cast = useStore(state => state.cast)!;
  const [group, show] = useState<"all" | "companions" | "roles">("all"), [query, seek] = useState("");
  const usual = (companion: number) => cast.projects.find(({ id }) => id === start.project)?.companions?.find(one => one.companion === companion)?.role ?? cast.roles[0]?.id;
  const visible = ({ who, duty, note }: Recipient) => [who.name, who.role, who.maker, who.model, duty, note].join("\n").toLowerCase().includes(query.trim().toLowerCase());
  const mates = companions.filter(visible), parts = roles.filter(visible), shown: Recipient[] = [...group === "roles" ? [] : mates, ...group === "companions" ? [] : parts];
  const chosen = start.people.flatMap(({ companion, role }) => (companion === undefined ? roles.find(one => one.role === role) : companions.find(one => one.companion === companion))?.who.id ?? []);
  const choose = (ids: string[]) => setStart({ ...start, people: ids.flatMap((id): Chosen[] => {
    const mate = companions.find(({ who }) => who.id === id), part = roles.find(({ who }) => who.id === id), role = mate && (start.people.find(one => one.companion === mate.companion)?.role ?? usual(mate.companion));
    return part ? [{ role: part.role }] : mate && role !== undefined ? [{ companion: mate.companion, role }] : [];
  }) });
  const come = start.people.flatMap(({ companion, role }) => { const mate = companions.find(one => one.companion === companion); return mate ? [{ who: mate.who, part: cast.roles.find(({ id }) => id === role)?.name ?? "" }] : []; });
  const keyed = (event: KeyboardEvent) => { if (event.key === "Enter" && !event.nativeEvent.isComposing && shown[0]) { event.preventDefault(); if (chosen.length) onClose(); else choose([shown[0].who.id]); } };
  const manage = () => { onClose(); go({ to: "settings", section: group === "companions" ? "companions" : "roles" }); };
  return <Dialog open={open} width="lg" title={say.people.title} onOpenChange={onClose} footerStart={<TextButton tone="neutral" onClick={() => { setStart({ ...start, people: [] }); onClose(); }}>{say.people.team}</TextButton>}
    footer={<Button variant="solid" onClick={onClose}>{say.people.done}</Button>}>
    <Stack gap={4}>
      <SearchField block autoFocus label={say.people.search} value={query} onChange={seek} onKeyDown={keyed} />
      <Row justify="between" wrap>
        <Segments size="sm" label={say.people.title} value={group} onChange={show} options={[{ value: "all", label: `${say.people.all} ${mates.length + parts.length}` }, { value: "companions", label: `${say.people.companions} ${mates.length}` }, { value: "roles", label: `${say.people.roles} ${parts.length}` }]} />
        <Row>{come.length > 0 && <RecipientParts people={come} parts={roles} onChange={(id, part) => {
          const mate = companions.find(({ who }) => who.id === id), role = cast.roles.find(({ name }) => name === part);
          if (mate && role) setStart({ ...start, people: start.people.map(one => one.companion === mate.companion ? { ...one, role: role.id } : one) });
        }} />}<Button size="sm" variant="ghost" icon="sliders" onClick={manage}>{say.people.manage}</Button></Row>
      </Row>
      {shown.length ? <RecipientSeats grid label={say.people.title} people={shown} value={chosen} activePart={start.people[0]?.companion === undefined ? cast.roles.find(({ id }) => id === start.people[0]?.role)?.name : undefined} onChange={choose} /> : <Text tone="subtle">{say.people.none}</Text>}
      <Row><TextButton icon="plus" onClick={() => { onClose(); go({ to: "settings", section: "companions", id: 0 }); }}>{say.people.addCompanion}</TextButton><TextButton icon="plus" onClick={() => { onClose(); go({ to: "settings", section: "roles", id: 0 }); }}>{say.people.addRole}</TextButton></Row>
    </Stack>
  </Dialog>;
}
