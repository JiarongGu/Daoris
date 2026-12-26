// What waits for the person. One is open and can be answered where it stands, the others take a line each.
import { useMemo } from "react";
import { Empty, TextButton } from "@daoris/ui/foundation";
import { RequestList, type RequestItem } from "@daoris/ui/prompt";
import { wantOf } from "../core/calls.ts";
import { titleOf, useDesk } from "../core/desk.ts";
import { usePeople } from "../core/people.ts";
import { useStore } from "../core/store.ts";
import { useSay } from "../core/words.ts";
import { WaitingCard } from "../parts/Waiting.tsx";

export function Inbox({ inline }: { /** Among other things on a page: with nothing waiting it is not there. */ inline?: boolean }) {
  const say = useSay(), people = usePeople(), { go } = useDesk(), waiting = useStore(state => state.waiting), rooms = useStore(state => state.rooms);
  const roomOf = (from: number) => rooms.find(({ seats }) => seats.some(({ id }) => id === from));
  const items = useMemo(() => waiting.map((wait): RequestItem => {
    const room = roomOf(wait.from), seat = room?.seats.find(({ id }) => id === wait.from);
    return { id: String(wait.seq), from: seat ? people.seat(seat) : { id: String(wait.from), name: wait.name }, title: wantOf(wait, room?.folder ?? "", say), about: room && titleOf(room), writes: !wait.options?.length };
  }), [waiting, rooms, people, say]);
  if (!items.length) return inline ? null : <Empty layout="page" art="inbox" title={say.waiting.none} />;
  return <RequestList title={say.waiting.title} items={items}>{({ id }) => {
    const wait = waiting.find(({ seq }) => String(seq) === id), room = wait && roomOf(wait.from);
    return wait && <WaitingCard wait={wait} overComposer={false} about={room && <TextButton onClick={() => go({ to: "room", room: room.id })}>{titleOf(room)}</TextButton>} />;
  }}</RequestList>;
}
