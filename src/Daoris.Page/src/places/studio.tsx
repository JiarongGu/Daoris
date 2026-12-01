import { ui } from "../core/translate.ts";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// Studio: the accounts, with the form that adds one that uses the machine's sign-in and the act that signs one in, and the repositories, with the form that adds
/// one by its folder.
export function Studio({ place }: { place: string }) {
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={ui("nav.studio")} />}>
        <RowList parentId="region/main" />
      </Reading>
    </Shell>
  );
}
