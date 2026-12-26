// Who is who: a companion, or a role that works in nobody's name. The same one is the same in every room.
import { useMemo } from "react";
import type { Participant } from "@daoris/ui/conversation";
import { useStore, type Cast, type Maker, type Seat } from "./store.ts";
import { useSay } from "./words.ts";

export type Role = Cast["roles"][number];
export type Companion = Cast["companions"][number];
export type Project = Cast["projects"][number];

export const makerName = (makers: readonly Maker[], agent: string) => makers.find(maker => maker.agent === agent)?.name ?? agent;

export interface People {
  me: Participant;
  seat: (seat: Pick<Seat, "name" | "role" | "companion">) => Participant;
  role: (role: Role) => Participant;
  companion: (companion: Companion, role?: number) => Participant;
}

export function usePeople(): People {
  const cast = useStore(state => state.cast), makers = useStore(state => state.makers), say = useSay();
  return useMemo(() => {
    const known = new Map<string, Participant>(), once = (key: string, make: () => Participant) => { if (!known.has(key)) known.set(key, make()); return known.get(key)!; };
    const roles = new Map(cast?.roles.map(role => [role.id, role]));
    const seat: People["seat"] = ({ name, role: id, companion }) => once(`${companion ?? ""}/${id}/${name}`, () => {
      const role = roles.get(id);
      return { id: companion === undefined ? `role/${id}` : `companion/${companion}`, name, role: companion === undefined ? undefined : role?.name, maker: role && makerName(makers, role.maker), model: role?.model };
    });
    return {
      me: { id: "me", name: say.me, kind: "person" }, seat,
      role: role => seat({ name: role.name, role: role.id }),
      companion: ({ id, name }, role = -1) => seat({ name, role, companion: id }),
    };
  }, [cast, makers, say]);
}
