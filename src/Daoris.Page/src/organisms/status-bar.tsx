import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { marked } from "../core/filter.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Link } from "../atoms/button.tsx";
import { addressOf } from "../core/router.ts";
import { StateMark } from "../molecules/state-mark.tsx";
import "./status-bar.css";

function Item({ id, right }: { id: string; right: boolean }) {
  const row = useRow(id);
  if (!row || row.shape !== "Status" || marked(row, "right") !== right) return null;
  return <Box className="status-item"><StateMark state={row.state} quiet>{row.opens ? <Link href={addressOf(row.opens)}>{show(row.title)}</Link> : <Text>{show(row.title)}</Text>}</StateMark></Box>;
}

/// The status bar: the rows of the core's shell that are status items, drawn as they are said. On the left the machine and the company (what works, what waits for the machine, the accounts
/// ready); on the right, marked so by the host, the open session (who works at what, and the tier that ran). The page computes none of the numbers.
export function StatusBar() {
  const items = useRow("place/shell")?.children ?? [];
  return (
    <Box as="footer" className="status-bar" label={ui("status.label")}>
      {items.map((id) => <Item key={id} id={id} right={false} />)}
      <Box className="status-right">{items.map((id) => <Item key={id} id={id} right />)}</Box>
    </Box>
  );
}
