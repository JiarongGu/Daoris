import { Sections } from "../organisms/section.tsx";

/// Sessions: the lines the host listed, newest first, each with its parts under it; a line's title opens its panel.
export function Sessions() {
  return <Sections root="place/sessions" />;
}

/// One line's panel: its header (state, what it waits on, its parts with agent, account and tier) and its story in time order, the newest entries, with the
/// way to ask for earlier ones.
export function Session({ place }: { place: string }) {
  return <Sections root={`place/${place}`} />;
}
