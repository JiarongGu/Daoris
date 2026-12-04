import { useState } from "react";
import { BoardFilter } from "../core/board.ts";
import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Heading, Paragraph } from "../atoms/text.tsx";
import { Bar } from "../molecules/bar.tsx";
import { MachinePanel } from "../organisms/machine.tsx";
import { RowList } from "../organisms/row-list.tsx";
import { RowView } from "../organisms/row-view.tsx";
import { Box } from "../atoms/box.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// Home: the core's greeting, then the board of threads (what waits on the owner, open, with its cards inside it; what moves; what finished; the earlier ones), each a line that opens in place, with the composer docked under the column so
/// the first thing the owner can do is type. The side panel holds the conversations; the bar is titled with the place's own row.
export function Home({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  const main = useRow("region/main");
  const dock = useRow("region/composer");
  const [query, set] = useState("");   // the words typed in the board's filter box, which every thread's line reads
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />} dock={(dock?.children ?? []).length > 0 ? <RowList parentId="region/composer" /> : undefined}>
        {main ? <Heading level={1}>{show(main.title)}</Heading> : <Paragraph tone="faint">{ui("home.connecting")}</Paragraph>}
        <BoardFilter.Provider value={{ query, set }}>
          <Box className="home-board">
            <Box className="home-board-list">{(main?.children ?? []).filter((id) => id !== "machine").map((id) => <RowView key={id} id={id} />)}</Box>
            <MachinePanel />
          </Box>
        </BoardFilter.Provider>
      </Reading>
    </Shell>
  );
}
