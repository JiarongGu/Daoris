import { show, ui } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { RowList } from "./row-list.tsx";
import "./section.css";

/// A section the core chose: its title with how many stand under it, the acts it offers (Home's *Caught up*), and its rows in its order. Under a title that says
/// what waits on the owner the count is theirs, in amber.
export function Section({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  return (
    <Box as="section" className="section" data={id}>
      <Box className="section-head">
        <LabelCount label={show(row.title)} count={row.children.length} you={id === "section/waiting"} />
        <RowActs row={row} press={press} primary={false} />
      </Box>
      {row.children.length > 0 ? <RowList parentId={id} /> : <Text tone="faint">{ui("home.empty")}</Text>}
    </Box>
  );
}
