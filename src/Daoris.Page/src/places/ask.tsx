import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Rail } from "../organisms/rail.tsx";
import { RowView } from "../organisms/row-view.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// One ask: a bar saying where it stands (the ask's own state and how many of its quests closed), then the owner's words, the requirements each with its proofs, a lane
/// for each repository and what waits on what, as the core sends them; beside it the session rail, its Progress and Changes cards grouped by repository.
export function Ask({ place }: { place: string }) {
  const main = useRow("region/main");
  const head = useRow(useRow(main?.children[0] ?? "")?.children[0] ?? "");
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />} rail={<Rail />}>
      <Reading bar={<Bar title={head ? show(head.title) : ui("home.connecting")} sub={head?.detail ? show(head.detail) : undefined} mark={head ? <StateMark state={head.state} /> : undefined} />}>
        {(main?.children ?? []).slice(1).map((id) => <RowView key={id} id={id} />)}
      </Reading>
    </Shell>
  );
}
