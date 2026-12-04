import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Link } from "../atoms/button.tsx";
import { addressOf } from "../core/router.ts";
import { StateMark } from "../molecules/state-mark.tsx";
import "./status-bar.css";

function Item({ id }: { id: string }) {
  const row = useRow(id);
  if (!row || row.shape !== "Status") return null;
  return <Box className="status-item"><StateMark state={row.state} quiet>{row.opens ? <Link href={addressOf(row.opens)}>{show(row.title)}</Link> : <Text>{show(row.title)}</Text>}</StateMark></Box>;
}

/// The status bar: the rows of the core's shell that are status items, drawn as they are said (what waits on the owner, what moves, the accounts). The page computes
/// none of the numbers.
export function StatusBar() {
  const shell = useRow("place/shell");
  return <Box as="footer" className="status-bar" label={ui("status.label")}>{(shell?.children ?? []).map((id) => <Item key={id} id={id} />)}</Box>;
}
