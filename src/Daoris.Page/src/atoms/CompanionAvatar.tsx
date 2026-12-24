import { Avatar, hueOf } from "@daoris/ui/foundation";
import type { Companion } from "../gen/views.ts";

/// Someone the person works with, by the picture they were given. Without one, or where it cannot be drawn, by the letters of their name on a colour that goes
/// with their id, which is the one a chat marks them with and which no renaming changes. Their name usually stands beside it. Where it does not, `label` says it.
export function CompanionAvatar({ person, size = 32, label }: { person: Pick<Companion, "id" | "name" | "avatar">; size?: number; label?: boolean }) {
  return <Avatar name={person.name} src={person.avatar} size={size} shape="square" hue={hueOf("seat/" + person.id)} decorative={!label} />;
}
