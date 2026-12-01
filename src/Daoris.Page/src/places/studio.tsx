import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// Studio: the accounts (a card each, with the form that adds one in a home of Daoris's own or the machine's) and the repositories (a line each, with the form that
/// adds one by its folder). Its side is its own two sections as links, which the core sends.
export function Studio({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />}>
        <RowList parentId="region/main" />
      </Reading>
    </Shell>
  );
}
