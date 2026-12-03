import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// Asks: the asks the core lists, each with its sessions as chips, and the composer docked under them (pick a repository, write the ask, send it).
export function Asks({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  const dock = useRow("region/composer");
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />} dock={(dock?.children ?? []).length > 0 ? <RowList parentId="region/composer" /> : undefined}>
        <RowList parentId="region/main" />
      </Reading>
    </Shell>
  );
}
