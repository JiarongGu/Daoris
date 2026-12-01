import { Sections } from "../organisms/section.tsx";

/// Home: the three sections the host chose and ordered, each a heading with its count over its rows; what waits on the owner is drawn as decision cards.
export function Home() {
  return <Sections root="place/home" card={["section/waiting"]} />;
}
