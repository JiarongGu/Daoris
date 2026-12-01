import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowList } from "../organisms/row-list.tsx";

function Section({ id }: { id: string }) {
  const row = useRow(id);
  if (!row) return null;
  return (
    <Box as="section" className="section" data={id}>
      <LabelCount label={show(row.title)} count={row.children.length} />
      {row.children.length > 0 ? <RowList parentId={id} /> : <Text tone="muted">{ui("home.empty")}</Text>}
    </Box>
  );
}

/// Home: the three sections the host chose and ordered, each a heading with its count over its rows. It draws what the root row names and nothing else.
export function Home() {
  const root = useRow("place/home");
  const sections = root?.children ?? [];
  return <Box className="place home">{sections.length === 0 ? <Text tone="muted">{ui("home.connecting")}</Text> : sections.map((id) => <Section key={id} id={id} />)}</Box>;
}
