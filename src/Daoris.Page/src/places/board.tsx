import { useState } from "react";
import { BoardFilter } from "../core/board.ts";
import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// The board places, each the bar over the sections the core sends with no composer docked, and the side the core gives it: the Studio (the repositories, a line each with the form
/// that adds one; the repositories, a line each; a repository's set-up with its settings, its plan and what Apply did) and Settings (the list of domains at the side, one domain
/// as the page).
export function Board({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  const [query, set] = useState("");   // the words typed in a section's filter box (the rules, the audit), which its entries read
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />}>
        <BoardFilter.Provider value={{ query, set }}><RowList parentId="region/main" /></BoardFilter.Provider>
      </Reading>
    </Shell>
  );
}
