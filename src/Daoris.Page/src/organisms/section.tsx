import { show, ui } from "../core/translate.ts";
import { useMore, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowList } from "./row-list.tsx";

/// A section the host chose: its title with how many stand under it, a note it carries (earlier entries not shown, with the way to ask for them), and its rows
/// in its order. `card` draws them as decision cards.
export function Section({ id, card = false }: { id: string; card?: boolean }) {
  const row = useRow(id);
  const more = useMore();
  if (!row) return null;
  return (
    <Box as="section" className="section" data={id}>
      <LabelCount label={show(row.title)} count={row.children.length} />
      {row.detail ? <Box className="note"><Text tone="muted">{show(row.detail)}</Text><Button onClick={more}>{ui("page.more")}</Button></Box> : null}
      {row.children.length > 0 ? <RowList parentId={id} card={card} /> : <Text tone="muted">{ui("home.empty")}</Text>}
    </Box>
  );
}

/// The sections a place's root row names, in its order.
export function Sections({ root, card = [] }: { root: string; card?: string[] }) {
  const place = useRow(root);
  const sections = place?.children ?? [];
  return <Box className="place">{sections.length === 0 ? <Text tone="muted">{ui("home.connecting")}</Text> : sections.map((id) => <Section key={id} id={id} card={card.includes(id)} />)}</Box>;
}
