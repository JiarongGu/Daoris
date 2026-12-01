import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { RowView } from "../organisms/row-view.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// The front desk: the owner's conversation with the agent that proposes acts, read like a session (the owner's words, the agent's with the tier that ran, each
/// proposal a decision card where it was made), what this machine still lacks as its starters while nothing has been said, and its composer docked under it.
export function Desk({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading follow bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />} dock={<RowList parentId="region/composer" />}>
        <Transcript id="section/desk" />
        <RowView id="section/starters" />
      </Reading>
    </Shell>
  );
}
