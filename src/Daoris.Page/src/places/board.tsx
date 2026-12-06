import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// The board places, each the bar over the sections the core sends with no composer docked, and the side the core gives it: Settings (Back to sessions and the six sections at the side, one section as the page,
/// the repositories and plugins among them) and a repository's page (set-up, its plan, what Apply did, and dependencies). A section's filter box is the section's own.
export function Board({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />}>
        <RowList parentId="region/main" />
      </Reading>
    </Shell>
  );
}
