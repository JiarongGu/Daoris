import { show, ui } from "../core/translate.ts";
import { lineIdOf } from "../core/router.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Composer } from "../organisms/composer.tsx";
import { Parts } from "../organisms/parts.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// One line's transcript: a bar with the line's title, where it stands and its parts, the story in time order with its delivery run inline as one card, and the
/// composer docked where the line takes words. The acts after the first (the send) stand in the bar; the column follows the newest entry while the reader is at the foot.
export function Session({ place }: { place: string }) {
  const id = lineIdOf(place);
  const line = useRow(id);
  const press = usePress();
  const mark = line ? <StateMark state={line.state} /> : undefined;
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />}>
      <Reading
        follow
        bar={<Bar title={line ? show(line.title) : ui("home.connecting")} sub={line?.detail ? show(line.detail) : undefined} mark={mark} parts={line ? <Parts ids={line.children} /> : undefined} end={line ? <RowActs row={line} press={press} primary={false} skip={1} /> : undefined} />}
        dock={line ? <Composer id={id} /> : undefined}
      >
        <Transcript id="section/story" />
      </Reading>
    </Shell>
  );
}
