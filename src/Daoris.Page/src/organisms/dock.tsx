import type { Row } from "../gen/contract.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Composer } from "./composer.tsx";
import { UsageRing } from "./rail.tsx";
import { RowView } from "./row-view.tsx";
import "./dock.css";

/// What stays in view under the reading column: the waits on the owner that are still open (oldest first, each with its press), the words queued for the end of the
/// turn (each to send now, edit or remove), and the composer where the line takes words. The core chooses and orders them; once a wait is settled it leaves for the story.
export function Dock({ line }: { line: Row }) {
  const waits = useRow("section/waits");
  const queued = useRow("section/queued");
  return (
    <Box className="dock">
      {(waits?.children ?? []).map((id) => <RowView key={id} id={id} />)}
      {(queued?.children ?? []).map((id) => <RowView key={id} id={id} />)}
      {line.form ? <Composer id={line.id} /> : null}
      <UsageRing />
    </Box>
  );
}
