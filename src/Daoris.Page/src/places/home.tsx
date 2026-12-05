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

/// Home: the core's greeting, then what waits on the owner (the one list the strip counts, soonest deadline first, each wait a line that opens in place with its card inside it), with the composer docked under the column so
/// the first thing the owner can do is type. The side panel holds the conversations; the bar is titled with the place's own row.
export function Home({ place }: { place: string }) {
  const root = useRow(`place/${place}`);
  const main = useRow("region/main");
  const dock = useRow("region/composer");
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading bar={<Bar title={root ? show(root.title) : ui("home.connecting")} />} dock={(dock?.children ?? []).length > 0 ? <RowList parentId="region/composer" /> : undefined}>
        {main ? <Heading level={1}>{show(main.title)}</Heading> : <Paragraph tone="faint">{ui("home.connecting")}</Paragraph>}
        <Box className="home-board">
          <Box className="home-board-list">{(main?.children ?? []).filter((id) => id !== "machine").map((id) => <RowView key={id} id={id} />)}</Box>
          <MachinePanel />
        </Box>
      </Reading>
    </Shell>
  );
}
