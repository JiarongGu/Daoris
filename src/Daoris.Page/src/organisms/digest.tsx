import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import "./digest.css";

/// Brings a row of the place into view: the story entry a digest line names.
function jump(id: string): void {
  document.querySelector(`[data-row="${CSS.escape(id)}"]`)?.scrollIntoView({ block: "center" });
}

/// One counted line; a press brings the first entry of its kind (the row it names) into view.
function DigestLine({ id }: { id: string }) {
  const row = useRow(id);
  if (!row) return null;
  const entry = row.children[0];
  return <Box as="li"><Button variant="ghost" size="sm" onClick={() => entry && jump(entry)}>{show(row.title)}</Button></Box>;
}

/// What happened since the owner left, counted by the core and stood at the place where they left off: one press on a line brings its first entry into view.
export function Digest({ row }: { row: Row }) {
  return (
    <Card as="section" className="digest" data={row.id}>
      <Heading level={3}>{show(row.title)}</Heading>
      <Box as="ul" className="digest-lines">{row.children.map((id) => <DigestLine key={id} id={id} />)}</Box>
    </Card>
  );
}
