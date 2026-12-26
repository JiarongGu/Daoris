// Everybody who works here, what each is on now, and the way to speak to them.
import { useMemo } from "react";
import type { Participant } from "@daoris/ui/conversation";
import { Button, IconButton, Section, Stack, Text } from "@daoris/ui/foundation";
import { CrewLine } from "@daoris/ui/operations";
import { titleOf, useDesk, type Chosen } from "../core/desk.ts";
import { usePeople } from "../core/people.ts";
import { useStore, type Room, type Seat } from "../core/store.ts";
import { useSay } from "../core/words.ts";

export function Members() {
  const say = useSay(), people = usePeople(), { go, setStart } = useDesk(), cast = useStore(state => state.cast)!, rooms = useStore(state => state.rooms), waiting = useStore(state => state.waiting);
  const seated = useMemo(() => rooms.flatMap(room => room.seats.map(seat => ({ room, seat }))), [rooms]), asks = new Set(waiting.map(({ from }) => from));
  const line = (who: Participant, chosen: Chosen, section: string, id: number, note: string | undefined, sits: (seat: Seat) => boolean) => {
    const at = seated.filter(({ seat }) => sits(seat)), busy = at.filter(({ seat }) => seat.since !== undefined), wants = at.find(({ seat }) => asks.has(seat.id)), held = busy.find(({ seat }) => seat.waits), [now] = wants ? [wants] : busy;
    const last = at.reduce<Room | undefined>((last, { room }) => !last || (room.last?.at ?? 0) > (last.last?.at ?? 0) ? room : last, undefined);
    return <CrewLine key={who.id} who={who} turn={wants ? "you" : held ? "held" : busy.length ? "busy" : "free"} said={now ? undefined : say.members.resting} at={now?.seat.since ?? last?.last?.at} lines={[now ? titleOf(now.room) : note]}
      hint={now && titleOf(now.room)} onClick={() => now ? go({ to: "room", room: now.room.id }) : go({ to: "settings", section, id })}
      actions={<><IconButton size="sm" icon="chat" label={say.nav.start} onClick={() => { setStart({ people: [chosen] }); go({ to: "start" }); }} /><IconButton size="sm" icon="sliders" label={say.nav.settings} onClick={() => go({ to: "settings", section, id })} /></>} />;
  };
  const add = (section: string, label: string) => <Button size="sm" icon="plus" onClick={() => go({ to: "settings", section, id: 0 })}>{label}</Button>;
  return <Stack gap={8}>
    <Section title={say.members.companions} actions={add("companions", say.people.addCompanion)}>
      {cast.companions.length ? <div>{cast.companions.map(one => line(people.companion(one), { companion: one.id, role: cast.roles[0]?.id ?? 0 }, "companions", one.id, one.nature, seat => seat.companion === one.id))}</div> : <Text tone="subtle">{say.members.none}</Text>}
    </Section>
    <Section title={say.members.roles} actions={add("roles", say.people.addRole)}>
      <div>{cast.roles.map(one => line(people.role(one), { role: one.id }, "roles", one.id, one.work.split("\n")[0], seat => seat.role === one.id && seat.companion === undefined))}</div>
    </Section>
  </Stack>;
}
