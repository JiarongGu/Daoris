import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Rail, RailChip } from "../organisms/rail.tsx";
import { RowView } from "../organisms/row-view.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// One ask: a bar saying where it stands (the ask's own state and how many of its quests closed), then the owner's words, the requirements each with its proofs, a lane
/// for each repository and what waits on what, as the core sends them; beside it the session rail, its Progress and Changes cards grouped by repository (a chip in the bar
/// where the rail is hidden). An ask that is not there has only its header, which says so.
export function Ask({ place }: { place: string }) {
  const main = useRow("region/main");
  const header = useRow(main?.children[0] ?? "");
  const head = useRow(header?.children[0] ?? "");
  const title = head ? show(head.title) : header?.detail ? show(header.detail) : ui("home.connecting");
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />} rail={<Rail />}>
      <Reading bar={<Bar title={title} sub={head?.detail ? show(head.detail) : undefined} mark={head ? <StateMark state={head.state} /> : undefined} end={<RailChip />} />}>
        {(main?.children ?? []).slice(1).map((id) => <RowView key={id} id={id} />)}
      </Reading>
    </Shell>
  );
}
