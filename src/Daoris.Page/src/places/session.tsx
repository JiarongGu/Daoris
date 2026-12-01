import { show, ui } from "../core/translate.ts";
import { toggleRail, useRailKey } from "../core/rail.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateLine } from "../molecules/state-line.tsx";
import { Dock } from "../organisms/dock.tsx";
import { Parts } from "../organisms/parts.tsx";
import { Rail } from "../organisms/rail.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// One line's transcript: a bar with the line's title, where it stands (its state, the cause its unit worded and how long), its parts and the acts it offers; the story
/// in time order with its delivery run inline as one card and a digest where the owner left off; under it the open waits, the queued words and the composer; and
/// beside it the rail of cards (Agents). The column follows the newest entry while the reader is at the foot.
export function Session({ place }: { place: string }) {
  const header = useRow("section/session");
  const line = useRow(header?.children[0] ?? "");
  const press = usePress();
  useRailKey();
  const toggle = <Button size="square" variant="ghost" onClick={toggleRail} title={ui("rail.toggle")} aria-label={ui("rail.toggle")}><Icon name="rail" /></Button>;
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />} rail={<Rail />}>
      <Reading
        follow
        bar={<Bar title={line ? show(line.title) : ui("home.connecting")} sub={line?.detail ? show(line.detail) : undefined} mark={line ? <StateLine row={line} /> : undefined} parts={line ? <Parts ids={line.children} /> : undefined} end={<>{line ? <RowActs row={line} press={press} primary={false} /> : null}{toggle}</>} />}
        dock={line ? <Dock line={line} /> : undefined}
      >
        <Transcript id="section/story" />
      </Reading>
    </Shell>
  );
}
